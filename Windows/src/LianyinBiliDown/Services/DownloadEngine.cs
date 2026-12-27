using System.Net;
using System.Net.Http.Headers;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>分段 HTTP Range 下载引擎：支持 4–64 线程、断点续传、备用镜像与失败重试。</summary>
public static class DownloadEngine
{
    private sealed class StreamSpec
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
        public string Url { get; set; } = "";
        public List<string> Backups { get; set; } = new();
        public long ExpectedSizeHint { get; set; }
        public string FinalPath => "";
        public string ActiveUrl { get; set; } = "";
        public List<string> Urls { get; set; } = new();
        public long Size { get; set; }
        public bool SupportsRange { get; set; }
        public int SegCount { get; set; } = 1;
        public long SegSize { get; set; }
        public bool AlreadyDone { get; set; }
        public string FinalFile { get; set; } = "";
    }

    private sealed record ProbeResult(string Url, long Size, bool SupportsRange);

    private static async Task<ProbeResult> ProbeAsync(StreamSpec spec, HttpClient http, CancellationToken ct)
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(spec.Url)) urls.Add(spec.Url);
        foreach (var b in spec.Backups) if (!string.IsNullOrWhiteSpace(b) && !urls.Contains(b)) urls.Add(b);
        Exception? last = null;
        foreach (var url in urls)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    reqCts.CancelAfter(TimeSpan.FromSeconds(25));
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.Range = new RangeHeaderValue(0, 0);
                    req.Headers.TryAddWithoutValidation("Accept", "*/*");
                    req.Headers.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
                    using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, reqCts.Token);
                    if (resp.StatusCode == HttpStatusCode.PartialContent)
                    {
                        long total = resp.Content.Headers.ContentRange?.Length ?? 0;
                        if (total <= 0)
                        {
                            var raw = resp.Content.Headers.TryGetValues("Content-Range", out var vals) ? vals.FirstOrDefault() ?? "" : "";
                            var slash = raw.LastIndexOf('/');
                            if (slash >= 0) long.TryParse(raw[(slash + 1)..], out total);
                        }
                        if (total > 0) return new ProbeResult(url, total, true);
                        throw new IOException("服务器未返回文件大小");
                    }
                    if (resp.StatusCode == HttpStatusCode.OK)
                    {
                        var len = resp.Content.Headers.ContentLength ?? 0;
                        return new ProbeResult(url, len, false);
                    }
                    throw new IOException($"HTTP {(int)resp.StatusCode}");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or OperationCanceledException)
                {
                    last = ex;
                    if (attempt == 0) await Task.Delay(300, ct);
                }
            }
        }
        throw new IOException("无法连接下载服务器" + (last is not null ? $"（{last.Message}）" : ""));
    }

    private static int ComputeSegments(long size, int requested, bool supportsRange)
    {
        if (!supportsRange || size <= 0) return 1;
        // 每段约 1 MiB 起，自动使用 1–requested 个分段（max 64）
        var bySize = (int)Math.Ceiling(size / (1.0 * 1024 * 1024));
        return Math.Clamp(Math.Min(Math.Clamp(requested, 4, 64), Math.Max(1, bySize)), 1, 64);
    }

    public static async Task DownloadPlanAsync(DownloadTask task, ResolvedPlan plan, HttpClient http, int segments, CancellationToken ct)
    {
        var tempDir = task.TempDir;
        var formatKey = plan.BuildFormatKey();
        if (!string.Equals(task.FormatKey, formatKey, StringComparison.Ordinal))
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
            task.FormatKey = formatKey;
        }
        Directory.CreateDirectory(tempDir);
        segments = Math.Clamp(segments, 4, 64);

        var specs = new List<StreamSpec>();
        if (plan.Kind == PlanKind.Direct)
        {
            for (var i = 0; i < plan.DirectParts.Count; i++)
            {
                var p = plan.DirectParts[i];
                specs.Add(new StreamSpec
                {
                    Name = $"direct_{i}.bin",
                    Label = plan.DirectParts.Count > 1 ? $"视频文件 {i + 1}/{plan.DirectParts.Count}" : "视频文件",
                    Url = p.Url, Backups = new List<string>(p.Backups), ExpectedSizeHint = p.Size,
                    FinalFile = Path.Combine(tempDir, $"direct_{i}.bin")
                });
            }
        }
        else if (plan.AudioOnly)
        {
            if (plan.Audio is null) throw new InvalidOperationException("该内容没有可单独提取的音轨，请取消“仅音频”后再下载。");
            specs.Add(new StreamSpec
            {
                Name = "audio.m4s", Label = "音频轨", Url = plan.Audio.Url, Backups = new List<string>(plan.Audio.Backups),
                FinalFile = Path.Combine(tempDir, "audio.m4s")
            });
        }
        else
        {
            if (plan.Video is null) throw new InvalidOperationException("没有可用的视频轨道，请稍后重试。");
            specs.Add(new StreamSpec
            {
                Name = "video.m4s", Label = "视频轨", Url = plan.Video.Url, Backups = new List<string>(plan.Video.Backups),
                FinalFile = Path.Combine(tempDir, "video.m4s")
            });
            if (plan.Audio is not null)
            {
                specs.Add(new StreamSpec
                {
                    Name = "audio.m4s", Label = "音频轨", Url = plan.Audio.Url, Backups = new List<string>(plan.Audio.Backups),
                    FinalFile = Path.Combine(tempDir, "audio.m4s")
                });
            }
        }

        // 探测大小与 Range 支持（同时尝试备用地址）
        await Task.WhenAll(specs.Select(async s =>
        {
            var p = await ProbeAsync(s, http, ct);
            s.ActiveUrl = p.Url;
            s.Size = p.Size > 0 ? p.Size : s.ExpectedSizeHint;
            s.SupportsRange = p.SupportsRange && s.Size > 0;
            s.Urls = new List<string> { p.Url };
            foreach (var b in new[] { s.Url }.Concat(s.Backups))
                if (!string.IsNullOrWhiteSpace(b) && !s.Urls.Contains(b)) s.Urls.Add(b);
            s.SegCount = ComputeSegments(s.Size, segments, s.SupportsRange);
            s.SegSize = s.SegCount > 0 ? (s.Size + s.SegCount - 1) / s.SegCount : 0;
        }));

        long total = 0, initial = 0;
        foreach (var s in specs)
        {
            total += s.Size;
            if (s.Size > 0 && File.Exists(s.FinalFile) && new FileInfo(s.FinalFile).Length == s.Size)
            {
                s.AlreadyDone = true;
                initial += s.Size;
                continue;
            }
            if (File.Exists(s.FinalFile))
            {
                try { File.Delete(s.FinalFile); } catch { }
            }
            for (var i = 0; i < s.SegCount; i++)
            {
                var pp = Path.Combine(tempDir, $"{s.Name}.part{i}");
                if (!File.Exists(pp)) continue;
                var len = new FileInfo(pp).Length;
                var expected = s.SupportsRange ? Math.Min(s.SegSize, s.Size - i * s.SegSize) : s.Size;
                if (s.SupportsRange && len > expected) { try { File.Delete(pp); } catch { } len = 0; }
                initial += s.SupportsRange ? len : Math.Min(len, s.Size > 0 ? s.Size : len);
            }
        }
        task.TotalBytes = total;
        task.DownloadedBytes = initial;
        task.LastSampleBytes = initial;
        task.LastSampleTicks = 0;

        foreach (var s in specs)
        {
            ct.ThrowIfCancellationRequested();
            if (s.AlreadyDone) continue;
            await DownloadStreamAsync(task, s, tempDir, http, ct);
        }
        task.StageText = "正在整理下载内容…";
    }

    private static async Task DownloadStreamAsync(DownloadTask task, StreamSpec spec, string tempDir, HttpClient http, CancellationToken ct)
    {
        var segCount = spec.SegCount;
        task.StageText = $"正在下载{spec.Label}（{segCount} 线程）";
        AppLog.Info($"stream start: {spec.Label} size={spec.Size} segs={segCount} range={spec.SupportsRange}");

        async Task WorkerAsync(int index)
        {
            var supportsRange = spec.SupportsRange;
            var start = spec.SegSize * index;
            var end = Math.Min(spec.Size - 1, start + spec.SegSize - 1);
            if (!supportsRange) { start = 0; end = spec.Size > 0 ? spec.Size - 1 : -1; }
            var expectedLen = supportsRange ? end - start + 1 : spec.Size;
            var partPath = Path.Combine(tempDir, $"{spec.Name}.part{index}");
            Exception? last = null;

            for (var attempt = 0; attempt < 8; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                long have = 0;
                try
                {
                    have = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
                    if (supportsRange && have > expectedLen)
                    {
                        task.AddDownloaded(-have);
                        File.Delete(partPath);
                        have = 0;
                    }
                    if (!supportsRange && have > 0)
                    {
                        task.AddDownloaded(-have);
                        File.Delete(partPath);
                        have = 0;
                    }
                    if (supportsRange && have == expectedLen) return;

                    var url = spec.Urls[attempt % spec.Urls.Count];
                    using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    reqCts.CancelAfter(TimeSpan.FromSeconds(90));
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    if (supportsRange) req.Headers.Range = new RangeHeaderValue(start + have, end);
                    req.Headers.TryAddWithoutValidation("Accept", "*/*");
                    req.Headers.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
                    using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, reqCts.Token);
                    if (resp.StatusCode != HttpStatusCode.PartialContent && resp.StatusCode != HttpStatusCode.OK)
                        throw new IOException($"HTTP {(int)resp.StatusCode}");

                    var skip = 0L;
                    var writeStart = supportsRange ? have : 0L;
                    var createNew = !supportsRange;
                    if (supportsRange && resp.StatusCode == HttpStatusCode.OK)
                    {
                        // 服务器忽略了 Range：重下本段（仍然只保留本段字节）
                        skip = start;
                        writeStart = 0;
                        createNew = true;
                        if (have > 0) task.AddDownloaded(-have);
                    }
                    if (!supportsRange && resp.StatusCode == HttpStatusCode.PartialContent) { /* 无 Range 请求极少见，按整段处理 */ }

                    var toTake = supportsRange ? expectedLen : long.MaxValue;
                    await using var fs = new FileStream(partPath, createNew ? FileMode.Create : FileMode.Append,
                        FileAccess.Write, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await using var stream = await resp.Content.ReadAsStreamAsync(reqCts.Token);
                    var buffer = new byte[128 * 1024];
                    long bodyPos = 0, placed = 0;
                    while (true)
                    {
                        var n = await stream.ReadAsync(buffer, reqCts.Token);
                        if (n <= 0) break;
                        var from = Math.Max(bodyPos, skip);
                        var to = supportsRange ? Math.Min(bodyPos + n, skip + toTake) : bodyPos + n;
                        if (to > from)
                        {
                            var off = (int)(from - bodyPos);
                            var cnt = (int)(to - from);
                            await fs.WriteAsync(buffer.AsMemory(off, cnt), reqCts.Token);
                            placed += cnt;
                            task.AddDownloaded(cnt);
                        }
                        bodyPos += n;
                        if (supportsRange && placed >= toTake) break;
                    }
                    await fs.FlushAsync(ct);
                    if (supportsRange && placed != toTake)
                        throw new IOException($"连接中断（本段 {placed}/{toTake} 字节）");
                    if (!supportsRange && placed <= 0) throw new IOException("服务器返回了空内容");
                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or OperationCanceledException)
                {
                    last = ex;
                    if (!spec.SupportsRange && File.Exists(partPath))
                    {
                        // 不支持 Range 的服务器只能整段重下，扣除已计入的字节
                        var len = new FileInfo(partPath).Length;
                        task.AddDownloaded(-len);
                        try { File.Delete(partPath); } catch { }
                    }
                    if (attempt == 7) break;
                    await Task.Delay(Math.Min(4000, 300 * (attempt + 1)), ct);
                }
            }
            throw new IOException($"下载{spec.Label}失败：{last?.Message ?? "未知错误"}");
        }

        var tasks = new List<Task>();
        for (var i = 0; i < segCount; i++)
        {
            var index = i; // 每段独立闭包，避免 for 循环变量共享导致分段错位
            tasks.Add(Task.Run(() => WorkerAsync(index), ct));
        }
        await Task.WhenAll(tasks);

        // 合并分段为完整轨道文件
        var finalPath = spec.FinalFile;
        var joining = finalPath + ".joining";
        await using (var output = new FileStream(joining, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024,
                         FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buf = new byte[1024 * 1024];
            for (var i = 0; i < segCount; i++)
            {
                var pp = Path.Combine(tempDir, $"{spec.Name}.part{i}");
                if (!File.Exists(pp)) throw new IOException($"分段文件缺失：{Path.GetFileName(pp)}");
                await using var input = new FileStream(pp, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                int n;
                while ((n = await input.ReadAsync(buf, ct)) > 0) await output.WriteAsync(buf.AsMemory(0, n), ct);
            }
            await output.FlushAsync(ct);
        }
        var finalLen = new FileInfo(joining).Length;
        if (spec.Size > 0 && finalLen != spec.Size)
        {
            try { File.Delete(joining); } catch { }
            throw new IOException($"{spec.Label}大小校验失败（期望 {spec.Size} 字节，实际 {finalLen} 字节）");
        }
        File.Move(joining, finalPath, true);
        for (var i = 0; i < segCount; i++)
        {
            try { File.Delete(Path.Combine(tempDir, $"{spec.Name}.part{i}")); } catch { }
        }
    }
}
