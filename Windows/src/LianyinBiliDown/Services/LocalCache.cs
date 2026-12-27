using System.Text;
using System.Text.Json;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>扫描本机 B 站客户端 / App 缓存目录（entry.json + video.m4s / audio.m4s）。</summary>
public static class LocalCacheScanner
{
    private static readonly string[] VideoExts = { ".m4s", ".blv", ".mp4", ".flv", ".mkv", ".mov", ".webm" };
    private static readonly string[] AudioExts = { ".m4s", ".blv", ".m4a", ".aac", ".mp3", ".flac", ".ogg", ".flv" };

    public static List<string> CommonRoots(string? downloadDir = null)
    {
        var roots = new List<string>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(downloadDir)) candidates.Add(downloadDir!);
        if (!string.IsNullOrWhiteSpace(home))
        {
            candidates.Add(Path.Combine(home, "Videos", "bilibili"));
            candidates.Add(Path.Combine(home, "Videos", "Bilibili"));
            candidates.Add(Path.Combine(home, "Downloads", "bilibili"));
            candidates.Add(Path.Combine(home, "Downloads", "Bilibili"));
            candidates.Add(Path.Combine(home, "Documents", "bilibili"));
        }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
        {
            candidates.Add(Path.Combine(local, "Bilibili", "download"));
            candidates.Add(Path.Combine(local, "bilibili", "download"));
        }
        foreach (var c in candidates)
        {
            try
            {
                var full = Path.GetFullPath(c);
                if (Directory.Exists(full) && !roots.Contains(full, StringComparer.OrdinalIgnoreCase)) roots.Add(full);
            }
            catch { }
        }
        return roots;
    }

    public static List<LocalCacheItem> ScanMany(IEnumerable<string> roots, int maxDepth = 7)
    {
        var result = new List<LocalCacheItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            foreach (var item in Scan(root, maxDepth))
            {
                if (seen.Add(item.Id)) result.Add(item);
            }
        }
        return result;
    }

    public static List<LocalCacheItem> Scan(string root, int maxDepth = 7)
    {
        var result = new List<LocalCacheItem>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return result;
        try { Walk(root, 0, maxDepth, result); } catch { }
        return result.OrderByDescending(x => x.Title).ToList();
    }

    private static void Walk(string dir, int depth, int maxDepth, List<LocalCacheItem> result)
    {
        if (depth > maxDepth) return;
        try
        {
            var item = TryBuild(dir);
            if (item is not null)
            {
                result.Add(item);
                return; // 缓存目录内部不再递归
            }
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith(".") || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) continue;
                Walk(sub, depth + 1, maxDepth, result);
            }
        }
        catch { }
    }

    public static LocalCacheItem? TryBuild(string dir)
    {
        List<string> files;
        try { files = Directory.GetFiles(dir).ToList(); }
        catch { return null; }
        if (files.Count == 0) return null;
        var entryFile = files.FirstOrDefault(f => Path.GetFileName(f).Equals("entry.json", StringComparison.OrdinalIgnoreCase));
        var video = PickVideo(files);
        var audio = PickAudio(files);
        if (video is null && audio is null) return null;
        if (entryFile is null && !(video is not null && audio is not null) && video is not null && !Path.GetFileName(video).StartsWith("video", StringComparison.OrdinalIgnoreCase))
            return null;
        var title = "";
        var quality = "";
        var cover = "";
        var durationMs = 0;
        if (entryFile is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(entryFile, Encoding.UTF8));
                var root = doc.RootElement;
                string Str(JsonElement e, params string[] names)
                {
                    foreach (var n in names)
                        if (e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String) return p.GetString() ?? "";
                    return "";
                }
                long Long(JsonElement e, params string[] names)
                {
                    foreach (var n in names)
                    {
                        if (!e.TryGetProperty(n, out var p)) continue;
                        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var v)) return v;
                        if (p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), out var s)) return s;
                    }
                    return 0;
                }
                var downloadTitle = Str(root, "download_title");
                var downloadSubtitle = Str(root, "download_subtitle");
                var rawTitle = Str(root, "title");
                var part = "";
                var pageDuration = 0L;
                if (root.TryGetProperty("page_data", out var page) && page.ValueKind == JsonValueKind.Object)
                {
                    part = Str(page, "part");
                    pageDuration = Long(page, "duration");
                }
                if (downloadTitle.Length > 0)
                {
                    title = downloadTitle;
                    if (downloadSubtitle.Length > 0 && downloadSubtitle != downloadTitle && !downloadTitle.Contains(downloadSubtitle))
                        title += " - " + downloadSubtitle;
                }
                else if (rawTitle.Length > 0)
                {
                    title = rawTitle;
                    if (part.Length > 0 && part != rawTitle && !rawTitle.Contains(part)) title += " - " + part;
                }
                else if (part.Length > 0) title = part;
                var typeTag = Str(root, "type_tag");
                if (int.TryParse(typeTag, out var q) && q > 0) quality = BiliApiClient.ShortQualityName(q);
                else if (typeTag.Length > 0) quality = typeTag;
                if (quality.Length == 0)
                {
                    var pref = Long(root, "prefered_quality", "preferred_quality");
                    if (pref > 0) quality = BiliApiClient.ShortQualityName((int)pref);
                }
                cover = Str(root, "cover", "user_cover");
                if (cover.StartsWith("//")) cover = "https:" + cover;
                durationMs = (int)(pageDuration > 0 ? pageDuration * 1000 : Long(root, "duration") * 1000);
            }
            catch { }
        }
        if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(title)) title = "本地缓存视频";
        long size = 0;
        try { if (video is not null) size += new FileInfo(video).Length; } catch { }
        try { if (audio is not null) size += new FileInfo(audio).Length; } catch { }
        return new LocalCacheItem
        {
            Id = Path.GetFullPath(dir),
            Title = title.Trim(),
            Quality = quality,
            CoverUrl = cover,
            VideoPath = video ?? "",
            AudioPath = audio ?? "",
            VideoName = video is null ? "" : Path.GetFileName(video),
            AudioName = audio is null ? "" : Path.GetFileName(audio),
            TotalBytes = size,
            DurationMs = durationMs,
            SourceDir = Path.GetFullPath(dir)
        };
    }

    private static string? PickVideo(List<string> files)
    {
        string? Find(string name) => files.FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var n in new[] { "video.m4s", "video.blv", "video.mp4", "video.flv", "video.mkv", "0.blv", "0.m4s", "0.mp4", "0.flv" })
        {
            var f = Find(n);
            if (f is not null) return f;
        }
        return files.FirstOrDefault(f =>
        {
            var name = Path.GetFileName(f).ToLowerInvariant();
            return name.Contains("video") && !name.Contains("audio") && VideoExts.Contains(Path.GetExtension(f).ToLowerInvariant());
        });
    }

    private static string? PickAudio(List<string> files)
    {
        string? Find(string name) => files.FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var n in new[] { "audio.m4s", "audio.blv", "audio.m4a", "audio.aac", "audio.mp3", "audio.flac", "audio.flv", "1.blv", "1.m4s", "1.m4a", "1.aac" })
        {
            var f = Find(n);
            if (f is not null) return f;
        }
        return files.FirstOrDefault(f =>
        {
            var name = Path.GetFileName(f).ToLowerInvariant();
            return name.Contains("audio") && AudioExts.Contains(Path.GetExtension(f).ToLowerInvariant());
        });
    }
}

