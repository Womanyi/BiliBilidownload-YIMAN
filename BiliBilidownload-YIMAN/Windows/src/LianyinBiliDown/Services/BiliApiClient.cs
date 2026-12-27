using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>B 站 Web API：稿件、PGC 番剧/电影、播放流、WBI 签名与账号信息。</summary>
public sealed class BiliApiClient
{
    private readonly CredentialStore _credentials;
    private HttpClient _http;
    private string _mixinKey = "";
    private DateTimeOffset _mixinAt = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _wbiGate = new(1, 1);

    public UserProfile CurrentUser { get; private set; } = new();

    public BiliApiClient(HttpClient http, CredentialStore credentials)
    {
        _http = http;
        _credentials = credentials;
    }

    public void UpdateHttpClient(HttpClient http) => _http = http;

    public async Task<UserProfile> RefreshNavAsync(CancellationToken ct = default)
    {
        try
        {
            using var doc = await GetJsonAsync("https://api.bilibili.com/x/web-interface/nav", ct);
            CaptureWbi(doc.RootElement);
            var data = GetObj(doc.RootElement, "data");
            var p = new UserProfile();
            if (data.HasValue)
            {
                p.IsLogin = Bool(data.Value, "isLogin");
                p.Mid = Long(data.Value, "mid");
                p.Name = Str(data.Value, "uname");
                p.Face = NormalizeUrl(Str(data.Value, "face"));
                var level = GetObj(data.Value, "level_info");
                if (level.HasValue) p.Level = (int)Long(level.Value, "current_level");
                p.IsVip = Long(data.Value, "vipStatus") == 1 || Long(data.Value, "vipType") > 0;
            }
            CurrentUser = p;
            return p;
        }
        catch (BiliApiException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLog.Warn("nav failed: " + ex.Message);
            throw new BiliApiException("无法连接 B 站账号接口，请检查网络或代理设置。");
        }
    }

    public async Task<UserProfile> ValidateCookieAsync(string cookie, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("https://api.bilibili.com/x/web-interface/nav", ct, cookieOverride: cookie);
        var data = GetObj(doc.RootElement, "data");
        if (!data.HasValue) return new UserProfile();
        return new UserProfile
        {
            IsLogin = Bool(data.Value, "isLogin"),
            Mid = Long(data.Value, "mid"),
            Name = Str(data.Value, "uname"),
            Face = NormalizeUrl(Str(data.Value, "face")),
            Level = (int)(GetObj(data.Value, "level_info") is { } lv ? Long(lv, "current_level") : 0),
            IsVip = Long(data.Value, "vipStatus") == 1 || Long(data.Value, "vipType") > 0
        };
    }

    private void CaptureWbi(JsonElement root)
    {
        var data = GetObj(root, "data");
        if (!data.HasValue) return;
        var wbi = GetObj(data.Value, "wbi_img");
        if (!wbi.HasValue) return;
        var img = FileStem(Str(wbi.Value, "img_url"));
        var sub = FileStem(Str(wbi.Value, "sub_url"));
        if (img.Length == 0 || sub.Length == 0) return;
        _mixinKey = WbiSigner.GetMixinKey(img, sub);
        _mixinAt = DateTimeOffset.UtcNow;
    }

    private async Task<string> EnsureWbiAsync(CancellationToken ct)
    {
        if (_mixinKey.Length == 32 && DateTimeOffset.UtcNow - _mixinAt < TimeSpan.FromHours(3)) return _mixinKey;
        await _wbiGate.WaitAsync(ct);
        try
        {
            if (_mixinKey.Length != 32 || DateTimeOffset.UtcNow - _mixinAt >= TimeSpan.FromHours(3))
            {
                using var doc = await GetJsonAsync("https://api.bilibili.com/x/web-interface/nav", ct);
                CaptureWbi(doc.RootElement);
            }
            return _mixinKey;
        }
        finally { _wbiGate.Release(); }
    }

    private static string FileStem(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        var name = url.Split('/').Last();
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    // ------------------------------------------------------------------ 解析作品信息

    public async Task<MediaInfo> ResolveAsync(string rawInput, CancellationToken ct = default)
    {
        var input = (rawInput ?? "").Trim();
        if (input.Length == 0) throw new BiliApiException("请先粘贴视频、番剧或电影的链接。");
        string url = input;
        var urlMatch = Regex.Match(input, @"https?://[^\s<>""']+", RegexOptions.IgnoreCase);
        if (urlMatch.Success) url = urlMatch.Value.TrimEnd('，', '。', '】', '）', ')', ']', '>');
        url = url.Replace("&amp;", "&");

        var appVideo = Regex.Match(input, @"bilibili://video/(\d+)", RegexOptions.IgnoreCase);
        if (appVideo.Success)
            return await ResolveVideoAsync(url, "av" + appVideo.Groups[1].Value, ct);
        var appPgc = Regex.Match(input, @"bilibili://(?:bangumi|pgc)/play/(ep|ss)(\d+)", RegexOptions.IgnoreCase);
        if (appPgc.Success)
            return await ResolvePgcAsync(url, appPgc.Groups[1].Value.Equals("ep", StringComparison.OrdinalIgnoreCase),
                int.Parse(appPgc.Groups[2].Value, CultureInfo.InvariantCulture), ct);

        // b23.tv / bili2233 短链：跟随跳转拿最终地址
        try
        {
            var host = new Uri(url, UriKind.Absolute).Host.ToLowerInvariant();
            if (host.EndsWith("b23.tv") || host.EndsWith("bili2233.cn") || host.EndsWith("bili2233.com"))
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!resp.IsSuccessStatusCode && (int)resp.StatusCode >= 400)
                    throw new BiliApiException("短链接已失效或无法访问。", (int)resp.StatusCode);
                url = resp.RequestMessage?.RequestUri?.ToString() ?? url;
                input = url;
            }
        }
        catch (UriFormatException) { }
        catch (BiliApiException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new BiliApiException("短链接解析失败，请展开为完整链接后再试。");
        }

