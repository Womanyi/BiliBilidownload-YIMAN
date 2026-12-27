using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>把链接 / 媒体信息统一转换为下载任务，供批量导入与稍后再看/收藏夹复用。</summary>
public static class QueuePlanner
{
    public static async Task<List<DownloadTask>> FromLinkAsync(BiliApiClient api, string link, bool allMainEpisodes,
        bool audioOnly, string codecPreference, CancellationToken ct)
    {
        var media = await api.ResolveAsync(link, ct);
        return FromMedia(media, allMainEpisodes, audioOnly, codecPreference);
    }

    public static List<DownloadTask> FromMedia(MediaInfo media, bool allMainEpisodes, bool audioOnly, string codecPreference)
    {
        var focus = media.FocusEpisode ?? media.Episodes.FirstOrDefault();
        if (focus is null) return new List<DownloadTask>();
        var episodes = new List<EpisodeItem>();
        if (allMainEpisodes)
        {
            episodes.AddRange(media.Episodes.Where(e => e.IsMain
                && !e.Badge.Contains("预告")
                && !e.Group.Contains("预告")
                && !e.Group.Contains("花絮")));
        }
        if (episodes.Count == 0) episodes.Add(focus);

        var tasks = new List<DownloadTask>();
        foreach (var ep in episodes)
        {
            tasks.Add(new DownloadTask
            {
                Media = media,
                Episode = ep,
                DisplayTitle = FileRules.FullDisplayTitle(media, ep),
                QualityId = 0,
                CodecPreference = string.IsNullOrWhiteSpace(codecPreference) ? "自动" : codecPreference,
                AudioId = 0,
                AudioOnly = audioOnly,
                CoverUrl = media.CoverUrl,
                IsMovie = media.IsMovie
            });
        }
        return tasks;
    }
}