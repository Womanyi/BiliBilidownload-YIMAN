using System.Diagnostics;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>任务队列调度：并发槽位、暂停/继续/重试/取消、速度采样与临时文件管理。</summary>
public sealed class TaskManager : IDisposable
{
    private readonly object _gate = new();
    private readonly List<DownloadTask> _tasks = new();
    private HttpClient _downloadClient = null!;
    private Func<AppSettings> _settings = null!;
    private Func<DownloadTask, CancellationToken, Task<ResolvedPlan>>? _resolver;
    private int _running;
    private int _maxConcurrent = 2;
    private volatile bool _disposed;

    public event Action<DownloadTask>? TaskCompleted;
    public event Action<DownloadTask, string>? TaskFailed;

    public void Initialize(HttpClient downloadClient, Func<AppSettings> settingsProvider, Func<DownloadTask, CancellationToken, Task<ResolvedPlan>> resolver)
    {
        _downloadClient = downloadClient;
        _settings = settingsProvider;
        _resolver = resolver;
        _maxConcurrent = settingsProvider().MaxConcurrentTasks;
    }

    public void UpdateRuntime(HttpClient downloadClient, Func<AppSettings> settingsProvider)
    {
        lock (_gate)
        {
            _downloadClient = downloadClient;
            _settings = settingsProvider;
            _maxConcurrent = settingsProvider().MaxConcurrentTasks;
        }
        Pump();
    }

    public List<DownloadTask> Snapshot()
    {
        lock (_gate) return _tasks.ToList();
    }

    public int ActiveCount
    {
        get { lock (_gate) return _tasks.Count(t => t.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging); }
    }

    public int MaxConcurrent
    {
        get { lock (_gate) return _maxConcurrent; }
    }

    public void AddTasks(IEnumerable<DownloadTask> tasks)
    {
        lock (_gate)
        {
            foreach (var t in tasks)
            {
                t.Status = DownloadStatus.Queued;
                t.StageText = "排队中";
                t.Error = "";
                _tasks.Add(t);
            }
        }
        Pump();
    }

    private void Pump()
    {
        if (_disposed) return;
        lock (_gate)
        {
            if (_resolver is null) return;
            while (_running < _maxConcurrent)
            {
                var next = _tasks.FirstOrDefault(t => t.Status == DownloadStatus.Queued);
                if (next is null) break;
                next.Status = DownloadStatus.Resolving;
                next.StageText = "正在获取最新下载地址…";
                next.Error = "";
                _running++;
                _ = Task.Run(() => RunTaskAsync(next));
            }
        }
    }

    private async Task RunTaskAsync(DownloadTask task)
    {
        var cts = new CancellationTokenSource();
        task.Cts = cts;
        task.PauseRequested = false;
        task.CancelRequested = false;
        task.PauseDuringMerge = false;
        task.MergeProgress = 0;
        task.Error = "";
        try
        {
            var plan = await _resolver!(task, cts.Token);
            task.LastPlan = plan;
            task.OutputStem = plan.OutputStem;
            task.ActualQuality = plan.QualitySummary;
            task.ActualAudio = plan.AudioOnly ? (plan.Audio?.ShortName ?? plan.QualitySummary) : (plan.Audio?.ShortName ?? "");
            task.PlanNotice = plan.Notice;
            task.IsPreview = plan.IsPreview;
            task.TotalBytes = 0;
            task.SpeedBps = 0;
            if (task.Status == DownloadStatus.Paused || task.PauseRequested) throw new OperationCanceledException(cts.Token);
            if (task.CancelRequested) throw new OperationCanceledException(cts.Token);

            task.Status = DownloadStatus.Downloading;
            var segments = _settings().SegmentsPerTask;
            var client = _downloadClient;
            await DownloadEngine.DownloadPlanAsync(task, plan, client, segments, cts.Token);

            cts.Token.ThrowIfCancellationRequested();
            task.Status = DownloadStatus.Merging;
            task.StageText = "FFmpeg 无损合成中…";
            task.SpeedBps = 0;
            task.MergeProgress = 0;
            task.PauseDuringMerge = false;
            var output = await Muxer.MuxAsync(task, plan, cts.Token, p => task.MergeProgress = Math.Clamp(p, 0, 1));
            task.MergeProgress = 1;
            task.OutputPath = output;
            task.Status = DownloadStatus.Completed;
            task.StageText = "已完成";
            task.CompletedAt = DateTime.Now;
            if (task.TotalBytes > 0) task.DownloadedBytes = task.TotalBytes;
            task.SpeedBps = 0;
            task.Error = "";
            FileRules.SafeDeleteDirectory(task.TempDir);
            AppLog.Info($"task completed: {plan.QualitySummary} -> {output}");
            TaskCompleted?.Invoke(task);
        }
        catch (OperationCanceledException)
        {
            if (task.CancelRequested)
            {
                task.Status = DownloadStatus.Canceled;
                task.StageText = "已取消";
                FileRules.SafeDeleteDirectory(task.TempDir);
            }
            else
            {
                task.Status = DownloadStatus.Paused;
                task.StageText = task.PauseDuringMerge ? "已暂停 · 继续后将重新合成" : "已暂停";
            }
            task.SpeedBps = 0;
        }
        catch (Exception ex)
        {
            task.Status = DownloadStatus.Failed;
            task.StageText = "下载失败";
            task.Error = ex.Message;
            task.SpeedBps = 0;
            AppLog.Error($"task failed: {task.DisplayTitle} | {ex.GetType().Name}: {ex.Message}");
            TaskFailed?.Invoke(task, ex.Message);
        }
        finally
        {
            if (task.Status == DownloadStatus.Paused) { /* 保留临时文件供断点续传 */ }
            task.Cts = null;
            try { cts.Dispose(); } catch { }
            lock (_gate) { _running = Math.Max(0, _running - 1); }
            Pump();
        }
    }

