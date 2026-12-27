using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

public static class FileRules
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Regex TokenRegex = new(@"\{([a-zA-Z]+)\}", RegexOptions.Compiled);
    private static readonly HashSet<char> InvalidChars = new(Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }));

    public static string Sanitize(string? name, int maxLength = 140)
    {
        name = (name ?? "").Normalize(NormalizationForm.FormC);
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            if (ch < 32 || InvalidChars.Contains(ch)) sb.Append('_');
            else sb.Append(ch);
        }
        var s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (s.Length > maxLength) s = s[..maxLength].TrimEnd('.', ' ');
        if (s.Length == 0) s = "未命名";
        var baseName = s.Split('.')[0].ToUpperInvariant();
        string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        if (reserved.Contains(baseName)) s = "_" + s;
        return s;
    }

    public static string FullDisplayTitle(MediaInfo media, EpisodeItem ep)
    {
        if (media.Kind == MediaKind.Pgc)
        {
            var epTitle = ep.EpisodeTitle;
            var parts = new List<string> { media.Title };
            if (!string.IsNullOrWhiteSpace(ep.Group) && ep.Group != "正片" && !media.Title.Contains(ep.Group)) parts.Add(ep.Group);
            if (!epTitle.Equals("正片", StringComparison.Ordinal) && !epTitle.Contains(media.Title)) parts.Add(epTitle);
            else if (epTitle == "正片" && !media.IsMovie) parts.Add(epTitle);
            return string.Join(" - ", parts);
        }
        if (media.Episodes.Count > 1) return $"{media.Title} - {ep.EpisodeTitle}";
        return media.Title;
    }

    public static string BuildOutputStem(string template, MediaInfo media, EpisodeItem ep, ResolvedPlan plan)
    {
        if (string.IsNullOrWhiteSpace(template)) template = "{title} [{quality}]";
        var fullTitle = FullDisplayTitle(media, ep);
        var quality = plan.QualitySummary + (plan.IsPreview ? " 试看" : "");
        string Value(string token) => token.ToLowerInvariant() switch
        {
            "title" => fullTitle,
            "videotitle" => media.Title,
            "episode" => ep.EpisodeTitle,
            "group" => ep.Group,
            "page" => ep.Page.ToString("00"),
            "quality" => quality,
            "audio" => plan.Audio?.ShortName ?? (plan.AudioOnly ? plan.QualitySummary : ""),
            "bvid" => !string.IsNullOrWhiteSpace(ep.Bvid) ? ep.Bvid : (!string.IsNullOrWhiteSpace(media.Bvid) ? media.Bvid : $"ep{ep.EpId}"),
            "author" => media.OwnerName,
            _ => "{" + token + "}"
        };
        var stem = TokenRegex.Replace(template, m => Value(m.Groups[1].Value));
        if (plan.IsPreview && !stem.Contains("试看")) stem += " [试看]";
        return Sanitize(stem, 135);
    }

    public static string ReserveUniquePath(string directory, string stem, string extension)
    {
        lock (Gate)
        {
            for (var i = 0; i < 9999; i++)
            {
                var candidate = Path.Combine(directory, stem + (i == 0 ? "" : $" ({i + 1})") + extension);
                if (!File.Exists(candidate) && !Directory.Exists(candidate) && Reserved.Add(candidate)) return candidate;
            }
            throw new IOException("下载目录中同名文件过多，请更换文件名模板或清理目录。");
        }
    }

    public static void Release(string path)
    {
        lock (Gate) Reserved.Remove(path);
    }

    public static void SafeDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }
}