        // 先看路径特征，再看纯文本编号
        var videoPath = Regex.Match(url, @"/video/(BV[0-9A-Za-z]{10}|av\d+)", RegexOptions.IgnoreCase);
        var pgcPath = Regex.Match(url, @"/(?:bangumi|cinema)/play/(ep|ss)(\d+)", RegexOptions.IgnoreCase);
        if (videoPath.Success)
        {
            var seg = videoPath.Groups[1].Value;
            return await ResolveVideoAsync(url, seg, ct);
        }
        if (pgcPath.Success)
        {
            var num = int.Parse(pgcPath.Groups[2].Value, CultureInfo.InvariantCulture);
            return await ResolvePgcAsync(url, pgcPath.Groups[1].Value.Equals("ep", StringComparison.OrdinalIgnoreCase), num, ct);
        }

        var bv = Regex.Match(input, @"(?<![0-9A-Za-z])[Bb][Vv]([0-9A-Za-z]{10})(?![0-9A-Za-z])");
        if (bv.Success) return await ResolveVideoAsync(url, "BV" + bv.Groups[1].Value, ct);

        var av = Regex.Match(input, @"(?<![0-9A-Za-z])av(\d{1,18})(?![0-9A-Za-z])", RegexOptions.IgnoreCase);
        if (av.Success) return await ResolveVideoAsync(url, "av" + av.Groups[1].Value, ct);

        var ep = Regex.Match(input, @"(?<![0-9A-Za-z])ep(\d{1,12})(?![0-9A-Za-z])", RegexOptions.IgnoreCase);
        if (ep.Success) return await ResolvePgcAsync(url, true, int.Parse(ep.Groups[1].Value, CultureInfo.InvariantCulture), ct);

        var ss = Regex.Match(input, @"(?<![0-9A-Za-z])ss(\d{1,12})(?![0-9A-Za-z])", RegexOptions.IgnoreCase);
        if (ss.Success) return await ResolvePgcAsync(url, false, int.Parse(ss.Groups[1].Value, CultureInfo.InvariantCulture), ct);

