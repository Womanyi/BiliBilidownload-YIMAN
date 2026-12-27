using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>登录态诊断：只读检查收藏夹 / 稍后再看 / 番剧档位，并可选择做一次真实番剧下载验收。</summary>
public static class AuthTest
{
    private static string _logPath = "";
    private static readonly List<string> Lines = new();

    private static void Line(string text)
    {
        Lines.Add($"{DateTime.Now:HH:mm:ss} {text}");
        try { File.WriteAllLines(_logPath, Lines, Encoding.UTF8); } catch { }
    }

    public static async Task<int> RunAsync(string outputDir, bool download)
    {
        Directory.CreateDirectory(outputDir);
        _logPath = Path.Combine(outputDir, "authtest-result.txt");
        Lines.Clear();
        Line("涟音 BiliDown 登录态诊断 · " + AppInfo.Version);
        var settings = new AppSettings();
        settings.Normalize();
        var http = HttpClientFactory.Create(settings);
        var dlHttp = HttpClientFactory.Create(settings, forDownload: true);
        var cred = new CredentialStore();
        cred.Load();
        if (!cred.HasCookie)
        {
            Line("FAIL 没有找到已保存的登录 Cookie（%LOCALAPPDATA%\\LianyinBiliDown\\credentials.dat）。");
            return 2;
        }
        Line($"Cookie 已加载，保存时间={cred.SavedAt:yyyy-MM-dd HH:mm:ss}，用户记录={cred.SavedUserName}");
        var api = new BiliApiClient(http, cred);
        try
        {
            var profile = await api.RefreshNavAsync();
            Line($"账号：{profile.Name}  mid={profile.Mid}  isLogin={profile.IsLogin}  vip={profile.IsVip}  level={profile.Level}");
            if (!profile.IsLogin)
            {
                Line("FAIL Cookie 已失效，请重新登录。");
                return 2;
            }

            Line("");
            Line("===== 稍后再看 =====");
            try
            {
                var later = await api.GetWatchLaterAsync();
                Line($"GetWatchLaterAsync OK，共 {later.Count} 条");
            }
            catch (Exception ex) { Line("GetWatchLaterAsync FAIL：" + Describe(ex)); }

            Line("");
            Line("===== 收藏夹接口原始探测 =====");
            var mid = profile.Mid;
            var folderUrls = new[]
            {
                $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}",
                $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}&web_location=333.1387",
                $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}&web_location=333.1387&jsonp=jsonp",
                $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}&web_location=333.1387&jsonp=jsonp&platform=web"
            };
            var folderId = 0L;
            foreach (var u in folderUrls)
            {
                var json = await RawJsonAsync(http, u, cred.CookieHeader);
                if (json is null) { Line("文件夹 URL 请求异常：" + u); continue; }
                using var doc = json;
                var root = doc.RootElement;
                var code = GetInt(root, "code");
                var msg = GetString(root, "message");
                Line($"文件夹接口 code={code} msg={msg} url={ShortUrl(u)}");
                if (code == 0 && TryGetArray(root, "data", "list", out var list) && list.GetArrayLength() > 0)
                {
                    var first = list[0];
                    folderId = GetLong(first, "id", "fid", "media_id");
                    Line($"  文件夹数量={list.GetArrayLength()}，首个文件夹 id={folderId}，名称长度={(GetString(first, "title") ?? "").Length}");
                    break;
                }
            }
            try
            {
                var folders = await api.GetFavoriteFoldersAsync();
                Line($"GetFavoriteFoldersAsync OK，共 {folders.Count} 个文件夹：{string.Join(" / ", folders.Select(f => $"{f.Title}({f.MediaCount})"))}");
                if (folders.Count > 0 && folderId <= 0) folderId = folders[0].Id;
            }
            catch (Exception ex) { Line("GetFavoriteFoldersAsync FAIL：" + Describe(ex)); }

            Line("");
            Line("===== 收藏夹内容接口原始探测 =====");
            if (folderId > 0)
            {
                var itemUrls = new[]
                {
                    $"https://api.bilibili.com/x/v3/fav/resource/list?media_id={folderId}&pn=1&ps=20&platform=web",
                    $"https://api.bilibili.com/x/v3/fav/resource/list?media_id={folderId}&pn=1&ps=20&order=mtime&type=0&tid=0&platform=web&web_location=333.1387",
                    $"https://api.bilibili.com/x/v3/fav/resource/list?media_id={folderId}&pn=1&ps=20&order=mtime&type=0&tid=0&platform=web&web_location=333.1387&jsonp=jsonp"
                };
                foreach (var u in itemUrls)
                {
                    var json = await RawJsonAsync(http, u, cred.CookieHeader);
                    if (json is null) { Line("内容 URL 请求异常：" + u); continue; }
                    using var doc = json;
                    var root = doc.RootElement;
                    var code = GetInt(root, "code");
                    var msg = GetString(root, "message");
                    Line($"内容接口 code={code} msg={msg} url={ShortUrl(u)}");
                    if (code == 0 && TryGetArray(root, "data", "medias", out var medias))
                        Line($"  medias={medias.GetArrayLength()}");
                }
                try
                {
                    var items = await api.GetFavoriteItemsAsync(folderId);
                    Line($"GetFavoriteItemsAsync OK，共 {items.Count} 条");
                    Line($"  可解析={items.Count(x => x.IsPlayable)} 不可解析={items.Count(x => !x.IsPlayable)} 类型分布={string.Join(",", items.GroupBy(x => x.SourceType).Select(g => g.Key + ":" + g.Count()))}");
                    foreach (var item in items.Where(x => !x.IsPlayable).Take(5))
                        Line($"  不可解析样本：bvid长度={item.Bvid.Length} aid={item.Aid} link长度={item.Link.Length} type={item.SourceType}");
                    var probeCount = 0;
                    foreach (var item in items.Where(x => x.IsPlayable).Take(8))
                    {
                        var cleanLink = item.Link.Split('?')[0];
                        cleanLink = System.Text.RegularExpressions.Regex.Replace(cleanLink, @"BV[0-9A-Za-z]+", "BV***");
                        cleanLink = System.Text.RegularExpressions.Regex.Replace(cleanLink, @"av\d+", "av***");
                        Line($"  样本：link=[{cleanLink}] bvid长度={item.Bvid.Length} bvid前缀={(item.Bvid.Length > 2 ? item.Bvid[..2] : "")} aid={item.Aid} type={item.SourceType}");
                        try
                        {
                            var m = await api.ResolveAsync(item.LinkOrVideo);
                            probeCount++;
                            Line($"  收藏条目解析 OK：{m.Kind}，episodes={m.Episodes.Count}，标题长度={m.Title.Length}");
                        }
                        catch (Exception ex)
                        {
                            Line($"  收藏条目解析 FAIL：{Describe(ex)}；link种类={(item.Link.Contains("/video/") ? "video" : item.Link.Contains("/bangumi/play/") ? "pgc" : "other")} type={item.SourceType}");
                        }
                        if (!string.IsNullOrWhiteSpace(item.Bvid))
                        {
                            try { var m2 = await api.ResolveAsync(item.Bvid); Line($"  仅用 BV 解析 OK：{m2.Kind}，episodes={m2.Episodes.Count}"); }
                            catch (Exception ex) { Line("  仅用 BV 解析 FAIL：" + Describe(ex)); }
                        }
                        else if (item.Aid > 0)
                        {
                            try { var m2 = await api.ResolveAsync("av" + item.Aid); Line($"  仅用 av 解析 OK：{m2.Kind}，episodes={m2.Episodes.Count}"); }
                            catch (Exception ex) { Line("  仅用 av 解析 FAIL：" + Describe(ex)); }
                        }
                    }
                    Line($"  抽样解析通过={probeCount}/8");
                }
                catch (Exception ex) { Line("GetFavoriteItemsAsync FAIL：" + Describe(ex)); }
            }
            else Line("没有拿到收藏夹 id，跳过内容探测。");

            Line("");
            Line("===== 番剧档位探测 =====");
            var bangumiLink = "https://www.bilibili.com/bangumi/play/ep733316";
            try
            {
                var media = await api.ResolveAsync(bangumiLink);
                var ep = media.FocusEpisode!;
                var play = await api.GetPlayInfoAsync(media, ep);
                Line($"作品：{media.Title} / {ep.EpisodeTitle} / ep{ep.EpId} cid{ep.Cid}");
                Line($"视频档位：{string.Join(" | ", play.Videos.Select(v => v.Label))}");
                Line($"音频档位：{string.Join(" | ", play.Audios.Select(a => a.Label))}");
                Line($"接口标称：{play.AdvertisedSummary}");
                Line($"4K={play.Has4K} 1080P={play.Has1080P} HiRes={play.HasHiRes} 试看={play.IsPreview}");
                Line($"提示：{play.Notice}");

                if (download)
                {
                    Line("");
                    Line("===== 真实番剧下载测试 =====");
                    var testVideo = play.Videos
                        .Where(v => v.Height == 1080)
                        .OrderBy(v => v.Id == 80 ? 0 : 1)
                        .ThenBy(v => v.CodecFamily == "HEVC" ? 0 : 1)
                        .FirstOrDefault() ?? play.BestVideo("HEVC");
                    var plan = new ResolvedPlan
                    {
                        Media = media, Episode = ep, Play = play,
                        Video = play.HasDash ? testVideo : null,
                        Audio = play.HasDash ? play.BestAudio() : null,
                        DirectParts = play.HasDash ? new() : play.DirectParts,
                        IsPreview = play.IsPreview, Notice = play.Notice,
                        OutputDirectory = Path.Combine(outputDir, "downloads")
                    };
                    if (!play.HasDash || plan.Video is null)
                    {
                        Line("当前没有 DASH 视频流，跳过下载测试。");
                    }
                    else
                    {
                        Line($"本次下载测试选择：{plan.Video.Label}");
                        plan.OutputStem = FileRules.BuildOutputStem("{title} [{quality}]", media, ep, plan);
                        var task = new DownloadTask
                        {
                            Media = media, Episode = ep, DisplayTitle = FileRules.FullDisplayTitle(media, ep),
                            QualityId = plan.Video.Id, CodecPreference = plan.Video.CodecFamily,
                            AudioId = plan.Audio?.Id ?? 0, CoverUrl = media.CoverUrl
                        };
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        await DownloadEngine.DownloadPlanAsync(task, plan, dlHttp, 16, CancellationToken.None);
                        Line($"下载完成：{Humanize.Bytes(task.DownloadedBytes)} / {Humanize.Bytes(task.TotalBytes)}，质量={plan.QualitySummary}，用时 {sw.Elapsed.TotalSeconds:0.0}s");
                        var path = await Muxer.MuxAsync(task, plan, CancellationToken.None);
                        var fi = new FileInfo(path);
                        Line($"输出：{path}（{Humanize.Bytes(fi.Length)}）");
                        FileRules.SafeDeleteDirectory(task.TempDir);
                    }
                }
            }
            catch (Exception ex)
            {
                Line("番剧探测 FAIL：" + Describe(ex));
                if (ex is BiliApiException be) Line($"  Bili code={be.Code}");
            }

            Line("");
            Line("SUMMARY 请查看以上接口返回；这只是一次只读探测。");
            return 0;
        }
        catch (Exception ex)
        {
            Line("诊断异常：" + Describe(ex));
            return 1;
        }
        finally
        {
            http.Dispose(); dlHttp.Dispose();
        }
    }

    private static string Describe(Exception ex)
    {
        var msg = ex.GetBaseException().Message;
        if (ex is BiliApiException be) return $"{ex.GetType().Name} code={be.Code}：{msg}";
        return ex.GetType().Name + "：" + msg;
    }

    private static async Task<JsonDocument?> RawJsonAsync(HttpClient http, string url, string cookie)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.bilibili.com");
            req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            req.Headers.TryAddWithoutValidation("Cookie", cookie);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                Line($"  HTTP {(int)resp.StatusCode}: {text[..Math.Min(200, text.Length)]}");
                return null;
            }
            return JsonDocument.Parse(text);
        }
        catch (Exception ex)
        {
            Line("  raw 请求异常：" + ex.Message);
            return null;
        }
    }

    private static string ShortUrl(string u)
    {
        var i = u.IndexOf('?');
        return i < 0 ? u : u[..i];
    }

    private static int GetInt(JsonElement e, string name)
    {
        if (e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
        return 0;
    }

    private static string GetString(JsonElement e, string name)
    {
        if (e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString() ?? "";
        return "";
    }

    private static long GetLong(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l;
        return 0;
    }

    private static bool TryGetArray(JsonElement e, string obj, string arr, out JsonElement result)
    {
        result = default;
        if (!e.TryGetProperty(obj, out var o) || o.ValueKind != JsonValueKind.Object) return false;
        if (!o.TryGetProperty(arr, out result) || result.ValueKind != JsonValueKind.Array) return false;
        return true;
    }
}