/// <summary>FFmpeg 无损封装：DASH 音视频流合流 / FLAC / Dolby / 试看 MP4。</summary>
public static class Muxer
{
    public static async Task<string> MuxAsync(DownloadTask task, ResolvedPlan plan, CancellationToken ct, Action<double>? onProgress = null)
    {
        var dir = plan.OutputDirectory;
        if (string.IsNullOrWhiteSpace(dir)) dir = AppPaths.DefaultDownloadDir;
        try { Directory.CreateDirectory(dir); }
        catch (Exception ex) { throw new IOException("无法创建下载目录：" + ex.Message); }

        var temp = task.TempDir;
        var stem = string.IsNullOrWhiteSpace(plan.OutputStem) ? FileRules.Sanitize(task.DisplayTitle) : plan.OutputStem;
        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
        var durationMs = task.Episode.DurationMs > 0 ? task.Episode.DurationMs : task.Media.DurationMs;
        if (durationMs <= 0 && plan.DirectParts.Count > 0) durationMs = (int)plan.DirectParts.Sum(p => p.LengthMs);
        var durationSeconds = Math.Max(0, durationMs / 1000.0);
        string sourceForAudioExtract;
        string ext;
        string? reserved = null;

        if (plan.Kind == PlanKind.Direct)
        {
            var first = Path.Combine(temp, "direct_0.bin");
            if (!File.Exists(first)) throw new IOException("临时视频文件不存在，请重试。");
            if (plan.DirectParts.Count == 1)
            {
                sourceForAudioExtract = first;
            }
            else
            {
                var listFile = Path.Combine(temp, "concat.txt");
                var lines = new List<string>();
                for (var i = 0; i < plan.DirectParts.Count; i++)
                {
                    var p = Path.Combine(temp, $"direct_{i}.bin");
                    if (!File.Exists(p)) throw new IOException($"临时视频分段 {i + 1} 不存在，请重试。");
                    lines.Add($"file '{p.Replace("'", "'\\''")}'");
                }
                await File.WriteAllLinesAsync(listFile, lines, new UTF8Encoding(false), ct);
                var joined = Path.Combine(temp, "joined.mp4");
                var joinArgs = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", listFile, "-c", "copy", "-map_metadata", "-1", "-movflags", "+faststart", joined };
                await RunFfmpegAsync(joinArgs, temp, ct, onProgress, durationSeconds);
                sourceForAudioExtract = joined;
            }
            if (!plan.AudioOnly)
            {
                ext = plan.Play.FormatKind == "flv" && plan.DirectParts.Count == 1 ? ".flv" : ".mp4";
                var target = FileRules.ReserveUniquePath(dir, stem, ext);
                reserved = target;
                try { File.Move(sourceForAudioExtract, target, false); }
                catch { reserved = null; throw; }
                return target;
            }
            ext = ".m4a";
            args.AddRange(new[] { "-i", sourceForAudioExtract, "-vn", "-map", "0:a:0", "-c:a", "copy", "-map_metadata", "-1", "-movflags", "+faststart" });
        }
        else if (plan.AudioOnly)
        {
            var audioPath = Path.Combine(temp, "audio.m4s");
            if (!File.Exists(audioPath)) throw new IOException("临时音频文件不存在，请重试。");
            var audio = plan.Audio ?? throw new InvalidOperationException("没有可用的音频轨道。");
            if (audio.IsFlac) ext = ".flac";
            else if (audio.IsDolby || audio.Codecs.StartsWith("ec-3", StringComparison.OrdinalIgnoreCase) || audio.Codecs.StartsWith("ac-3", StringComparison.OrdinalIgnoreCase)) ext = ".mka";
            else ext = ".m4a";
            args.AddRange(new[] { "-i", audioPath, "-vn", "-map", "0:a:0", "-c:a", "copy", "-map_metadata", "-1" });
            if (ext == ".m4a" || ext == ".mp4") args.AddRange(new[] { "-movflags", "+faststart" });
        }
        else
        {
            var videoPath = Path.Combine(temp, "video.m4s");
            if (!File.Exists(videoPath)) throw new IOException("临时视频文件不存在，请重试。");
            var audioPath = Path.Combine(temp, "audio.m4s");
            var hasAudio = plan.Audio is not null && File.Exists(audioPath);
            var flacAudio = hasAudio && plan.Audio!.IsFlac;
            ext = flacAudio ? ".mkv" : ".mp4";
            args.AddRange(new[] { "-i", videoPath });
            if (hasAudio) args.AddRange(new[] { "-i", audioPath });
            args.AddRange(new[] { "-map", "0:v:0" });
            if (hasAudio) args.AddRange(new[] { "-map", "1:a:0" });
            args.AddRange(new[] { "-c", "copy", "-map_metadata", "-1" });
            if (ext == ".mp4") args.AddRange(new[] { "-movflags", "+faststart" });
        }

        var output = FileRules.ReserveUniquePath(dir, stem, ext);
        reserved = output;
        args.Add(output);
        try
        {
            await RunFfmpegAsync(args, temp, ct, onProgress, durationSeconds);
        }
        catch
        {
            FileRules.Release(output);
            try { if (File.Exists(output)) File.Delete(output); } catch { }
            throw;
        }
        if (!File.Exists(output) || new FileInfo(output).Length == 0)
        {
            FileRules.Release(output);
            throw new IOException("FFmpeg 没有生成有效的输出文件。");
        }
        return output;
    }