        throw new BiliApiException("没有识别到视频 / 番剧 / 电影编号。支持 BV、av、ep、ss 号及 b23.tv 短链。");
    }

    private async Task<MediaInfo> ResolveVideoAsync(string url, string id, CancellationToken ct)
    {
        var query = id.StartsWith("BV", StringComparison.OrdinalIgnoreCase)
            ? "bvid=" + Uri.EscapeDataString("BV" + id[2..])
            : "aid=" + Uri.EscapeDataString(id[2..]);
        var viewUrl = "https://api.bilibili.com/x/web-interface/view?" + query;
        using var doc = await GetViewWithRetryAsync(viewUrl, ct);
        EnsureOk(doc.RootElement);
        if (!TryGetObj(doc.RootElement, "data", out var d)) throw new BiliApiException("作品信息为空，可能已被删除。");
        var info = new MediaInfo
        {
            Kind = MediaKind.Video,
            InputUrl = url,
            RawInput = id,
            Aid = Long(d, "aid"),
            Bvid = Str(d, "bvid"),
            Title = Str(d, "title"),
            CoverUrl = NormalizeUrl(Str(d, "pic")),
            OwnerName = GetObj(d, "owner") is { } o ? Str(o, "name") : "",
            Category = Str(d, "tname"),
            Description = Str(d, "desc").Replace("\r", "").Replace("\n", " ").Trim(),
            DurationMs = (int)(Long(d, "duration") * 1000),
            Cid = Long(d, "cid")
        };
        if (string.IsNullOrWhiteSpace(info.Title)) info.Title = "未命名视频";
        if (!string.IsNullOrWhiteSpace(info.Category) && info.Category.Contains("番剧")) { /* 分类名保持原样 */ }
        if (TryGetObj(d, "pages", out var pages) && pages.ValueKind == JsonValueKind.Array && pages.GetArrayLength() > 0)
        {
            var idx = 0;
            var list = pages.EnumerateArray().ToList();
            for (var i = 0; i < list.Count; i++)
            {
                var p = list[i];
                var pageNo = (int)Long(p, "page");
                if (pageNo <= 0) pageNo = i + 1;
                info.Episodes.Add(new EpisodeItem
                {
                    Page = pageNo,
                    Aid = info.Aid,
                    Bvid = info.Bvid,
                    Cid = Long(p, "cid"),
                    EpId = 0,
                    IsMain = true,
                    Title = list.Count == 1 ? info.Title : (Str(p, "part").Length > 0 ? Str(p, "part") : $"P{pageNo}"),
                    DurationMs = (int)(Long(p, "duration") * 1000)
                });
            }
            var pm = Regex.Match(url, @"[?&]p=(\d+)");
            if (pm.Success && int.TryParse(pm.Groups[1].Value, out var wanted))
            {
                var found = info.Episodes.FindIndex(e => e.Page == wanted);
                if (found >= 0) idx = found;
            }
            info.FocusIndex = idx;
            info.Cid = info.Episodes[idx].Cid;
        }
        if (info.Episodes.Count == 0)
        {
            info.Episodes.Add(new EpisodeItem
            {
                Page = 1, Aid = info.Aid, Bvid = info.Bvid, Cid = info.Cid, IsMain = true,
                Title = info.Title, DurationMs = info.DurationMs
            });
            info.FocusIndex = 0;
        }
        return info;
    }

    private async Task<JsonDocument> GetViewWithRetryAsync(string url, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var doc = await GetJsonAsync(url, ct, referer: "https://www.bilibili.com/");
            if (RootCode(doc.RootElement) != 0)
                AppLog.Warn($"view attempt {attempt + 1} failed: {url} -> code={RootCode(doc.RootElement)} msg={RootMessage(doc.RootElement)}");
            if (RootCode(doc.RootElement) == 0 || attempt >= 1) return doc;
            doc.Dispose();
            await Task.Delay(350, ct);
        }
    }

    private async Task<MediaInfo> ResolvePgcAsync(string url, bool byEp, int number, CancellationToken ct)
    {
        var endpoint = "https://api.bilibili.com/pgc/view/web/season?" + (byEp ? "ep_id=" : "season_id=") + number;
        using var doc = await GetJsonAsync(endpoint, ct, referer: "https://www.bilibili.com/");
        if (RootCode(doc.RootElement) != 0)
        {
            throw new BiliApiException(FriendlyCode(RootCode(doc.RootElement), RootMessage(doc.RootElement)), RootCode(doc.RootElement));
        }
        if (!TryGetObj(doc.RootElement, "result", out var r)) throw new BiliApiException("番剧 / 电影信息为空，可能已下架或受地区限制。");
        var type = (int)Long(r, "type", "season_type");
        var info = new MediaInfo
        {
            Kind = MediaKind.Pgc,
            InputUrl = url,
            RawInput = byEp ? "ep" + number : "ss" + number,
            PgcType = type,
            SeasonId = (int)Long(r, "season_id"),
            Aid = Long(r, "aid"),
            Title = Str(r, "title"),
            CoverUrl = NormalizeUrl(Str(r, "cover")),
            OwnerName = "哔哩哔哩",
            Category = type switch { 1 => "番剧", 2 => "电影", 3 => "纪录片", 4 => "国创", 5 => "电视剧", 6 => "综艺", 7 => "纪录片", _ => "番剧" },
            Description = Str(r, "evaluate").Replace("\r", "").Replace("\n", " ").Trim(),
            DurationMs = (int)Long(r, "duration")
        };
        if (string.IsNullOrWhiteSpace(info.Title)) info.Title = Str(r, "title");
        if (TryGetObj(r, "payment", out var pay))
        {
            var tip = Str(pay, "tip");
            var promotion = Str(pay, "promotion");
            var price = Str(pay, "price");
            var note = !string.IsNullOrWhiteSpace(tip) ? tip : promotion;
            if (!string.IsNullOrWhiteSpace(note))
            {
                if (promotion.Length > 0 && tip.Length > 0 && !tip.Contains(promotion)) note += " · " + promotion;
                info.AccessNote = note.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(price) && price != "0.0" && price != "0") info.AccessNote = "付费内容，以账号权益为准";
        }
        if (info.AccessNote.Length > 0 && !info.AccessNote.EndsWith('。') && !info.AccessNote.EndsWith('~') && !info.AccessNote.EndsWith('！')) info.AccessNote += "";

        var seen = new HashSet<int>();
        if (TryGetObj(r, "episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in eps.EnumerateArray())
            {
                var item = ParsePgcEpisode(e, "正片", true);
                if (item is null || !seen.Add(item.EpId)) continue;
                info.Episodes.Add(item);
            }
        }
        if (TryGetObj(r, "section", out var sections) && sections.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in sections.EnumerateArray())
            {
                var group = Str(sec, "title");
                if (string.IsNullOrWhiteSpace(group)) group = "预告花絮";
                if (!TryGetObj(sec, "episodes", out var seps) || seps.ValueKind != JsonValueKind.Array) continue;
                foreach (var e in seps.EnumerateArray())
                {
                    var item = ParsePgcEpisode(e, group, false);
                    if (item is null || !seen.Add(item.EpId)) continue;
                    info.Episodes.Add(item);
                }
            }
        }
        if (info.Episodes.Count == 0) throw new BiliApiException("这部作品暂时没有可下载的剧集。");
        // 编号
        for (var i = 0; i < info.Episodes.Count; i++)
        {
            info.Episodes[i].Page = i + 1;
            if (info.Episodes[i].Aid == 0) info.Episodes[i].Aid = info.Aid;
            if (string.IsNullOrEmpty(info.Episodes[i].Bvid)) info.Episodes[i].Bvid = "";
        }
        var focus = 0;
        if (byEp)
        {
            var f = info.Episodes.FindIndex(e => e.EpId == number);
            if (f < 0) throw new BiliApiException("没有找到指定的剧集，可能已下架。");
            focus = f;
        }
        else
        {
            focus = info.Episodes.FindIndex(e => e.IsMain && !e.Badge.Contains("预告") && e.DurationMs > 60000);
            if (focus < 0) focus = info.Episodes.FindIndex(e => e.IsMain);
            if (focus < 0) focus = 0;
        }
        info.FocusIndex = focus;
        info.Cid = info.Episodes[focus].Cid;
        info.EpId = info.Episodes[focus].EpId;
        return info;
    }

    private static EpisodeItem? ParsePgcEpisode(JsonElement e, string group, bool isMain)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var epId = (int)Long(e, "ep_id", "id");
        var cid = Long(e, "cid");
        if (epId <= 0 || cid <= 0) return null;
        var title = Str(e, "title");
        var longTitle = Str(e, "long_title");
        if (string.IsNullOrWhiteSpace(title)) title = Str(e, "show_title");
        if (string.IsNullOrWhiteSpace(longTitle)) longTitle = Str(e, "show_title");
        return new EpisodeItem
        {
            EpId = epId,
            Aid = Long(e, "aid"),
            Bvid = Str(e, "bvid"),
            Cid = cid,
            IsMain = isMain,
            Group = group,
            Title = title,
            LongTitle = longTitle,
            Badge = Str(e, "badge"),
            DurationMs = (int)Long(e, "duration")
        };
    }

    // ------------------------------------------------------------------ 播放流

    public async Task<PlayInfo> GetPlayInfoAsync(MediaInfo media, EpisodeItem ep, CancellationToken ct = default)
    {
        var mixin = await EnsureWbiAsync(ct);
        string endpoint;
        string referer;
        if (media.Kind == MediaKind.Pgc)
        {
            endpoint = "https://api.bilibili.com/pgc/player/web/playurl";
            referer = ep.EpId > 0 ? $"https://www.bilibili.com/bangumi/play/ep{ep.EpId}" : "https://www.bilibili.com/";
        }
        else
        {
            endpoint = "https://api.bilibili.com/x/player/playurl";
            referer = !string.IsNullOrWhiteSpace(ep.Bvid)
                ? $"https://www.bilibili.com/video/{ep.Bvid}"
                : "https://www.bilibili.com/";
        }

        // PGC 的清晰度与账号权益、接口参数强相关：如果接口标称支持 1080P 但首轮只返回低清，
        // 再尝试 qn=80 / qn=112 与 v2 播放接口，合并所有可用媒体流。
        var variants = new List<(string Qn, string Fnval, string Endpoint)>
        {
            ("127", "4048", endpoint)
        };
        if (media.Kind == MediaKind.Pgc)
        {
            variants.Add(("80", "4048", endpoint));
            variants.Add(("80", "16", endpoint));
            variants.Add(("112", "4048", endpoint));
            variants.Add(("127", "4048", "https://api.bilibili.com/pgc/player/web/v2/playurl"));
        }

        PlayInfo? result = null;
        string primaryError = "";
        for (var i = 0; i < variants.Count; i++)
        {
            try
            {
                var play = await RequestPlayInfoOnceAsync(media, ep, variants[i].Endpoint, referer, mixin, variants[i].Qn, variants[i].Fnval, ct);
                if (play is null) continue;
                if (result is null) result = play;
                else MergePlayInfo(result, play);
                if (media.Kind != MediaKind.Pgc) break;
                // 已经拿到 1080P（或本身是试看/直链）就不再继续请求
                if (result.Has1080P || result.IsPreview || (result.HasDirect && !result.HasDash)) break;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (BiliApiException ex)
            {
                if (i == 0) primaryError = ex.Message;
                AppLog.Warn($"playurl variant {i + 1}/{variants.Count} failed: qn={variants[i].Qn} fnval={variants[i].Fnval} endpoint={variants[i].Endpoint}: {ex.Message}");
            }
        }
        if (result is null)
            throw new BiliApiException(primaryError.Length > 0 ? primaryError : "没有获取到播放信息，可能需要登录或开通会员。");
        SetPlayNotice(result);
        return result;
    }

    private async Task<PlayInfo?> RequestPlayInfoOnceAsync(MediaInfo media, EpisodeItem ep, string endpoint, string referer,
        string mixin, string qn, string fnval, CancellationToken ct)
    {
        var args = new Dictionary<string, string>
        {
            ["qn"] = qn,
            ["fnval"] = fnval,
            ["fnver"] = "0",
            ["fourk"] = "1"
        };
        if (media.Kind == MediaKind.Pgc)
        {
            args["ep_id"] = ep.EpId.ToString(CultureInfo.InvariantCulture);
            args["cid"] = ep.Cid.ToString(CultureInfo.InvariantCulture);
            if (ep.EpId <= 0 && ep.Aid > 0) args["avid"] = ep.Aid.ToString(CultureInfo.InvariantCulture);
            if (ep.EpId <= 0 && ep.Aid <= 0 && !string.IsNullOrWhiteSpace(ep.Bvid)) args["bvid"] = ep.Bvid;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(ep.Bvid)) args["bvid"] = ep.Bvid;
            else if (ep.Aid > 0) args["avid"] = ep.Aid.ToString(CultureInfo.InvariantCulture);
            else if (!string.IsNullOrWhiteSpace(media.Bvid)) args["bvid"] = media.Bvid;
            else args["avid"] = media.Aid.ToString(CultureInfo.InvariantCulture);
            args["cid"] = ep.Cid.ToString(CultureInfo.InvariantCulture);
        }
        var signed = WbiSigner.Sign(endpoint, args, mixin);
        using var doc = await GetJsonAsync(signed, ct, referer: referer);
        var root = doc.RootElement;
        var code = RootCode(root);
        if (code != 0)
            throw new BiliApiException(FriendlyCode(code, RootMessage(root)), code);
        JsonElement payload;
        if (media.Kind == MediaKind.Pgc)
        {
            if (!TryGetObj(root, "result", out payload)) throw new BiliApiException("没有获取到播放信息，可能需要登录或开通会员。");
            if (TryGetObj(payload, "result", out var inner) && !payload.TryGetProperty("dash", out _) && !payload.TryGetProperty("durl", out _)) payload = inner;
        }
        else
        {
            if (!TryGetObj(root, "data", out payload)) throw new BiliApiException("没有获取到播放信息，请稍后重试。");
        }
        var info = ParsePlayInfo(payload, media.Kind == MediaKind.Pgc);
        return info;
    }

    private static void MergePlayInfo(PlayInfo target, PlayInfo extra)
    {
        var videos = target.Videos.ToDictionary(VideoKey, StringComparer.Ordinal);
        foreach (var v in extra.Videos)
        {
            var key = VideoKey(v);
            if (!videos.TryGetValue(key, out var old) || v.Bandwidth > old.Bandwidth) videos[key] = v;
        }
        target.Videos = PlayInfo.OrderVideos(videos.Values);
        var audios = target.Audios.ToDictionary(a => a.Id);
        foreach (var a in extra.Audios)
            if (!audios.TryGetValue(a.Id, out var old) || a.Bandwidth > old.Bandwidth) audios[a.Id] = a;
        target.Audios = PlayInfo.OrderAudios(audios.Values);
        if (target.DirectParts.Count == 0 && extra.DirectParts.Count > 0) target.DirectParts = extra.DirectParts;
        foreach (var q in extra.AdvertisedQualities)
            if (!target.AdvertisedQualities.Any(x => x.Id == q.Id)) target.AdvertisedQualities.Add(q);
        target.AdvertisedQualities = target.AdvertisedQualities.OrderByDescending(q => q.Id).ToList();
        if (extra.IsPreview) target.IsPreview = true;
    }

    private static string VideoKey(VideoFormat v) => $"{v.Id}|{v.CodecFamily}|{v.Width}|{v.Height}";

    private static void SetPlayNotice(PlayInfo info)
    {
        if (info.IsPreview)
        {
            info.Notice = "当前仅能获取试看片段，完整正片需登录或开通大会员（以账号权益为准）。";
            return;
        }
        if (!info.HasDash && info.HasDirect)
        {
            info.Notice = "该内容以 MP4 单文件提供，画质以接口实际返回为准。";
            return;
        }
        if (info.Videos.Count == 0 && info.Audios.Count == 0)
        {
            info.Notice = "没有解析到可用的视频流，请稍后重试。";
            return;
        }
        if (!info.Has1080P && info.HighestAdvertisedId >= 80)
        {
            info.Notice = $"接口标称支持最高 {info.AdvertisedSummary}，但当前账号未返回 1080P 及以上媒体流。请登录有对应权益的账号后重新解析；会员 / 免费集权限会影响实际档位。";
            return;
        }
        if (info.Has4K && info.HasHiRes) { info.Notice = ""; return; }
        if (info.Has4K && !info.HasHiRes)
            info.Notice = "已发现 4K 视频轨；当前未返回 Hi-Res 音轨（该音轨仅部分片源提供，需大会员权益）。";
        else if (!info.Has4K && info.HasHiRes)
            info.Notice = "已发现 Hi-Res 音轨；当前未返回 4K 视频轨（可能受片源或账号权益限制）。";
        else if (info.Videos.All(v => v.Id <= 32) && info.Audios.All(a => a.Id < 30251))
            info.Notice = "当前仅返回基础画质。登录后可选更高档位；4K / Hi-Res 实际可用性取决于账号会员权益与片源。";
        else
            info.Notice = "当前账号未返回 4K / Hi-Res 档位；实际清晰度以账号权益与片源为准。";
    }

    internal static PlayInfo ParsePlayInfo(JsonElement payload, bool isPgc)
    {
        var info = new PlayInfo
        {
            IsPreview = Bool(payload, "is_preview"),
            Quality = (int)Long(payload, "quality"),
            FormatKind = Str(payload, "format")
        };
        // 支持的清晰度描述（供 HDR / 杜比视界标记使用）
        var hdrQualities = new HashSet<int>();
        var dvQualities = new HashSet<int>();
        var advertised = new SortedDictionary<int, string>();
        if (TryGetObj(payload, "support_formats", out var sf) && sf.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in sf.EnumerateArray())
            {
                var q = (int)Long(f, "quality");
                if (Bool(f, "hdr") || Bool(f, "hdr10plus")) hdrQualities.Add(q);
                if (Bool(f, "dolbyVision") || Bool(f, "dolby_vision")) dvQualities.Add(q);
                if (q > 0)
                {
                    var label = Str(f, "new_description", "display_desc", "format");
                    advertised[q] = string.IsNullOrWhiteSpace(label) ? ShortQualityName(q) : label;
                }
            }
        }
        if (advertised.Count == 0 && TryGetObj(payload, "accept_quality", out var aq) && aq.ValueKind == JsonValueKind.Array)
        {
            var desc = new List<string>();
            if (TryGetObj(payload, "accept_description", out var ad) && ad.ValueKind == JsonValueKind.Array)
                desc.AddRange(ad.EnumerateArray().Select(x => x.GetString() ?? ""));
            var ids = aq.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var n)
                ? n
                : int.TryParse(x.ValueKind == JsonValueKind.String ? x.GetString() : "", out var p) ? p : 0).ToList();
            for (var i = 0; i < ids.Count; i++)
            {
                var q = ids[i];
                if (q <= 0) continue;
                advertised[q] = i < desc.Count && !string.IsNullOrWhiteSpace(desc[i]) ? desc[i] : ShortQualityName(q);
            }
        }
        info.AdvertisedQualities = advertised.OrderByDescending(kv => kv.Key).Select(kv => new QualityOption { Id = kv.Key, Label = kv.Value }).ToList();

        // DASH
        if (TryGetObj(payload, "dash", out var dash) && dash.ValueKind == JsonValueKind.Object)
        {
            var videos = new Dictionary<string, VideoFormat>(StringComparer.Ordinal);
            if (TryGetObj(dash, "video", out var vids) && vids.ValueKind == JsonValueKind.Array)
            {
                foreach (var v in vids.EnumerateArray())
                {
                    var id = (int)Long(v, "id");
                    var codecId = (int)Long(v, "codecid");
                    var width = (int)Long(v, "width");
                    var height = (int)Long(v, "height");
                    var urlList = ReadUrls(v);
                    if (id <= 0 || urlList.Count == 0) continue;
                    var codecs = Str(v, "codecs");
                    var family = codecId switch { 7 => "AVC", 12 => "HEVC", 13 => "AV1", _ => codecs.StartsWith("avc", StringComparison.OrdinalIgnoreCase) ? "AVC" : codecs.StartsWith("hev", StringComparison.OrdinalIgnoreCase) || codecs.StartsWith("hvc", StringComparison.OrdinalIgnoreCase) ? "HEVC" : codecs.StartsWith("av01", StringComparison.OrdinalIgnoreCase) ? "AV1" : codecs };
                    var vf = new VideoFormat
                    {
                        Id = id, CodecId = codecId, CodecFamily = family, Codecs = codecs, Width = width, Height = height,
                        Fps = ParseDouble(Str(v, "frameRate", "frame_rate")), Bandwidth = Long(v, "bandwidth"),
                        MimeType = Str(v, "mimeType", "mime_type").Default("video/mp4"),
                        Url = urlList[0], Backups = urlList.Skip(1).ToList(),
                        ShortName = ShortQualityName(id),
                        IsHdr = hdrQualities.Contains(id) || id == 125,
                        IsDolbyVision = dvQualities.Contains(id) || id == 126
                    };
                    var key = $"{id}|{codecId}|{width}|{height}";
                    if (!videos.TryGetValue(key, out var old) || vf.Bandwidth > old.Bandwidth) videos[key] = vf;
                }
            }
            var audios = new Dictionary<int, AudioFormat>();
            void AddAudio(JsonElement a, bool forceFlac, bool forceDolby)
            {
                var id = (int)Long(a, "id");
                var urlList = ReadUrls(a);
                if (id <= 0 || urlList.Count == 0) return;
                var codecs = Str(a, "codecs");
                var mime = Str(a, "mimeType", "mime_type").Default("audio/mp4");
                var af = new AudioFormat
                {
                    Id = id, Codecs = codecs, MimeType = mime, Bandwidth = Long(a, "bandwidth"),
                    SamplingRate = (int)Long(a, "audioSamplingRate", "audio_sampling_rate", "samplingRate"),
                    Url = urlList[0], Backups = urlList.Skip(1).ToList(),
                    IsHiRes = forceFlac || id == 30251 || mime.Contains("flac", StringComparison.OrdinalIgnoreCase) || codecs.Contains("flac", StringComparison.OrdinalIgnoreCase),
                    IsDolby = forceDolby || id == 30250 || codecs.StartsWith("ec-3", StringComparison.OrdinalIgnoreCase) || codecs.StartsWith("ac-3", StringComparison.OrdinalIgnoreCase),
                    ShortName = ShortAudioName(id, mime, codecs)
                };
                if (!audios.TryGetValue(id, out var old) || af.Bandwidth > old.Bandwidth) audios[id] = af;
            }
            if (TryGetObj(dash, "audio", out var auds) && auds.ValueKind == JsonValueKind.Array)
                foreach (var a in auds.EnumerateArray()) AddAudio(a, false, false);
            if (TryGetObj(dash, "dolby", out var dolby))
            {
                if (TryGetObj(dolby, "audio", out var da) && da.ValueKind == JsonValueKind.Array)
                    foreach (var a in da.EnumerateArray()) AddAudio(a, false, true);
                else if (dolby.ValueKind == JsonValueKind.Array)
                    foreach (var a in dolby.EnumerateArray()) AddAudio(a, false, true);
            }
            if (TryGetObj(dash, "flac", out var flac) && TryGetObj(flac, "audio", out var fa) && fa.ValueKind == JsonValueKind.Object)
                AddAudio(fa, true, false);
            info.Videos = PlayInfo.OrderVideos(videos.Values);
            info.Audios = PlayInfo.OrderAudios(audios.Values);
        }

        // durl（试看片段 / 单文件 MP4）
        if (TryGetObj(payload, "durl", out var durl) && durl.ValueKind == JsonValueKind.Array)
        {
            var order = 0;
            foreach (var d in durl.EnumerateArray())
            {
                var urlList = ReadUrls(d, "url", "backup_url", "backupUrl");
                if (urlList.Count == 0) continue;
                info.DirectParts.Add(new DurlPart
                {
                    Url = urlList[0], Backups = urlList.Skip(1).ToList(),
                    Size = Long(d, "size"), LengthMs = Long(d, "length"), Order = order++
                });
            }
            info.DirectParts = info.DirectParts.OrderBy(x => x.Order).ToList();
        }

        SetPlayNotice(info);
        return info;
    }

    // ------------------------------------------------------------------ 直链 / 封面 / 弹幕

    public string GetDanmakuUrl(long cid) => "https://api.bilibili.com/x/v1/dm/list.so?oid=" + cid.ToString(CultureInfo.InvariantCulture);

    public async Task<byte[]> GetDanmakuXmlAsync(long cid, CancellationToken ct = default)
    {
        if (cid <= 0) throw new BiliApiException("当前剧集没有可下载的弹幕 CID。", -404);
        try
        {
            var bytes = await GetBytesAsync(GetDanmakuUrl(cid), "https://www.bilibili.com/", ct);
            if (bytes.Length == 0) throw new IOException("弹幕接口返回空内容");
            return bytes;
        }
        catch (BiliApiException)
        {
            // 兼容旧版 comment.bilibili.com 接口
            var fallback = $"https://comment.bilibili.com/{cid}.xml";
            var bytes = await GetBytesAsync(fallback, "https://www.bilibili.com/", ct);
            if (bytes.Length == 0) throw new BiliApiException("没有获取到弹幕内容，可能未登录或该内容没有弹幕。", -404);
            return bytes;
        }
    }

    public async Task<byte[]> GetBytesAsync(string url, string? referer = null, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Referer", referer ?? "https://www.bilibili.com/");
        req.Headers.TryAddWithoutValidation("Accept", "*/*");
        if (!string.IsNullOrWhiteSpace(_credentials.CookieHeader))
            req.Headers.TryAddWithoutValidation("Cookie", _credentials.CookieHeader);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            throw new BiliApiException($"下载文件失败（HTTP {(int)resp.StatusCode}）。", (int)resp.StatusCode);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    // ------------------------------------------------------------------ 稍后再看 / 收藏夹

    public async Task<List<LibraryItem>> GetWatchLaterAsync(CancellationToken ct = default)
    {
        EnsureLoggedIn();
        using var doc = await GetJsonAsync("https://api.bilibili.com/x/v2/history/toview?jsonp=jsonp", ct,
            referer: "https://www.bilibili.com/");
        EnsureOk(doc.RootElement);
        if (!TryGetObj(doc.RootElement, "data", out var data)) return new List<LibraryItem>();
        var list = new List<LibraryItem>();
        if (TryGetObj(data, "list", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray()) list.Add(ParseLibraryItem(e, LibraryKind.WatchLater));
        return list.Where(x => !string.IsNullOrWhiteSpace(x.Title)).ToList();
    }

    public async Task<List<FavoriteFolder>> GetFavoriteFoldersAsync(CancellationToken ct = default)
    {
        EnsureLoggedIn();
        if (CurrentUser.Mid <= 0) { try { await RefreshNavAsync(ct); } catch { } }
        if (CurrentUser.Mid <= 0) throw new BiliApiException("还没有获取到账号信息，请重新登录后再试。", -101);
        using var doc = await GetJsonAsync("https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid=" + CurrentUser.Mid, ct,
            referer: "https://www.bilibili.com/");
        EnsureOk(doc.RootElement);
        if (!TryGetObj(doc.RootElement, "data", out var data)) return new List<FavoriteFolder>();
        var result = new List<FavoriteFolder>();
        if (TryGetObj(data, "list", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in arr.EnumerateArray())
            {
                var id = Long(e, "id", "fid", "media_id");
                if (id <= 0) continue;
                result.Add(new FavoriteFolder { Id = id, Title = Str(e, "title", "name"), MediaCount = (int)Long(e, "media_count", "count") });
            }
        }
        return result;
    }

    public async Task<List<LibraryItem>> GetFavoriteItemsAsync(long mediaId, int page = 1, int pageSize = 40, CancellationToken ct = default)
    {
        var result = await GetFavoritePageAsync(mediaId, page, pageSize, ct);
        return result.Items;
    }

    /// <summary>读取收藏夹的一页内容，并解析总数与是否还有下一页（每页最多 40 条）。</summary>
    public async Task<FavoritePage> GetFavoritePageAsync(long mediaId, int page = 1, int pageSize = 40, CancellationToken ct = default)
    {
        EnsureLoggedIn();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 40);
        var url = $"https://api.bilibili.com/x/v3/fav/resource/list?media_id={mediaId}&pn={page}&ps={pageSize}&order=mtime&type=0&tid=0&platform=web&web_location=333.1387";
        using var doc = await GetJsonAsync(url, ct, referer: "https://www.bilibili.com/");
        EnsureOk(doc.RootElement);
        var result = new FavoritePage { Page = page, PageSize = pageSize };
        if (!TryGetObj(doc.RootElement, "data", out var data)) return result;
        if (TryGetObj(data, "medias", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray()) result.Items.Add(ParseLibraryItem(e, LibraryKind.Favorite));
        result.Items = result.Items.Where(x => !string.IsNullOrWhiteSpace(x.Title)).ToList();
        if (TryGetObj(data, "info", out var info)) result.Total = (int)Long(info, "media_count", "count");
        result.HasMore = Bool(data, "has_more");
        if (!result.HasMore && result.Total > 0) result.HasMore = page * pageSize < result.Total;
        if (result.Total == 0 && result.Items.Count >= pageSize) result.HasMore = true;
        return result;
    }

    // ------------------------------------------------------------------ 搜索（视频 / 番剧）

    public async Task<SearchPage> SearchAsync(string keyword, string type = "video", int page = 1, CancellationToken ct = default)
    {
        keyword = (keyword ?? "").Trim();
        if (keyword.Length == 0) throw new BiliApiException("请输入要搜索的关键词。");
        type = type is "bangumi" or "media_bangumi" or "media_ft" ? type : "video";
        var searchType = type == "bangumi" ? "media_bangumi" : type;
        page = Math.Max(1, page);
        var args = new Dictionary<string, string>
        {
            ["search_type"] = searchType,
            ["keyword"] = keyword,
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["page_size"] = "20",
            ["order"] = "totalrank"
        };
        JsonDocument? doc = null;
        Exception? lastError = null;
        try
        {
            var mixin = await EnsureWbiAsync(ct);
            var signed = WbiSigner.Sign("https://api.bilibili.com/x/web-interface/wbi/search/type", args, mixin);
            doc = await GetJsonAsync(signed, ct, referer: "https://search.bilibili.com/");
            if (RootCode(doc.RootElement) != 0)
            {
                lastError = new BiliApiException(FriendlyCode(RootCode(doc.RootElement), RootMessage(doc.RootElement)), RootCode(doc.RootElement));
                doc.Dispose(); doc = null;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { lastError = ex; }
        if (doc is null)
        {
            try
            {
                var plain = "https://api.bilibili.com/x/web-interface/search/type?" + string.Join("&",
                    args.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)));
                doc = await GetJsonAsync(plain, ct, referer: "https://search.bilibili.com/");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { lastError = ex; }
        }
        if (doc is null) throw lastError is BiliApiException ? lastError : new BiliApiException("搜索失败：" + (lastError?.Message ?? "请稍后重试"));
        using (doc)
        {
            var root = doc.RootElement;
            var code = RootCode(root);
            if (code != 0)
            {
                if (code == -412)
                    throw new BiliApiException("搜索触发了 B 站访问保护（412），请稍等几秒再试，或登录后搜索。", 412);
                throw new BiliApiException(FriendlyCode(code, RootMessage(root)), code);
            }
            var result = new SearchPage { Keyword = keyword, Type = searchType, Page = page, NumPages = 1 };
            if (!TryGetObj(root, "data", out var data)) return result;
            result.Total = (int)Long(data, "numResults");
            result.NumPages = Math.Max(1, (int)Long(data, "numPages"));
            if (result.Total <= 0 && result.NumPages <= 1) result.NumPages = 1;
            if (TryGetObj(data, "result", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in arr.EnumerateArray())
                {
                    var item = searchType == "video" ? ParseVideoSearchResult(e) : ParseBangumiSearchResult(e);
                    if (item is not null) result.Items.Add(item);
                }
            }
            return result;
        }
    }

    private static SearchResult? ParseVideoSearchResult(JsonElement e)
    {
        var title = CleanSearchTitle(Str(e, "title"));
        if (title.Length == 0) return null;
        var bvid = Str(e, "bvid");
        var aid = Long(e, "aid");
        if (bvid.Length == 0 && aid <= 0) return null;
        var owner = Str(e, "author");
        var item = new SearchResult
        {
            Type = "video",
            Title = title,
            Aid = aid,
            Bvid = bvid,
            CoverUrl = NormalizeUrl(Str(e, "pic")),
            OwnerName = owner,
            DurationText = Str(e, "duration"),
            Badge = Str(e, "typename"),
            PlayCount = Long(e, "play"),
            Link = bvid.Length > 0 ? "https://www.bilibili.com/video/" + bvid : "https://www.bilibili.com/video/av" + aid
        };
        item.Meta = string.Join(" · ", new[] { owner, item.DurationText, item.Badge }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return item;
    }

    private static SearchResult? ParseBangumiSearchResult(JsonElement e)
    {
        var title = CleanSearchTitle(Str(e, "title"));
        if (title.Length == 0) return null;
        var seasonId = (int)Long(e, "season_id");
        if (seasonId <= 0) return null;
        var typeName = Str(e, "season_type_name");
        var styles = Str(e, "styles");
        var epSize = (int)Long(e, "ep_size");
        var item = new SearchResult
        {
            Type = "bangumi",
            Title = title,
            SeasonId = seasonId,
            EpSize = epSize,
            CoverUrl = NormalizeUrl(Str(e, "cover", "pic")),
            OwnerName = typeName,
            Styles = styles,
            DurationText = epSize > 0 ? $"全 {epSize} 话" : "",
            Badge = typeName,
            Link = $"https://www.bilibili.com/bangumi/play/ss{seasonId}"
        };
        item.Meta = string.Join(" · ", new[] { typeName, item.DurationText, styles }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return item;
    }

    private static string CleanSearchTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var text = Regex.Replace(raw, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(text).Trim();
    }

    private void EnsureLoggedIn()
    {
        if (!CurrentUser.IsLogin && string.IsNullOrWhiteSpace(_credentials.CookieHeader))
            throw new BiliApiException("请先登录 B 站账号，才能访问稍后再看和收藏夹。", -101);
    }

    private static LibraryItem ParseLibraryItem(JsonElement e, LibraryKind kind)
    {
        var item = new LibraryItem
        {
            Kind = kind,
            Aid = Long(e, "aid", "id"),
            Bvid = Str(e, "bvid", "bv_id"),
            Cid = Long(e, "cid"),
            Title = Str(e, "title", "name"),
            CoverUrl = NormalizeUrl(Str(e, "pic", "cover")),
            DurationMs = (int)(Long(e, "duration") * 1000),
            ProgressMs = (long)Long(e, "progress") * 1000,
            Link = Str(e, "link")
        };
        item.SourceType = (int)Long(e, "type");
        if (item.Link.StartsWith("//")) item.Link = "https:" + item.Link;
        if (TryGetObj(e, "owner", out var owner)) item.OwnerName = Str(owner, "name");
        else if (TryGetObj(e, "upper", out var upper)) item.OwnerName = Str(upper, "name");
        if (Bool(e, "is_charge") || Long(e, "type") == 12) item.Badge = "会员 / 番剧";
        if (string.IsNullOrWhiteSpace(item.Link) && !string.IsNullOrWhiteSpace(item.Bvid))
            item.Link = "https://www.bilibili.com/video/" + item.Bvid;
        return item;
    }

    // ------------------------------------------------------------------ 网络与 JSON 工具

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct, string? cookieOverride = null, string? referer = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Referer", referer ?? "https://www.bilibili.com/");
        req.Headers.TryAddWithoutValidation("Origin", "https://www.bilibili.com");
        req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
        var cookie = cookieOverride ?? _credentials.CookieHeader;
        if (!string.IsNullOrWhiteSpace(cookie)) req.Headers.TryAddWithoutValidation("Cookie", cookie);
        try
        {
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode == 412)
                    throw new BiliApiException("B 站接口触发了访问保护（HTTP 412），请稍后再试或更换网络。", 412);
                throw new BiliApiException($"B 站接口返回 HTTP {(int)resp.StatusCode}，请检查网络后重试。", (int)resp.StatusCode);
            }
            if (string.IsNullOrWhiteSpace(text)) throw new BiliApiException("B 站返回了空响应，请稍后重试。");
            try { return JsonDocument.Parse(text); }
            catch (JsonException) { throw new BiliApiException("B 站返回了无法识别的内容，请稍后重试。"); }
        }
        catch (BiliApiException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TaskCanceledException) { throw new BiliApiException("请求 B 站超时，请检查网络或代理设置。"); }
        catch (HttpRequestException ex) { throw new BiliApiException("无法连接 B 站，请检查网络或代理设置（" + ex.Message + "）。"); }
    }

    private static List<string> ReadUrls(JsonElement e, params string[] primaryNames)
    {
        var urls = new List<string>();
        var primary = primaryNames.Length > 0 ? Str(e, primaryNames) : Str(e, "baseUrl", "base_url", "url");
        if (!string.IsNullOrWhiteSpace(primary)) urls.Add(primary);
        foreach (var name in new[] { "backupUrl", "backup_url" })
        {
            if (e.TryGetProperty(name, out var b) && b.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in b.EnumerateArray())
                {
                    var s = x.GetString();
                    if (!string.IsNullOrWhiteSpace(s) && !urls.Contains(s)) urls.Add(s);
                }
            }
        }
        return urls;
    }

    public static string ShortQualityName(int id) => id switch
    {
        127 => "8K 超高清",
        126 => "杜比视界",
        125 => "HDR 真彩",
        120 => "4K 超清",
        116 => "1080P 60帧",
        112 => "1080P 高码率",
        80 => "1080P 高清",
        74 => "720P 60帧",
        64 => "720P 高清",
        32 => "480P 清晰",
        16 => "360P 流畅",
        _ => "原画"
    };

    private static string ShortAudioName(int id, string mime, string codecs) => id switch
    {
        30251 => "Hi-Res 无损",
        30250 => "杜比全景声",
        30280 => "高码率音频",
        30232 => "标准音频",
        30216 => "流畅音频",
        _ => mime.Contains("flac", StringComparison.OrdinalIgnoreCase) || codecs.Contains("flac", StringComparison.OrdinalIgnoreCase) ? "Hi-Res 无损" : $"音频 {id}"
    };

    private static int RootCode(JsonElement root) => (int)Long(root, "code");
    private static string RootMessage(JsonElement root) => Str(root, "message", "msg");
    private static void EnsureOk(JsonElement root)
    {
        var code = RootCode(root);
        if (code != 0) throw new BiliApiException(FriendlyCode(code, RootMessage(root)), code);
    }

    public static string FriendlyCode(int code, string message)
    {
        var m = code switch
        {
            -101 => "还没有登录 B 站，请先登录账号",
            -400 => "请求参数有误",
            -404 => "内容不存在或已被删除",
            -412 => "触发了 B 站访问保护，请稍后重试",
            62002 => "稿件不可见（可能已被删除或设为私密）",
            62004 => "稿件正在审核中",
            62012 => "仅 UP 主自己可见",
            87008 => "该内容受版权或地区限制，暂时无法获取",
            _ => ""
        };
        if (m.Length > 0 && !string.IsNullOrWhiteSpace(message) && !m.Contains(message)) return $"B 站提示：{m}（{message}）";
        if (m.Length > 0) return "B 站提示：" + m;
        if (!string.IsNullOrWhiteSpace(message)) return $"B 站返回错误 {code}：{message}";
        return $"B 站返回错误 {code}";
    }

    private static bool TryGetObj(JsonElement parent, string name, out JsonElement child)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out child) && child.ValueKind != JsonValueKind.Null && child.ValueKind != JsonValueKind.Undefined) return true;
        child = default;
        return false;
    }

    private static JsonElement? GetObj(JsonElement parent, string name) => TryGetObj(parent, name, out var c) ? c : null;

    private static string Str(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return "";
        foreach (var n in names)
        {
            if (e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.String) return v.GetString() ?? "";
                if (v.ValueKind == JsonValueKind.Number) return v.GetRawText();
            }
        }
        return "";
    }

    private static long Long(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return 0;
        foreach (var n in names)
        {
            if (!e.TryGetProperty(n, out var v)) continue;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return (long)d;
            if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)) return p;
        }
        return 0;
    }

    private static bool Bool(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return false;
        foreach (var n in names)
        {
            if (!e.TryGetProperty(n, out var v)) continue;
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l != 0;
            if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out var b)) return b;
        }
        return false;
    }

    private static double ParseDouble(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    private static string NormalizeUrl(string url)
    {
        url = (url ?? "").Trim();
        if (url.StartsWith("//")) return "https:" + url;
        if (url.StartsWith("http://")) return "https://" + url[7..];
        return url;
    }
}

internal static class StringExtensions
{
    public static string Default(this string s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s;
}
