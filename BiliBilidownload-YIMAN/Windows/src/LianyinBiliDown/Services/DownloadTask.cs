using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

public enum DownloadStatus
{
    Queued,
    Resolving,
    Downloading,
    Merging,
    Paused,
    Completed,
    Failed,
    Canceled
}

public sealed class DownloadTask
{
    private long _downloadedBytes;
    private long _totalBytes;

    public Guid Id { get; init; } = Guid.NewGuid();
    public MediaInfo Media { get; init; } = null!;
    public EpisodeItem Episode { get; init; } = null!;
    public string DisplayTitle { get; init; } = "";
    public int QualityId { get; init; }
    public string CodecPreference { get; init; } = "自动";
    public int AudioId { get; init; }
    public bool AudioOnly { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public DateTime CompletedAt { get; set; }

    public DownloadStatus Status { get; set; } = DownloadStatus.Queued;
    public string StageText { get; set; } = "排队中";
    public string Error { get; set; } = "";
    public string OutputPath { get; set; } = "";
    public string OutputStem { get; set; } = "";
    public string CoverUrl { get; set; } = "";
    public string FormatKey { get; set; } = "";
    public string ActualQuality { get; set; } = "";
    public string ActualAudio { get; set; } = "";
    public string PlanNotice { get; set; } = "";
    public bool IsPreview { get; set; }
    public bool IsMovie { get; init; }
    public PlanKind Kind { get; init; }
    /// <summary>FFmpeg 合成进度 0..1（由 -progress 输出实时解析）。</summary>
    public double MergeProgress { get; set; }
    public int MergePercent => (int)Math.Round(Math.Clamp(MergeProgress, 0, 1) * 100);

    public long TotalBytes { get => Interlocked.Read(ref _totalBytes); set => Interlocked.Exchange(ref _totalBytes, value); }
    public long DownloadedBytes { get => Interlocked.Read(ref _downloadedBytes); set => Interlocked.Exchange(ref _downloadedBytes, value); }
    public long SpeedBps { get; set; }
    public long LastSampleBytes { get; set; }
    public long LastSampleTicks { get; set; }
    public bool PauseRequested { get; set; }
    public bool CancelRequested { get; set; }
    public bool PauseDuringMerge { get; set; }
    public CancellationTokenSource? Cts { get; set; }
    public ResolvedPlan? LastPlan { get; set; }

    public string TempDir => Path.Combine(AppPaths.TempRoot, Id.ToString("N"));
    public double Progress => Status == DownloadStatus.Completed ? 1.0 : TotalBytes > 0 ? Math.Clamp(DownloadedBytes / (double)TotalBytes, 0, 1) : 0;
    public long RemainingBytes => Math.Max(0, TotalBytes - DownloadedBytes);
    /// <summary>预计剩余时间；速度尚未采样时显示 --:--。</summary>
    public string EtaText => RemainingBytes <= 0 ? "00:00" : SpeedBps > 1 ? Humanize.Eta(RemainingBytes, SpeedBps) : "--:--";
    public string KindLabel => Media.IsPgc ? (Media.IsMovie ? "电影" : "番剧") : "视频";
    public string SubLine
    {
        get
        {
            var state = Status switch
            {
                DownloadStatus.Queued => "排队中",
                DownloadStatus.Resolving => StageText,
                DownloadStatus.Downloading => StageText,
                DownloadStatus.Merging => StageText,
                DownloadStatus.Paused => StageText,
                DownloadStatus.Completed => "已完成",
                DownloadStatus.Failed => "下载失败",
                DownloadStatus.Canceled => "已取消",
                _ => ""
            };
            var extras = new List<string>();
            if (!string.IsNullOrEmpty(ActualQuality)) extras.Add(ActualQuality);
            if (AudioOnly && !string.IsNullOrEmpty(ActualAudio) && ActualQuality != ActualAudio) extras.Add(ActualAudio);
            if (IsPreview) extras.Add("试看");
            return extras.Count > 0 && Status != DownloadStatus.Failed ? $"{state}  ·  {string.Join("  +  ", extras)}" : state;
        }
    }

    public void AddDownloaded(long bytes) => Interlocked.Add(ref _downloadedBytes, bytes);
}

public enum PlanKind { Dash, Direct }

public sealed class ResolvedPlan
{
    public MediaInfo Media { get; set; } = null!;
    public EpisodeItem Episode { get; set; } = null!;
    public PlayInfo Play { get; set; } = new();
    public VideoFormat? Video { get; set; }
    public AudioFormat? Audio { get; set; }
    public List<DurlPart> DirectParts { get; set; } = new();
    public bool AudioOnly { get; set; }
    public bool IsPreview { get; set; }
    public string Notice { get; set; } = "";
    public string OutputStem { get; set; } = "";
    public string OutputDirectory { get; set; } = "";
    public PlanKind Kind => DirectParts.Count > 0 ? PlanKind.Direct : PlanKind.Dash;

    public string QualitySummary
    {
        get
        {
            if (Kind == PlanKind.Direct)
            {
                var f = Play.FormatKind == "flv" ? "FLV" : "MP4";
                return AudioOnly ? "音轨提取" : $"{f} 源文件";
            }
            if (AudioOnly) return Audio?.ShortName ?? "音频";
            var v = Video?.ShortName ?? "原画";
            if (Audio != null && (Audio.IsFlac || Audio.IsDolby)) v += " + " + Audio.ShortName;
            return v;
        }
    }

    public string BuildFormatKey()
    {
        if (Kind == PlanKind.Direct)
            return $"direct:{DirectParts.Count}:{string.Join(",", DirectParts.Select(p => p.Size))}:{AudioOnly}";
        return $"dash:{Video?.Id}:{Video?.CodecFamily}:{Audio?.Id}:{Audio?.Codecs}:{AudioOnly}";
    }
}

public static class Humanize
{
    public static string Bytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes; var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{v:0} B" : $"{v:0.##} {units[i]}";
    }

    public static string Speed(double bytesPerSec)
    {
        if (bytesPerSec <= 0) return "";
        return Bytes((long)bytesPerSec) + "/s";
    }

    public static string Eta(long remainingBytes, double bytesPerSec)
    {
        if (remainingBytes <= 0) return "00:00";
        if (bytesPerSec <= 1) return "--:--";
        var sec = (int)Math.Ceiling(remainingBytes / bytesPerSec);
        if (sec >= 3600) return $"{sec / 3600}:{sec % 3600 / 60:00}:{sec % 60:00}";
        return $"{sec / 60:00}:{sec % 60:00}";
    }

    public static string Duration(int ms)
    {
        if (ms <= 0) return "";
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