    internal static async Task RunFfmpegAsync(List<string> args, string workingDir, CancellationToken ct, Action<double>? onProgress = null, double durationSeconds = 0)
    {
        var ffmpeg = AppPaths.FfmpegPath;
        if (!File.Exists(ffmpeg)) throw new IOException("未找到内置 FFmpeg，请重新安装完整版本。");
        var progressFile = Path.Combine(workingDir, $"ffmpeg-progress-{Guid.NewGuid():N}.txt");
        var fullArgs = new List<string>(args);
        if (onProgress is not null)
            fullArgs.InsertRange(1, new[] { "-progress", progressFile, "-nostats" });
        var psi = new ProcessStartInfo
        {
            FileName = ffmpeg,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var a in fullArgs) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi) ?? throw new IOException("无法启动 FFmpeg。");
        var errTask = proc.StandardError.ReadToEndAsync();
        var outTask = proc.StandardOutput.ReadToEndAsync();
        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        });
        Task? pollTask = null;
        if (onProgress is not null)
        {
            pollTask = Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        if (File.Exists(progressFile))
                        {
                            var text = File.ReadAllText(progressFile);
                            var fraction = ParseProgress(text, durationSeconds);
                            if (fraction >= 0) onProgress(fraction);
                            if (text.Contains("progress=end", StringComparison.Ordinal)) break;
                        }
                    }
                    catch { }
                    if (proc.HasExited) break;
                    try { await Task.Delay(180, ct); } catch { break; }
                }
            });
        }
        try
        {
            await proc.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
            throw;
        }
        var err = await errTask;
        _ = await outTask;
        if (pollTask is not null)
        {
            try { await pollTask; } catch { }
            try
            {
                if (File.Exists(progressFile))
                {
                    var fraction = ParseProgress(File.ReadAllText(progressFile), durationSeconds);
                    if (fraction >= 0) onProgress?.Invoke(fraction);
                }
            }
            catch { }
            try { File.Delete(progressFile); } catch { }
        }
        if (proc.ExitCode != 0)
        {
            var lines = err.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var shortErr = string.Join(" | ", lines.TakeLast(3));
            if (shortErr.Length > 500) shortErr = shortErr[^500..];
            AppLog.Error("ffmpeg failed: " + shortErr);
            throw new IOException("FFmpeg 处理失败：" + (shortErr.Length > 0 ? shortErr : $"退出码 {proc.ExitCode}"));
        }
    }

    /// <summary>解析 FFmpeg -progress 文本，返回 0..1 的完成比例；-1 表示尚无有效进度。</summary>
    private static double ParseProgress(string text, double durationSeconds)
    {
        double seconds = -1;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && long.TryParse(line[12..], out var us)) seconds = us / 1_000_000.0;
            else if (line.StartsWith("out_time_ms=", StringComparison.Ordinal) && long.TryParse(line[12..], out var ms)) seconds = ms / 1_000_000.0;
        }
        if (text.Contains("progress=end", StringComparison.Ordinal)) return 1.0;
        if (seconds < 0) return -1;
        if (durationSeconds <= 0.05) return 0;
        return Math.Clamp(seconds / durationSeconds, 0, 0.999);
    }
}
