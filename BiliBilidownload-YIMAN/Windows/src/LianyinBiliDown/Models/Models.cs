using LianyinBiliDown.Services;

namespace LianyinBiliDown.Models;

public enum MediaKind
{
    Video,
    Pgc
}

/// <summary>一集正片、一个分 P 或一段预告/花絮。</summary>
public sealed class EpisodeItem
{
    public int Page { get; set; } = 1;
    public long Aid { get; set; }
    public string Bvid { get; set; } = "";
    public long Cid { get; set; }
    public int EpId { get; set; }
    public string Group { get; set; } = "";
    public bool IsMain { get; set; } = true;
    public string Title { get; set; } = "";
    public string LongTitle { get; set; } = "";
    public string Badge { get; set; } = "";
    public int DurationMs { get; set; }
    public string Key => EpId > 0 ? $"ep{EpId}" : $"p{Page}";

    public string EpisodeTitle
    {
        get
        {
            var main = string.IsNullOrWhiteSpace(Title) ? "正片" : Title.Trim();
            var sub = LongTitle.Trim();
            if (sub.Length == 0 || sub == main) return main;
            if (main == "正片" || main == "1") return main == "正片" ? sub : $"{main} · {sub}";
            return $"{main} · {sub}";
        }
    }

    public string DurationText
    {
        get
        {
            if (DurationMs <= 0) return "";
            var t = TimeSpan.FromMilliseconds(DurationMs);
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }
    }
}

/// <summary>解析后的视频 / 番剧 / 电影信息。</summary>
public sealed class MediaInfo
{
    public MediaKind Kind { get; set; }
    public string InputUrl { get; set; } = "";
    public long Aid { get; set; }
    public string Bvid { get; set; } = "";
    public long Cid { get; set; }
    public int SeasonId { get; set; }
    public int EpId { get; set; }
    public int PgcType { get; set; }
    public string Title { get; set; } = "";
    public string CoverUrl { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public int DurationMs { get; set; }
    public List<EpisodeItem> Episodes { get; set; } = new();
    public int FocusIndex { get; set; }
    public string AccessNote { get; set; } = "";
    public string RawInput { get; set; } = "";

    public bool IsPgc => Kind == MediaKind.Pgc;
    public bool IsMovie => Kind == MediaKind.Pgc && PgcType == 2;

    public string TypeLabel => Kind == MediaKind.Video
        ? (string.IsNullOrWhiteSpace(Category) ? "视频" : Category)
        : PgcType switch
        {
            1 => "番剧",
            2 => "电影",
            3 => "纪录片",
            4 => "国创",
            5 => "电视剧",
            6 => "综艺",
            7 => "纪录片",
            _ => "番剧"
        };

    public string KindGlyph => Kind == MediaKind.Video ? "\uE714" : (IsMovie ? "\uE8B2" : "\uE7F4");

    public EpisodeItem? FocusEpisode =>
        Episodes.Count == 0 ? null : Episodes[Math.Clamp(FocusIndex, 0, Episodes.Count - 1)];
}

public sealed class VideoFormat
{
    public int Id { get; set; }
    public int CodecId { get; set; }
    public string CodecFamily { get; set; } = "";
    public string Codecs { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public double Fps { get; set; }
    public long Bandwidth { get; set; }
    public string TierName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string Url { get; set; } = "";
    public List<string> Backups { get; set; } = new();
    public string MimeType { get; set; } = "video/mp4";
    public bool IsHdr { get; set; }
    public bool IsDolbyVision { get; set; }
    public bool Is4K => Height >= 2000 || Id == 120;
    public bool Is8K => Height >= 4000 || Id == 127;

    public string Label
    {
        get
        {
            var parts = new List<string> { ShortName };
            if (Width > 0 && Height > 0) parts.Add($"{Width}×{Height}");
            if (Fps > 0) parts.Add($"{Fps:0.##} fps");
            if (!string.IsNullOrEmpty(CodecFamily)) parts.Add(CodecFamily);
            if (IsDolbyVision && !ShortName.Contains("杜比")) parts.Add("杜比视界");
            if (IsHdr && !ShortName.Contains("HDR")) parts.Add("HDR");
            return string.Join(" · ", parts);
        }
    }

    public string CodecTag => string.IsNullOrEmpty(CodecFamily) ? Codecs : CodecFamily;
}

public sealed class AudioFormat
{
    public int Id { get; set; }
    public string Codecs { get; set; } = "";
    public string MimeType { get; set; } = "audio/mp4";
    public long Bandwidth { get; set; }
    public int SamplingRate { get; set; }
    public string Url { get; set; } = "";
    public List<string> Backups { get; set; } = new();
    public string ShortName { get; set; } = "";
    public bool IsHiRes { get; set; }
    public bool IsDolby { get; set; }
    public bool IsFlac => IsHiRes || Id == 30251 || MimeType.Contains("flac", StringComparison.OrdinalIgnoreCase) || Codecs.Contains("flac", StringComparison.OrdinalIgnoreCase);