/// <summary>把本地 B 站缓存的视频轨 / 音频轨无损封装为可播放的 MP4 / MKV。</summary>
public static class LocalCacheMuxer
{
    public static async Task<string> MergeAsync(LocalCacheItem item, string outputDir, CancellationToken ct = default, Action<double>? onProgress = null)
    {
        if (string.IsNullOrWhiteSpace(item.VideoPath) || !File.Exists(item.VideoPath))
            throw new IOException("缓存目录里没有找到视频轨文件（video.m4s / video.blv / video.mp4）。");
        var hasAudio = !string.IsNullOrWhiteSpace(item.AudioPath) && File.Exists(item.AudioPath);
        if (string.IsNullOrWhiteSpace(outputDir)) outputDir = AppPaths.DefaultDownloadDir;
        try { Directory.CreateDirectory(outputDir); }
        catch (Exception ex) { throw new IOException("无法创建输出目录：" + ex.Message); }
        var audioExt = hasAudio ? Path.GetExtension(item.AudioPath).ToLowerInvariant() : "";
        var ext = audioExt == ".flac" ? ".mkv" : ".mp4";
        var stem = FileRules.Sanitize(item.Title, 120);
        if (!stem.Contains("本地合成", StringComparison.OrdinalIgnoreCase)) stem += " [本地合成]";
        var output = FileRules.ReserveUniquePath(outputDir, stem, ext);
        var work = Path.Combine(AppPaths.TempRoot, "local-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-i", item.VideoPath };
            if (hasAudio) args.AddRange(new[] { "-i", item.AudioPath });
            args.AddRange(new[] { "-map", "0:v:0" });
            if (hasAudio) args.AddRange(new[] { "-map", "1:a:0" });
            args.AddRange(new[] { "-c", "copy", "-map_metadata", "-1" });
            if (ext == ".mp4") args.AddRange(new[] { "-movflags", "+faststart" });
            args.Add(output);
            var durationSeconds = Math.Max(0, item.DurationMs / 1000.0);
            await Muxer.RunFfmpegAsync(args, work, ct, onProgress, durationSeconds);
            if (!File.Exists(output) || new FileInfo(output).Length == 0)
                throw new IOException("FFmpeg 没有生成有效的输出文件。");
            onProgress?.Invoke(1);
            AppLog.Info($"local cache merged: {item.SourceDir} -> {output}");
            return output;
        }
        catch
        {
            FileRules.Release(output);
            try { if (File.Exists(output)) File.Delete(output); } catch { }
            throw;
        }
        finally
        {
            FileRules.SafeDeleteDirectory(work);
        }
    }
}