    public void Pause(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.Status == DownloadStatus.Queued)
            {
                task.Status = DownloadStatus.Paused;
                task.StageText = "已暂停";
                return;
            }
            if (task.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging)
            {
                task.PauseRequested = true;
                if (task.Status == DownloadStatus.Merging) task.PauseDuringMerge = true;
                try { task.Cts?.Cancel(); } catch { }
            }
        }
    }

    public void Resume(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.Status != DownloadStatus.Paused) return;
            task.PauseRequested = false;
            task.CancelRequested = false;
            task.Error = "";
            task.Status = DownloadStatus.Queued;
            task.StageText = "排队中";
        }
        Pump();
    }

    public void Retry(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.Status is not (DownloadStatus.Failed or DownloadStatus.Canceled)) return;
            task.PauseRequested = false;
            task.CancelRequested = false;
            task.Error = "";
            task.OutputPath = "";
            task.Status = DownloadStatus.Queued;
            task.StageText = "排队中";
        }
        Pump();
    }

    public void Cancel(DownloadTask task)
    {
        var cleanup = false;
        lock (_gate)
        {
            task.CancelRequested = true;
            task.PauseRequested = false;
            if (task.Status == DownloadStatus.Queued)
            {
                task.Status = DownloadStatus.Canceled;
                task.StageText = "已取消";
                cleanup = true;
            }
            else if (task.Status == DownloadStatus.Paused || task.Status == DownloadStatus.Failed)
            {
                task.Status = DownloadStatus.Canceled;
                task.StageText = "已取消";
                cleanup = true;
            }
            else if (task.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging)
            {
                try { task.Cts?.Cancel(); } catch { }
            }
        }
        if (cleanup) _ = Task.Run(() => FileRules.SafeDeleteDirectory(task.TempDir));
    }

    public bool Remove(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging) return false;
            _tasks.Remove(task);
        }
        FileRules.SafeDeleteDirectory(task.TempDir);
        return true;
    }

    public void PauseAll()
    {
        foreach (var t in Snapshot())
            if (t.Status is DownloadStatus.Queued or DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging) Pause(t);
    }

    public void ResumeAll()
    {
        foreach (var t in Snapshot())
            if (t.Status == DownloadStatus.Paused) Resume(t);
    }

    public int ClearFinished()
    {
        List<DownloadTask> remove;
        lock (_gate)
        {
            remove = _tasks.Where(t => t.Status is DownloadStatus.Completed or DownloadStatus.Canceled).ToList();
            foreach (var t in remove) _tasks.Remove(t);
        }
        remove.ForEach(t => FileRules.SafeDeleteDirectory(t.TempDir));
        return remove.Count;
    }

    public void UpdateConcurrency(int max)
    {
        lock (_gate) _maxConcurrent = Math.Clamp(max, 1, 6);
        Pump();
    }

    public void SampleSpeeds()
    {
        var now = Stopwatch.GetTimestamp();
        foreach (var t in Snapshot())
        {
            if (t.Status != DownloadStatus.Downloading)
            {
                t.SpeedBps = 0;
                t.LastSampleBytes = t.DownloadedBytes;
                t.LastSampleTicks = now;
                continue;
            }
            var bytes = t.DownloadedBytes;
            if (t.LastSampleTicks == 0)
            {
                t.LastSampleBytes = bytes;
                t.LastSampleTicks = now;
                t.SpeedBps = 0;
                continue;
            }
            var sec = (now - t.LastSampleTicks) / (double)Stopwatch.Frequency;
            if (sec >= 0.35)
            {
                var delta = bytes - t.LastSampleBytes;
                var instant = delta > 0 ? delta / sec : 0;
                t.SpeedBps = t.SpeedBps <= 0 ? (long)instant : (long)(t.SpeedBps * 0.55 + instant * 0.45);
                t.LastSampleBytes = bytes;
                t.LastSampleTicks = now;
            }
        }
    }

    public async Task ShutdownAsync(int waitMs = 1600)
    {
        PauseAll();
        var deadline = Environment.TickCount64 + waitMs;
        while (ActiveCount > 0 && Environment.TickCount64 < deadline) await Task.Delay(60);
    }

    public static void CleanStaleTemp()
    {
        try
        {
            if (!Directory.Exists(AppPaths.TempRoot)) return;
            foreach (var d in Directory.GetDirectories(AppPaths.TempRoot))
            {
                try { Directory.Delete(d, true); } catch { }
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var t in Snapshot())
        {
            try { t.Cts?.Cancel(); } catch { }
        }
    }
}