    public string Label
    {
        get
        {
            var parts = new List<string> { ShortName };
            if (IsFlac) parts.Add("FLAC 无损");
            if (IsDolby) parts.Add("杜比全景声");
            if (SamplingRate > 0) parts.Add($"{SamplingRate / 1000.0:0.#} kHz");
            if (Bandwidth > 0) parts.Add($"{Bandwidth / 1000.0:0} kbps");
            return string.Join(" · ", parts.Distinct());
        }
    }
}

public sealed class DurlPart
{
    public string Url { get; set; } = "";
    public List<string> Backups { get; set; } = new();
    public long Size { get; set; }
    public long LengthMs { get; set; }
    public int Order { get; set; }
}

public sealed class QualityOption
{
    public int Id { get; set; }
    public string Label { get; set; } = "";
}

public sealed class PlayInfo
{
    public List<VideoFormat> Videos { get; set; } = new();
    public List<AudioFormat> Audios { get; set; } = new();
    public List<DurlPart> DirectParts { get; set; } = new();
    public bool IsPreview { get; set; }
    public string Notice { get; set; } = "";
    public int Quality { get; set; }
    public string FormatKind { get; set; } = "";
    /// <summary>接口标称支持的清晰度（即使当前账号无权取到对应流）。</summary>
    public List<QualityOption> AdvertisedQualities { get; set; } = new();

    public bool HasDash => Videos.Count > 0;
    public bool HasDirect => DirectParts.Count > 0;
    public bool HasHiRes => Audios.Any(a => a.IsFlac);
    public bool Has4K => Videos.Any(v => v.Is4K);
    public bool Has1080P => Videos.Any(v => v.Id >= 80 || v.Height >= 1080);
    public int HighestAdvertisedId => AdvertisedQualities.Count == 0 ? 0 : AdvertisedQualities.Max(q => q.Id);
    public string AdvertisedSummary => string.Join(" / ", AdvertisedQualities.OrderByDescending(q => q.Id).Take(5).Select(q => q.Label));

    public VideoFormat? BestVideo(string? codecPref = null)
    {
        return OrderVideos(Videos, codecPref).FirstOrDefault();
    }

    public AudioFormat? BestAudio() => OrderAudios(Audios).FirstOrDefault();

    public VideoFormat? FindVideo(int targetQualityId, string? codecPref)
    {
        IEnumerable<VideoFormat> pool = Videos;
        if (targetQualityId > 0)
        {
            var exact = Videos.Where(v => v.Id == targetQualityId).ToList();
            if (exact.Count > 0) pool = exact;
            else
            {
                var fallback = Videos.Where(v => v.Id < targetQualityId).ToList();
                if (fallback.Count > 0)
                {
                    var bestTier = fallback.Max(v => v.Id);
                    pool = fallback.Where(v => v.Id == bestTier).ToList();
                }
                else pool = Videos;
            }
        }
        return OrderVideos(pool, codecPref).FirstOrDefault();
    }

    public AudioFormat? FindAudio(int targetAudioId)
    {
        if (targetAudioId > 0)
        {
            var exact = Audios.Where(a => a.Id == targetAudioId).ToList();
            if (exact.Count > 0) return OrderAudios(exact).First();
        }
        return BestAudio();
    }

    public static List<VideoFormat> OrderVideos(IEnumerable<VideoFormat> source, string? codecPref = null)
    {
        int CodecRank(VideoFormat v)
        {
            var pref = codecPref ?? "自动";
            if (pref is "HEVC" or "AVC" or "AV1") return v.CodecFamily == pref ? 0 : 1;
            return v.CodecFamily switch { "HEVC" => 0, "AVC" => 1, "AV1" => 2, _ => 3 };
        }

        return source
            .OrderByDescending(v => v.Height > 0 ? v.Height : (v.Id == 127 ? 4320 : v.Id == 120 ? 2160 : 0))
            .ThenBy(v => v.IsDolbyVision ? 1 : 0)
            .ThenByDescending(v => v.Id)
            .ThenByDescending(v => v.Fps)
            .ThenBy(v => CodecRank(v))
            .ThenByDescending(v => v.Bandwidth)
            .ToList();
    }

