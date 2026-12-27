package com.manyi.lianyinbilidown.data

import com.manyi.lianyinbilidown.model.Episode
import com.manyi.lianyinbilidown.model.MediaInfo
import com.manyi.lianyinbilidown.net.BiliApi

object QueuePlanner {
    suspend fun fromLink(api: BiliApi, link: String, allMain: Boolean, audioOnly: Boolean, codec: String): List<DownloadTask> {
        val media = api.resolve(link)
        return fromMedia(media, allMain, audioOnly, codec)
    }

    fun fromMedia(media: MediaInfo, allMain: Boolean, audioOnly: Boolean, codec: String): List<DownloadTask> {
        val focus = media.focusEpisode ?: return emptyList()
        val episodes = mutableListOf<Episode>()
        if (allMain) {
            episodes.addAll(media.episodes.filter {
                it.isMain && !it.badge.contains("预告") && !it.group.contains("预告") && !it.group.contains("花絮")
            })
        }
        if (episodes.isEmpty()) episodes.add(focus)
        return episodes.map { ep ->
            DownloadTask(
                media = media,
                episode = ep,
                displayTitle = FileRules.fullTitle(media, ep),
                qualityId = 0,
                codecPref = codec.ifBlank { "自动" },
                audioId = 0,
                audioOnly = audioOnly,
                coverUrl = media.coverUrl,
            )
        }
    }
}