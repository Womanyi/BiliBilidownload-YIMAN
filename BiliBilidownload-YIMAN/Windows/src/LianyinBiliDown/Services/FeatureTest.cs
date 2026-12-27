using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>v1.2 功能专项自测：搜索、收藏夹翻页、本地缓存扫描/合成、ETA 与 FFmpeg 进度。</summary>
public static class FeatureTest
{
    private static string _log = "";
    private static int _pass, _fail;

    private static void Line(string s)
    {
        try { File.AppendAllText(_log, s + Environment.NewLine, Encoding.UTF8); } catch { }
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Line($"PASS  {name}" + (detail.Length > 0 ? "  ·  " + detail : "")); }
        else { _fail++; Line($"FAIL  {name}" + (detail.Length > 0 ? "  ·  " + detail : "")); }
    }

    private static async Task RunCheckAsync(string name, Func<Task<string>> action)
    {
        try { var detail = await action(); _pass++; Line($"PASS  {name}" + (detail.Length > 0 ? "  ·  " + detail : "")); }
        catch (Exception ex) { _fail++; Line($"FAIL  {name} -> {ex.GetType().Name}: {ex.Message}"); }
    }

    public static async Task<int> RunAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        _log = Path.Combine(outDir, "featuretest-result.txt");
        File.WriteAllText(_log, "", Encoding.UTF8);
        _pass = _fail = 0;
        var work = Path.Combine(outDir, "work");
        try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
        Directory.CreateDirectory(work);
        AppPaths.EnsureDirectories();
        Line($"涟音 BiliDown v{AppInfo.Version} 功能专项自测  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Line($"Ffmpeg={AppPaths.FfmpegPath} Exists={File.Exists(AppPaths.FfmpegPath)}");
        Line("");

        // ---------------- ETA / 进度属性
        Check("下载任务 ETA 计算", new DownloadTask
        {
            Media = new MediaInfo(), Episode = new EpisodeItem(), TotalBytes = 100L * 1024 * 1024, DownloadedBytes = 50L * 1024 * 1024,
            Status = DownloadStatus.Downloading, SpeedBps = 10L * 1024 * 1024
        }.EtaText == "00:05", "50 MiB 剩余 / 10 MiB/s 应为 00:05");
        Check("未知速度时 ETA 显示 --:--", new DownloadTask
        {
            Media = new MediaInfo(), Episode = new EpisodeItem(), TotalBytes = 100, DownloadedBytes = 10,
            Status = DownloadStatus.Downloading, SpeedBps = 0
        }.EtaText == "--:--");
        Check("FFmpeg 合成百分比属性", new DownloadTask { Media = new MediaInfo(), Episode = new EpisodeItem(), MergeProgress = 0.456 }.MergePercent == 46);

        // ---------------- 本地 B 站缓存扫描与合成（真实 FFmpeg）
        var cacheRoot = Path.Combine(work, "bili-cache");
        var cacheDir = Path.Combine(cacheRoot, "123456", "789012");
        Directory.CreateDirectory(cacheDir);
        var ffmpeg = AppPaths.FfmpegPath;
        if (!File.Exists(ffmpeg))
        {
            Line("FAIL  未找到 FFmpeg，跳过本地缓存与封装进度测试");
            _fail++;
        }
        else
        {
            // 生成 3 秒测试视频轨与音频轨（仅用于本地自测）
            var vPath = Path.Combine(cacheDir, "video.m4s");
            var aPath = Path.Combine(cacheDir, "audio.m4s");
            try
            {
                await RunProcessAsync(ffmpeg, new[] { "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=size=320x180:rate=25:duration=3", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-movflags", "+faststart", "-f", "mp4", vPath });
                await RunProcessAsync(ffmpeg, new[] { "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=3", "-c:a", "aac", "-b:a", "96k", "-f", "mp4", aPath });
            }
            catch (Exception ex) { Line("FAIL  生成测试音视频轨失败：" + ex.Message); _fail++; }
            File.WriteAllText(Path.Combine(cacheDir, "entry.json"), JsonSerializer.Serialize(new
            {
                title = "番剧测试标题", download_title = "番剧测试标题", download_subtitle = "第 1 话 测试", type_tag = "80",
                cover = "//i0.hdslb.com/test.jpg", page_data = new { part = "第 1 话 测试", duration = 3 }
            }), Encoding.UTF8);

            await RunCheckAsync("扫描本地 B 站缓存", async () =>
            {
                await Task.Yield();
                var items = LocalCacheScanner.Scan(cacheRoot);
                if (items.Count != 1) throw new Exception($"应扫描到 1 条，实际 {items.Count}");
                var it = items[0];
                if (!it.Title.Contains("第 1 话")) throw new Exception("标题解析异常：" + it.Title);
                if (it.Quality != "1080P 高清") throw new Exception("画质解析异常：" + it.Quality);
                if (!it.HasAudio || it.TotalBytes <= 0 || it.DurationMs != 3000) throw new Exception("音轨/大小/时长解析异常");
                return $"{it.Title} · {it.Quality} · {it.SizeText}";
            });

            await RunCheckAsync("本地缓存 FFmpeg 无损合成为 MP4", async () =>
            {
                var items = LocalCacheScanner.Scan(cacheRoot);
                var outDir2 = Path.Combine(work, "local-out");
                var progresses = new List<double>();
                var output = await LocalCacheMuxer.MergeAsync(items[0], outDir2, CancellationToken.None, p => { lock (progresses) progresses.Add(p); });
                if (!File.Exists(output) || new FileInfo(output).Length < 10000) throw new Exception("输出文件不存在或过小");
                if (progresses.Count == 0) throw new Exception("未收到 FFmpeg 进度回调");
                if (progresses.Max() < 0.99) throw new Exception($"进度未达到 100%：{progresses.Max():0.###}");
                var streams = await ProbeAsync(output);
                if (!streams.Contains("h264") || !streams.Contains("aac")) throw new Exception("封装结果缺少 H.264/AAC 流：" + streams);
                return $"{Path.GetFileName(output)} · {new FileInfo(output).Length} bytes · progressCallbacks={progresses.Count} max={progresses.Max():0.###}";
            });

            await RunCheckAsync("下载任务 Muxer FFmpeg 进度回调", async () =>
            {
                var task = new DownloadTask
                {
                    Media = new MediaInfo { Title = "mux-test" },
                    Episode = new EpisodeItem { Title = "p1", DurationMs = 3000 },
                    DisplayTitle = "mux-test",
                    OutputStem = "mux-test-progress"
                };
                Directory.CreateDirectory(task.TempDir);
                File.Copy(vPath, Path.Combine(task.TempDir, "video.m4s"), true);
                File.Copy(aPath, Path.Combine(task.TempDir, "audio.m4s"), true);
                var plan = new ResolvedPlan
                {
                    Media = task.Media, Episode = task.Episode,
                    Video = new VideoFormat { Id = 80, ShortName = "1080P 高清" },
                    Audio = new AudioFormat { Id = 30280, ShortName = "高码率音频" },
                    OutputDirectory = Path.Combine(work, "mux-out"), OutputStem = "mux-test-progress"
                };
                var progresses = new List<double>();
                var output = await Muxer.MuxAsync(task, plan, CancellationToken.None, p => { lock (progresses) progresses.Add(p); });
                if (!File.Exists(output) || new FileInfo(output).Length < 10000) throw new Exception("Muxer 输出不存在");
                if (progresses.Count == 0) throw new Exception("未收到 Muxer 进度回调");
                if (progresses.Max() < 0.99) throw new Exception($"Muxer 进度未达到 100%：{progresses.Max():0.###}");
                FileRules.SafeDeleteDirectory(task.TempDir);
                return $"{Path.GetFileName(output)} · callbacks={progresses.Count} max={progresses.Max():0.###}";
            });
        }

        // ---------------- 真实 B 站接口
        var settings = SettingsStore.Load();
        using var http = HttpClientFactory.Create(settings);
        var cred = new CredentialStore();
        cred.Load();
        var api = new BiliApiClient(http, cred);
        if (cred.HasCookie)
        {
            try
            {
                var profile = await api.RefreshNavAsync();
                Line($"账号：{profile.Name} 登录={profile.IsLogin}");
            }
            catch (Exception ex) { Line("WARN 账号刷新失败：" + ex.Message); }
        }

        await RunCheckAsync("搜索视频", async () =>
        {
            var page = await SearchWithRetryAsync(api, "凡人修仙传", "video", 1);
            if (page.Items.Count == 0) throw new Exception("没有返回视频结果");
            if (!page.Items.Any(x => x.Bvid.Length > 0 && x.Link.Contains("/video/"))) throw new Exception("视频结果缺少 BV/链接");
            return $"page={page.Page}/{page.NumPages} total={page.Total} items={page.Items.Count} first={page.Items[0].Title}";
        });
        await Task.Delay(700);
        await RunCheckAsync("搜索番剧", async () =>
        {
            var page = await SearchWithRetryAsync(api, "凡人修仙传", "bangumi", 1);
            if (page.Items.Count == 0) throw new Exception("没有返回番剧结果");
            if (!page.Items.Any(x => x.SeasonId > 0 && x.Link.Contains("/bangumi/play/ss"))) throw new Exception("番剧结果缺少 season_id/链接");
            return $"page={page.Page}/{page.NumPages} total={page.Total} items={page.Items.Count} first={page.Items[0].Title} season={page.Items[0].SeasonId}";
        });

        if (cred.HasCookie && api.CurrentUser.IsLogin)
        {
            await RunCheckAsync("收藏夹分页读取（第 1 页 + 第 2 页）", async () =>
            {
                var folders = await api.GetFavoriteFoldersAsync();
                if (folders.Count == 0) throw new Exception("没有收藏夹");
                var folder = folders.OrderByDescending(f => f.MediaCount).First();
                var p1 = await api.GetFavoritePageAsync(folder.Id, 1, 40);
                if (p1.Items.Count == 0) throw new Exception("第 1 页为空");
                if (p1.Total <= 40)
                {
                    return $"收藏夹「{folder.Title}」total={p1.Total}，不足 2 页，仅验证第 1 页 {p1.Items.Count} 条";
                }
                await Task.Delay(300);
                var p2 = await api.GetFavoritePageAsync(folder.Id, 2, 40);
                if (p2.Items.Count == 0) throw new Exception("第 2 页为空");
                var overlap = p1.Items.Select(i => i.LinkOrVideo).Intersect(p2.Items.Select(i => i.LinkOrVideo)).Count();
                if (overlap > 0) throw new Exception($"第 1/2 页有 {overlap} 条重复");
                return $"收藏夹「{folder.Title}」total={p1.Total} numPages={p1.NumPages} p1={p1.Items.Count} p2={p2.Items.Count} hasMore={p1.HasMore}";
            });
        }
        else Line("WARN 未登录或 Cookie 失效，跳过收藏夹分页真实接口测试");

        Line("");
        Line($"SUMMARY  PASS={_pass}  FAIL={_fail}  TIME={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        return _fail == 0 ? 0 : 1;
    }

    private static async Task<SearchPage> SearchWithRetryAsync(BiliApiClient api, string keyword, string type, int page)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { return await api.SearchAsync(keyword, type, page); }
            catch (BiliApiException ex) when (ex.Code == 412 && attempt < 2) { last = ex; await Task.Delay(1800 * (attempt + 1)); }
        }
        throw last ?? new Exception("搜索失败");
    }

    private static async Task RunProcessAsync(string exe, string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new Exception("无法启动进程：" + exe);
        var errTask = p.StandardError.ReadToEndAsync();
        var outTask = p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        var err = await errTask; _ = await outTask;
        if (p.ExitCode != 0) throw new Exception($"{Path.GetFileName(exe)} 退出码 {p.ExitCode}：{err}");
    }

    private static async Task<string> ProbeAsync(string file)
    {
        // 用 ffmpeg -i 读取流信息（stderr）
        var psi = new ProcessStartInfo
        {
            FileName = AppPaths.FfmpegPath, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        psi.ArgumentList.Add("-hide_banner"); psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(file);
        using var p = Process.Start(psi)!;
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return err;
    }
}
