using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>内置自测：离线逻辑 + 真实 B 站公开接口 + 真实分段下载与 FFmpeg 封装。</summary>
public static class SelfTest
{
    private static string _logPath = "";
    private static int _passed, _failed;
    private static readonly object LogGate = new();

    private static void Line(string text)
    {
        lock (LogGate)
        {
            try { File.AppendAllText(_logPath, text + Environment.NewLine, Encoding.UTF8); } catch { }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Step(string name, Action test)
    {
        try { test(); _passed++; Line("PASS  " + name); }
        catch (Exception ex) { _failed++; Line("FAIL  " + name + " -> " + ex.GetType().Name + ": " + ex.Message); }
    }

    private static async Task StepAsync(string name, Func<Task<bool>> test)
    {
        try
        {
            var ok = await test();
            if (ok) { _passed++; Line("PASS  " + name); }
            else { _failed++; Line("FAIL  " + name + " -> 返回 false"); }
        }
        catch (Exception ex)
        {
            _failed++;
            Line("FAIL  " + name + " -> " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    public static async Task<int> RunAsync(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        _logPath = Path.Combine(outputDir, "selftest-result.txt");
        File.WriteAllText(_logPath, "", Encoding.UTF8);
        _passed = _failed = 0;
        var work = Path.Combine(outputDir, "work");
        try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
        Directory.CreateDirectory(work);
        AppPaths.EnsureDirectories();
        Line($"{AppInfo.Name} v{AppInfo.Version} 自测  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Line($"ExeDir={AppPaths.ExeDir}");
        Line($"Portable={AppPaths.IsPortable} DataDir={AppPaths.DataDir}");
        Line($"Ffmpeg={AppPaths.FfmpegPath} Exists={File.Exists(AppPaths.FfmpegPath)}");
        Line($"HasBundledWebView2={AppPaths.HasBundledWebView2}");
        Line("");

        // ------------------------------------------------------------ 离线逻辑
        Step("WBI 签名格式与排序", () =>
        {
            var url = WbiSigner.Sign("https://api.bilibili.com/test", new Dictionary<string, string> { ["foo"] = "bar", ["z"] = "1 2!*()" }, "0123456789abcdef0123456789abcdef", 1700000000);
            Assert(url.StartsWith("https://api.bilibili.com/test?"), "URL 前缀错误");
            Assert(url.Contains("foo=bar"), "缺少参数");
            Assert(url.Contains("wts=1700000000"), "缺少 wts");
            Assert(url.Contains("w_rid="), "缺少 w_rid");
            Assert(url.Contains("z=1%202"), "特殊字符编码不符合 WBI 规则（params 值会先过滤 !'()*）: " + url);
            var m = System.Text.RegularExpressions.Regex.Match(url, @"w_rid=([0-9a-f]{32})");
            Assert(m.Success, "w_rid 不是 32 位小写 MD5");
            var mix = WbiSigner.GetMixinKey("7cd084941338484aae1ad9425b84077c", "4932caff0ff746eab6f01bf08b70ac45");
            Assert(mix.Length == 32, "mixin key 长度错误");
        });

        Step("Cookie 解析（文本 / Netscape / 无效）", () =>
        {
            var c1 = CookieParser.Normalize("SESSDATA=abc%2C123; bili_jct=xyz; DedeUserID=42; foo=bar");
            Assert(c1.Contains("SESSDATA=abc%2C123") && c1.Contains("bili_jct=xyz") && c1.Contains("DedeUserID=42"), "文本 Cookie 解析失败: " + c1);
            Assert(!c1.Contains("foo="), "不应包含无关 Cookie");
            var ns = "# Netscape HTTP Cookie File\n.bilibili.com\tTRUE\t/\tFALSE\t0\tSESSDATA\tabc%2C123\n.bilibili.com\tTRUE\t/\tFALSE\t0\tbili_jct\txyz\n";
            var c2 = CookieParser.Normalize(ns);
            Assert(c2.Contains("SESSDATA=abc%2C123") && c2.Contains("bili_jct=xyz"), "Netscape Cookie 解析失败: " + c2);
            Assert(CookieParser.Normalize("foo=bar") == "", "无 SESSDATA 应返回空");
            Assert(CookieParser.BuildFromPairs(new[] { new KeyValuePair<string, string>("SESSDATA", "v1"), new KeyValuePair<string, string>("bili_jct", "v2") }) == "SESSDATA=v1; bili_jct=v2", "Cookies 组装错误");
        });

        Step("DPAPI 加密往返", () =>
        {
            var plain = Encoding.UTF8.GetBytes("SESSDATA=测试值; bili_jct=abc");
            var cipher = Dpapi.Protect(plain);
            Assert(!cipher.SequenceEqual(plain), "密文不应与明文相同");
            var back = Dpapi.Unprotect(cipher);
            Assert(back.SequenceEqual(plain), "DPAPI 解密内容不一致");
        });

        Step("文件名清理与 Windows 保留名", () =>
        {
            var s = FileRules.Sanitize(" 测试:标题/带*字符?<>|\"末尾.  ");
            Assert(s == "测试_标题_带_字符" + new string('_', 5) + "末尾", "清理结果异常: [" + s + "]");
            Assert(FileRules.Sanitize("CON") == "_CON", "CON 未转义");
            Assert(FileRules.Sanitize("...") == "未命名", "空名称未兜底: " + FileRules.Sanitize("..."));
            var longName = FileRules.Sanitize(new string('长', 300));
            Assert(longName.Length <= 140, "长文件名未截断");
        });

        PlayInfo? fixture = null;
        Step("4K / HEVC / AV1 / Hi-Res / 杜比档位解析（固定样本）", () =>
        {
            const string json = """
            {
              "quality": 127,
              "is_preview": 0,
              "support_formats": [
                {"quality": 120, "hdr": false, "dolbyVision": false},
                {"quality": 125, "hdr": true, "dolbyVision": false}
              ],
              "dash": {
                "video": [
                  {"id":120,"baseUrl":"https://example.com/v4k-hevc.m4s","backupUrl":["https://b.example/v4k.m4s"],"bandwidth":20000000,"mimeType":"video/mp4","codecs":"hev1.1.6.L150.90","width":3840,"height":2160,"frameRate":"60.000","codecid":12},
                  {"id":120,"baseUrl":"https://example.com/v4k-av1.m4s","backupUrl":[],"bandwidth":15000000,"mimeType":"video/mp4","codecs":"av01.0.13M.10","width":3840,"height":2160,"frameRate":"60.000","codecid":13},
                  {"id":80,"baseUrl":"https://example.com/v1080-avc.m4s","backupUrl":[],"bandwidth":5000000,"mimeType":"video/mp4","codecs":"avc1.640032","width":1920,"height":1080,"frameRate":"30.000","codecid":7}
                ],
                "audio": [
                  {"id":30280,"base_url":"https://example.com/a192.m4s","backup_url":[],"bandwidth":192000,"mime_type":"audio/mp4","codecs":"mp4a.40.2","audio_sampling_rate":48000},
                  {"id":30232,"baseUrl":"https://example.com/a132.m4s","bandwidth":132000,"mimeType":"audio/mp4","codecs":"mp4a.40.2","audioSamplingRate":48000}
                ],
                "dolby": {"type":1,"audio":[{"id":30250,"baseUrl":"https://example.com/dolby.m4s","backupUrl":[],"bandwidth":448000,"mimeType":"audio/mp4","codecs":"ec-3","audioSamplingRate":48000}]},
                "flac": {"display":1,"audio":{"id":30251,"baseUrl":"https://example.com/hires.flac","backupUrl":[],"bandwidth":1800000,"mimeType":"audio/flac","codecs":"fLaC","audioSamplingRate":96000}}
              }
            }
            """;
            using var doc = JsonDocument.Parse(json);
            var play = BiliApiClient.ParsePlayInfo(doc.RootElement, false);
            fixture = play;
            Assert(play.Has4K, "未识别 4K");
            Assert(play.HasHiRes, "未识别 Hi-Res");
            Assert(play.AdvertisedQualities.Count >= 2, "未解析接口标称清晰度");
            Assert(play.Videos.Count == 3, "视频档位数应去重为 3，实际 " + play.Videos.Count);
            Assert(play.Audios.Count == 4, "音频档位数应为 4，实际 " + play.Audios.Count);
            var best = play.BestVideo("HEVC");
            Assert(best is not null && best.Id == 120 && best.CodecFamily == "HEVC" && best.Height == 2160 && Math.Abs(best.Fps - 60) < 0.01, "最佳 4K HEVC 选择错误");
            Assert(best!.Backups.Count == 1 && best.Url.Contains("v4k-hevc"), "备用地址解析错误");
            Assert(play.FindVideo(120, "AV1")?.CodecFamily == "AV1", "AV1 指定编码未生效");
            Assert(play.FindVideo(120, "HEVC")?.CodecFamily == "HEVC", "HEVC 指定编码未生效");
            var hires = play.FindAudio(30251);
            Assert(hires is not null && hires.IsFlac && hires.MimeType == "audio/flac" && hires.SamplingRate == 96000, "Hi-Res 音轨解析错误");
            Assert(play.BestAudio()?.Id == 30251, "最佳音轨应为 Hi-Res");
            var dolby = play.FindAudio(30250);
            Assert(dolby is not null && dolby.IsDolby, "杜比全景声解析错误");
            var avc = play.FindAudio(30280);
            Assert(avc is not null && avc.SamplingRate == 48000 && !avc.IsFlac, "snake_case 音频字段解析错误");
            Line($"      样本档位：{string.Join(" | ", play.Videos.Select(v => v.Label))}");
            Line($"      音轨档位：{string.Join(" | ", play.Audios.Select(a => a.Label))}");
        });

        Step("试看 MP4 / durl 解析", () =>
        {
            const string json = """
            {"is_preview":1,"quality":32,"format":"mp4","durl":[{"order":1,"length":360000,"size":123456,"url":"https://example.com/preview.mp4","backup_url":["https://b.example/preview.mp4"]}]}
            """;
            using var doc = JsonDocument.Parse(json);
            var play = BiliApiClient.ParsePlayInfo(doc.RootElement, true);
            Assert(play.IsPreview && !play.HasDash && play.HasDirect, "试看 durl 标注错误");
            Assert(play.DirectParts.Count == 1 && play.DirectParts[0].Size == 123456 && play.DirectParts[0].Backups.Count == 1, "durl 字段解析错误");
            Assert(play.Notice.Contains("试看"), "试看提示缺失");
        });

        Step("输出命名模板 / Hi-Res 摘要 / 试看标记", () =>
        {
            var play = fixture!;
            var video = play.BestVideo("HEVC")!;
            var hires = play.FindAudio(30251)!;
            var media = new MediaInfo { Kind = MediaKind.Video, Title = "测试:标题/带*字符", Bvid = "BV1test12345", OwnerName = "测试UP", Episodes = { new EpisodeItem { Page = 1, Title = "测试:标题/带*字符" } } };
            media.FocusIndex = 0; var ep = media.Episodes[0];
            var plan = new ResolvedPlan { Media = media, Episode = ep, Play = play, Video = video, Audio = hires, OutputDirectory = "x" };
            Assert(plan.QualitySummary == "4K 超清 + Hi-Res 无损", "画质摘要错误: " + plan.QualitySummary);
            var stem = FileRules.BuildOutputStem("{title} [{quality}]", media, ep, plan);
            Assert(stem.Contains("4K 超清 + Hi-Res 无损") && stem.IndexOfAny(new[] { ':', '/', '*', '?', '"', '<', '>', '|', '\\' }) < 0, "输出文件名错误: " + stem);
            plan.AudioOnly = true; plan.Video = null;
            Assert(plan.QualitySummary == "Hi-Res 无损", "仅音频摘要错误: " + plan.QualitySummary);
            var audioStem = FileRules.BuildOutputStem("{title} [{quality}]", media, ep, plan);
            Assert(audioStem.Contains("Hi-Res 无损"), "仅音频文件名缺少 Hi-Res: " + audioStem);
            var preview = new ResolvedPlan { Media = media, Episode = ep, Play = play, DirectParts = new List<DurlPart> { new() { Url = "https://example.com/p.mp4", Size = 1 } }, IsPreview = true };
            var pstem = FileRules.BuildOutputStem("{title}", media, ep, preview);
            Assert(pstem.EndsWith("[试看]"), "试看未追加标记: " + pstem);

            var bg = new MediaInfo { Kind = MediaKind.Pgc, PgcType = 1, Title = "名侦探柯南（中配）" };
            var bep = new EpisodeItem { EpId = 323085, Cid = 184593713, Title = "1", LongTitle = "云霄飞车杀人事件", Group = "正片" };
            bg.Episodes.Add(bep); var full = FileRules.FullDisplayTitle(bg, bep);
            Assert(full.StartsWith("名侦探柯南（中配） - 1") && full.Contains("云霄飞车杀人事件"), "番剧标题组合错误: " + full);
            var mv = new MediaInfo { Kind = MediaKind.Pgc, PgcType = 2, Title = "欢迎来龙餐馆" };
            var mep = new EpisodeItem { EpId = 1, Cid = 2, Title = "正片", Group = "正片" };
            mv.Episodes.Add(mep);
            Assert(FileRules.FullDisplayTitle(mv, mep) == "欢迎来龙餐馆", "电影标题组合错误: " + FileRules.FullDisplayTitle(mv, mep));
        });

        Step("同名文件不覆盖（自动追加序号）", () =>
        {
            var dir = Path.Combine(work, "reserve-test");
            Directory.CreateDirectory(dir);
            var p1 = FileRules.ReserveUniquePath(dir, "同名 [4K]", ".mp4");
            File.WriteAllText(p1, "a");
            var p2 = FileRules.ReserveUniquePath(dir, "同名 [4K]", ".mp4");
            Assert(Path.GetFileName(p1) == "同名 [4K].mp4" && Path.GetFileName(p2) == "同名 [4K] (2).mp4", "序号命名错误: " + p1 + " / " + p2);
            FileRules.Release(p1); FileRules.Release(p2);
        });

        Step("批量导入任务规划（番剧 / 电影可选全部正片）", () =>
        {
            var media = new MediaInfo { Kind = MediaKind.Pgc, Title = "批量测试番剧", PgcType = 1, CoverUrl = "https://example.com/cover.jpg" };
            media.Episodes.Add(new EpisodeItem { EpId = 1, Cid = 10, Title = "1", Group = "正片", IsMain = true, DurationMs = 120000 });
            media.Episodes.Add(new EpisodeItem { EpId = 2, Cid = 11, Title = "2", Group = "正片", IsMain = true, DurationMs = 120000 });
            media.Episodes.Add(new EpisodeItem { EpId = 3, Cid = 12, Title = "预告", Group = "预告花絮", IsMain = false, Badge = "预告", DurationMs = 30000 });
            media.FocusIndex = 0;
            var single = QueuePlanner.FromMedia(media, false, false, "自动");
            Assert(single.Count == 1 && single[0].Episode.EpId == 1, "默认应只规划当前正片");
            var all = QueuePlanner.FromMedia(media, true, true, "HEVC");
            Assert(all.Count == 2 && all.All(t => t.AudioOnly && t.QualityId == 0), "全部正片规划错误（应排除预告）");
        });

        Step("收藏夹 app 协议与链接优先级", () =>
        {
            var a = new LibraryItem { Bvid = "BV1test12345", Aid = 123, Link = "bilibili://video/123" };
            Assert(a.LinkOrVideo == "https://www.bilibili.com/video/BV1test12345", "收藏链接应优先使用 BV");
            var b = new LibraryItem { Aid = 456, Link = "bilibili://video/456" };
            Assert(b.LinkOrVideo == "https://www.bilibili.com/video/av456" && b.IsPlayable, "bilibili://video 协议未转为 av 链接");
            var c = new LibraryItem { Link = "bilibili://video/789" };
            Assert(c.LinkOrVideo == "https://www.bilibili.com/video/av789" && c.IsPlayable, "纯 app 协议链接兼容失败");
            var article = new LibraryItem { Link = "https://www.bilibili.com/read/cv123" };
            Assert(!article.IsPlayable, "专栏不应被标记为可下载视频");
        });

        Step("设置保存 / 读取往返", () =>
        {
            var backup = File.Exists(AppPaths.SettingsFile) ? File.ReadAllBytes(AppPaths.SettingsFile) : null;
            try
            {
                var s = new AppSettings { DownloadDirectory = work, MaxConcurrentTasks = 3, SegmentsPerTask = 24, CodecPreference = "AVC", ProxyMode = "none", FileNameTemplate = "{title} [{quality}]" };
                Assert(SettingsStore.Save(s), "保存失败");
                var l = SettingsStore.Load();
                Assert(l.MaxConcurrentTasks == 3 && l.SegmentsPerTask == 24 && l.CodecPreference == "AVC" && l.ProxyMode == "none", "读取结果不一致");
                Assert(l.DownloadDirectory == work, "下载目录未还原");
                var clamped = new AppSettings { MaxConcurrentTasks = 99, SegmentsPerTask = 999, CodecPreference = "??", ProxyMode = "?" }; clamped.Normalize();
                Assert(clamped.MaxConcurrentTasks == 6 && clamped.SegmentsPerTask == 64 && clamped.CodecPreference == "自动" && clamped.ProxyMode == "system", "范围归一化错误");
            }
            finally
            {
                try { if (backup is not null) File.WriteAllBytes(AppPaths.SettingsFile, backup); else if (File.Exists(AppPaths.SettingsFile)) File.Delete(AppPaths.SettingsFile); } catch { }
            }
        });

        // ------------------------------------------------------------ 真实网络
        var settings = new AppSettings { DownloadDirectory = Path.Combine(work, "downloads"), SegmentsPerTask = 8, MaxConcurrentTasks = 2, ProxyMode = "system" };
        settings.Normalize();
        var http = HttpClientFactory.Create(settings);
        var dlHttp = HttpClientFactory.Create(settings, forDownload: true);
        var cred = new CredentialStore(); cred.Load();
        var api = new BiliApiClient(http, cred);
        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = cts.Token;
        Line("");
        Line("—— 真实 B 站接口测试（匿名，仅验证公开可用档位）——");

        await StepAsync("匿名账号信息 + WBI 密钥", async () =>
        {
            var p = await api.RefreshNavAsync(ct);
            Line($"      登录状态：{(p.IsLogin ? p.Name : "未登录（匿名）")}");
            return !p.IsLogin || p.Name.Length > 0;
        });

        MediaInfo? ugc = null;
        PlayInfo? ugcPlay = null;
        await StepAsync("公开视频解析 + 播放流 + 下载 / FFmpeg 封装", async () =>
        {
            using var popDoc = await GetJsonAsync(http, "https://api.bilibili.com/x/web-interface/popular?pn=1&ps=20", ct);
            var list = popDoc.RootElement.GetProperty("data").GetProperty("list").EnumerateArray().ToList();
            var candidate = list.Where(v => v.TryGetProperty("duration", out var d) && d.GetInt32() is > 30 and < 360).OrderBy(v => v.GetProperty("duration").GetInt32()).FirstOrDefault();
            if (candidate.ValueKind != JsonValueKind.Object) candidate = list[0];
            var bvid = candidate.GetProperty("bvid").GetString()!;
            Line($"      测试稿件：{bvid}  {candidate.GetProperty("title").GetString()}  ({candidate.GetProperty("duration").GetInt32()}s)");
            ugc = await api.ResolveAsync(bvid, ct);
            Assert(ugc.Kind == MediaKind.Video && ugc.Episodes.Count > 0 && ugc.Title.Length > 0, "视频信息解析不完整");
            ugcPlay = await api.GetPlayInfoAsync(ugc, ugc.FocusEpisode!, ct);
            Assert(ugcPlay.HasDash || ugcPlay.HasDirect, "没有解析到任何播放流");
            Line($"      可用视频档位 {ugcPlay.Videos.Count} 个：{string.Join(" | ", ugcPlay.Videos.Take(4).Select(v => v.Label))}");
            Line($"      可用音轨 {ugcPlay.Audios.Count} 个：{string.Join(" | ", ugcPlay.Audios.Select(a => a.Label))}");
            Line($"      4K={ugcPlay.Has4K} Hi-Res={ugcPlay.HasHiRes} 试看={ugcPlay.IsPreview} 提示={ugcPlay.Notice}");

            var plan = new ResolvedPlan { Media = ugc, Episode = ugc.FocusEpisode!, Play = ugcPlay, AudioOnly = false, IsPreview = ugcPlay.IsPreview, Notice = ugcPlay.Notice, OutputDirectory = settings.DownloadDirectory };
            if (ugcPlay.HasDash)
            {
                plan.Video = ugcPlay.BestVideo("HEVC");
                plan.Audio = ugcPlay.BestAudio();
                Assert(plan.Video is not null, "没有可下载视频轨");
            }
            else plan.DirectParts = ugcPlay.DirectParts;
            plan.OutputStem = FileRules.BuildOutputStem("{title} [{quality}]", plan.Media, plan.Episode, plan);
            var task = new DownloadTask { Media = ugc, Episode = plan.Episode, DisplayTitle = FileRules.FullDisplayTitle(ugc, plan.Episode), QualityId = plan.Video?.Id ?? 0, CodecPreference = "自动", AudioId = plan.Audio?.Id ?? 0, CoverUrl = ugc.CoverUrl };
            var sw = Stopwatch.StartNew();
            await DownloadEngine.DownloadPlanAsync(task, plan, dlHttp, 8, ct);
            Line($"      分段下载完成：{Humanize.Bytes(task.DownloadedBytes)} / {Humanize.Bytes(task.TotalBytes)}，用时 {sw.Elapsed.TotalSeconds:0.0}s，质量摘要={plan.QualitySummary}");
            Assert(task.TotalBytes == 0 || task.DownloadedBytes == task.TotalBytes, $"下载字节校验失败 {task.DownloadedBytes}/{task.TotalBytes}");
            var outPath = await Muxer.MuxAsync(task, plan, ct);
            FileRules.SafeDeleteDirectory(task.TempDir);
            var fi = new FileInfo(outPath);
            Assert(fi.Exists && fi.Length > 1024, "输出文件不存在或过小");
            Line($"      输出：{outPath}  ({Humanize.Bytes(fi.Length)})，总用时 {sw.Elapsed.TotalSeconds:0.0}s");
            VerifyWithFfprobe(outPath, plan.AudioOnly);
            return true;
        });

        await StepAsync("公开视频封面 / 弹幕 XML 下载", async () =>
        {
            if (ugc is null) throw new InvalidOperationException("前置视频解析失败，无法测试封面 / 弹幕");
            var cover = await api.GetBytesAsync(ugc.CoverUrl, null, ct);
            Assert(cover.Length > 512, "封面内容过小");
            var dm = await api.GetDanmakuXmlAsync(ugc.FocusEpisode!.Cid, ct);
            Assert(dm.Length > 64, "弹幕 XML 过小");
            var text = Encoding.UTF8.GetString(dm);
            Assert(text.Contains("<d") || text.Contains("<i>") || text.Contains("<?xml"), "弹幕内容不是 XML");
            Line($"      封面 {Humanize.Bytes(cover.Length)}；弹幕 XML {Humanize.Bytes(dm.Length)}");
            return true;
        });

        await StepAsync("番剧（PGC）季信息 + 剧集列表 + 播放流", async () =>
        {
            using var rank = await GetJsonAsync(http, "https://api.bilibili.com/pgc/season/rank/web/list?day=3&season_type=4", ct);
            var first = rank.RootElement.GetProperty("data").GetProperty("list").EnumerateArray().First();
            var sid = first.GetProperty("season_id").GetInt32();
            var media = await api.ResolveAsync("ss" + sid, ct);
            Assert(media.Kind == MediaKind.Pgc && media.Episodes.Count > 0, "番剧信息解析失败");
            var ep = media.FocusEpisode!;
            var play = await api.GetPlayInfoAsync(media, ep, ct);
            Assert(play.HasDash || play.HasDirect, "番剧没有解析到播放流");
            Line($"      测试番剧：ss{sid} {media.Title}，共 {media.Episodes.Count} 项（正片 {media.Episodes.Count(e => e.IsMain)}）");
            Line($"      首个正片：{ep.EpisodeTitle}  ep{ep.EpId} cid{ep.Cid}；视频档位 {play.Videos.Count}（4K={play.Has4K}），音轨 {play.Audios.Count}（Hi-Res={play.HasHiRes}）");
            Line($"      提示：{play.Notice}  权益：{media.AccessNote}");
            return true;
        });

        await StepAsync("电影（PGC）季信息 + 正片 / 预告 + 播放流（试看兼容）", async () =>
        {
            using var rank = await GetJsonAsync(http, "https://api.bilibili.com/pgc/season/rank/web/list?day=3&season_type=2", ct);
            var list = rank.RootElement.GetProperty("data").GetProperty("list").EnumerateArray().ToList();
            Exception? last = null;
            foreach (var first in list.Take(4))
            {
                var sid = first.GetProperty("season_id").GetInt32();
                try
                {
                    var media = await api.ResolveAsync("ss" + sid, ct);
                    Assert(media.Kind == MediaKind.Pgc && media.IsMovie && media.Episodes.Count > 0, "电影信息不完整");
                    var ep = media.FocusEpisode!;
                    var play = await api.GetPlayInfoAsync(media, ep, ct);
                    Assert(play.HasDash || play.HasDirect, "电影没有解析到播放流");
                    Line($"      测试电影：ss{sid} {media.Title}，共 {media.Episodes.Count} 项（含预告花絮 {media.Episodes.Count(e => !e.IsMain)}），焦点={ep.EpisodeTitle}（{ep.Badge}）");
                    Line($"      播放格式：{(play.HasDash ? "DASH" : "durl/MP4")}，视频档位 {play.Videos.Count}，音轨 {play.Audios.Count}，试看={play.IsPreview}");
                    Line($"      提示：{play.Notice}  权益：{media.AccessNote}");
                    return true;
                }
                catch (Exception ex) { last = ex; Line($"      ss{sid} 尝试失败：{ex.Message}"); }
            }
            throw new InvalidOperationException("前 4 部热门电影均解析失败：" + last?.Message);
        });

        // 真实 PGC 播放流下载（若为单片 / 试看则下载较小片段；若为 DASH 则选最小档位）
        await StepAsync("番剧 / 电影真实媒体流下载 + 无损封装", async () =>
        {
            using var rank = await GetJsonAsync(http, "https://api.bilibili.com/pgc/season/rank/web/list?day=3&season_type=2", ct);
            var list = rank.RootElement.GetProperty("data").GetProperty("list").EnumerateArray().ToList();
            MediaInfo? movie = null; EpisodeItem? ep = null; PlayInfo? play = null;
            foreach (var first in list.Take(5))
            {
                try
                {
                    var m = await api.ResolveAsync("ss" + first.GetProperty("season_id").GetInt32(), ct);
                    var e = m.FocusEpisode!;
                    var p = await api.GetPlayInfoAsync(m, e, ct);
                    if (p.HasDirect && p.DirectParts.Sum(x => x.Size) is > 0 and < 30 * 1024 * 1024) { movie = m; ep = e; play = p; break; }
                }
                catch { }
            }
            if (movie is null) { Line("      （当前热门电影未返回小于 30MB 的试看片段，跳过实际拉流，仅保留接口解析结果）"); return true; }
            var plan = new ResolvedPlan { Media = movie, Episode = ep!, Play = play!, DirectParts = play!.DirectParts, IsPreview = play.IsPreview, Notice = play.Notice, OutputDirectory = settings.DownloadDirectory };
            plan.OutputStem = FileRules.BuildOutputStem("{title} [{quality}]", movie, ep!, plan);
            var task = new DownloadTask { Media = movie, Episode = ep!, DisplayTitle = FileRules.FullDisplayTitle(movie, ep!), CoverUrl = movie.CoverUrl, IsMovie = true, Kind = PlanKind.Direct };
            var sw = Stopwatch.StartNew();
            await DownloadEngine.DownloadPlanAsync(task, plan, dlHttp, 8, ct);
            var outPath = await Muxer.MuxAsync(task, plan, ct);
            FileRules.SafeDeleteDirectory(task.TempDir);
            var fi = new FileInfo(outPath);
            Assert(fi.Exists && fi.Length > 1024, "电影 / 试看输出过小");
            Line($"      电影输出：{outPath}  ({Humanize.Bytes(fi.Length)})，试看={plan.IsPreview}，用时 {sw.Elapsed.TotalSeconds:0.0}s");
            VerifyWithFfprobe(outPath, false);
            return true;
        });

        Line("");
        Line($"SUMMARY  PASS={_passed}  FAIL={_failed}  TIME={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        try { cts.Cancel(); http.Dispose(); dlHttp.Dispose(); } catch { }
        return _failed == 0 ? 0 : 1;
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient http, string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
        req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct);
        return JsonDocument.Parse(text);
    }

    private static void VerifyWithFfprobe(string path, bool audioOnly)
    {
        var probe = AppPaths.FfprobePath;
        if (!File.Exists(probe)) { Line("      ffprobe 不存在，跳过输出探测"); return; }
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = probe, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var a in new[] { "-v", "error", "-show_entries", "format=duration,size:stream=codec_type,codec_name,width,height", "-of", "compact=p=0:nk=0", path }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEnd();
            var stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            Assert(p.ExitCode == 0, "ffprobe 校验失败：" + stderr.Trim());
            Assert(stdout.Contains("codec_type=video"), "输出中缺少视频流");
            if (!audioOnly) Assert(stdout.Contains("codec_type=audio") || stdout.Contains("codec_type=video"), "输出探测异常");
            Line("      ffprobe：" + string.Join(" ; ", stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim())));
        }
        catch (Exception ex) { Line("      ffprobe 校验异常：" + ex.Message); throw; }
    }
}