    public static List<AudioFormat> OrderAudios(IEnumerable<AudioFormat> source)
    {
        int Rank(AudioFormat a) => a.IsHiRes ? 0 : a.IsDolby ? 1 : a.Id switch { 30280 => 2, 30232 => 3, 30216 => 4, _ => 5 };
        return source.OrderBy(Rank).ThenByDescending(a => a.Bandwidth).ToList();
    }
}

public enum LibraryKind { WatchLater, Favorite }

public sealed class LibraryItem
{
    public LibraryKind Kind { get; set; }
    public long Aid { get; set; }
    public string Bvid { get; set; } = "";
    public long Cid { get; set; }
    public string Title { get; set; } = "";
    public string CoverUrl { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public int DurationMs { get; set; }
    public long ProgressMs { get; set; }
    public string Badge { get; set; } = "";
    public string Link { get; set; } = "";
    public int SourceType { get; set; }

    public string DurationText => DurationMs <= 0 ? "" : Humanize.Duration(DurationMs);
    public string LinkOrVideo
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Bvid)) return "https://www.bilibili.com/video/" + Bvid;
            if (Aid > 0) return "https://www.bilibili.com/video/av" + Aid;
            if (!string.IsNullOrWhiteSpace(Link))
            {
                var scheme = System.Text.RegularExpressions.Regex.Match(Link, @"bilibili://video/(\d+)");
                if (scheme.Success) return "https://www.bilibili.com/video/av" + scheme.Groups[1].Value;
                if (Link.StartsWith("//")) return "https:" + Link;
                return Link;
            }
            return "";
        }
    }
    public bool IsPlayable
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Bvid) || Aid > 0) return true;
            var link = Link ?? "";
            return link.Contains("/video/", StringComparison.OrdinalIgnoreCase)
                || link.Contains("/bangumi/play/", StringComparison.OrdinalIgnoreCase)
                || link.Contains("/cheese/play/", StringComparison.OrdinalIgnoreCase)
                || link.Contains("b23.tv", StringComparison.OrdinalIgnoreCase)
                || link.Contains("bili2233", StringComparison.OrdinalIgnoreCase);
        }
    }
}

public sealed class FavoriteFolder
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public int MediaCount { get; set; }
    public override string ToString() => $"{Title}（{MediaCount}）";
}

/// <summary>收藏夹分页结果。</summary>
public sealed class FavoritePage
{
    public List<LibraryItem> Items { get; set; } = new();
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 40;
    public int Total { get; set; }
    public bool HasMore { get; set; }
    public int NumPages => PageSize > 0 && Total > 0 ? Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize)) : (HasMore ? Page + 1 : Page);
}

/// <summary>B 站搜索（视频 / 番剧）单条结果。</summary>
public sealed class SearchResult
{
    public string Type { get; set; } = "video";
    public string Title { get; set; } = "";
    public long Aid { get; set; }
    public string Bvid { get; set; } = "";
    public int SeasonId { get; set; }
    public int EpSize { get; set; }
    public string CoverUrl { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Meta { get; set; } = "";
    public string DurationText { get; set; } = "";
    public string Badge { get; set; } = "";
    public string Styles { get; set; } = "";
    public string Link { get; set; } = "";
    public long PlayCount { get; set; }
    public bool IsBangumi => Type == "bangumi";
    public bool IsPlayable => !string.IsNullOrWhiteSpace(Link);
}

public sealed class SearchPage
{
    public List<SearchResult> Items { get; set; } = new();
    public int Page { get; set; } = 1;
    public int NumPages { get; set; } = 1;
    public int Total { get; set; }
    public string Keyword { get; set; } = "";
    public string Type { get; set; } = "video";
    public bool HasMore => Page < NumPages;
}

/// <summary>本机 B 站客户端 / App 下载缓存目录中的一条可合成记录。</summary>
public sealed class LocalCacheItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Quality { get; set; } = "";
    public string CoverUrl { get; set; } = "";
    public string VideoPath { get; set; } = "";
    public string AudioPath { get; set; } = "";
    public string VideoName { get; set; } = "";
    public string AudioName { get; set; } = "";
    public long TotalBytes { get; set; }
    public int DurationMs { get; set; }
    public string SourceDir { get; set; } = "";
    public bool HasAudio => !string.IsNullOrWhiteSpace(AudioPath);
    public string SizeText => Humanize.Bytes(TotalBytes);
    public string QualityText => string.IsNullOrWhiteSpace(Quality) ? "本地缓存" : Quality;
    public override string ToString() => Title;
}

public sealed class UserProfile
{
    public bool IsLogin { get; set; }
    public long Mid { get; set; }
    public string Name { get; set; } = "";
    public string Face { get; set; } = "";
    public int Level { get; set; }
    public bool IsVip { get; set; }
    public string VipLabel => IsVip ? "大会员" : "";
}

public sealed class BiliApiException : Exception
{
    public int Code { get; }
    public BiliApiException(string message, int code = 0) : base(message) { Code = code; }
}
