package com.manyi.lianyinbilidown.model

enum class MediaKind { VIDEO, PGC }

data class Episode(
    val page: Int = 1,
    val aid: Long = 0,
    val bvid: String = "",
    val cid: Long = 0,
    val epId: Int = 0,
    val group: String = "",
    val isMain: Boolean = true,
    val title: String = "",
    val longTitle: String = "",
    val badge: String = "",
    val durationMs: Int = 0,
) {
    val key: String get() = if (epId > 0) "ep$epId" else "p$page"
    val episodeTitle: String
        get() {
            val main = title.ifBlank { "正片" }
            val sub = longTitle.trim()
            if (sub.isEmpty() || sub == main) return main
            if (main == "正片") return sub
            if (main == "1") return "$main · $sub"
            return "$main · $sub"
        }
    val durationText: String
        get() {
            if (durationMs <= 0) return ""
            val total = durationMs / 1000
            val h = total / 3600
            val m = total % 3600 / 60
            val s = total % 60
            return if (h > 0) "%d:%02d:%02d".format(h, m, s) else "%d:%02d".format(m, s)
        }
}

data class MediaInfo(
    val kind: MediaKind,
    val inputUrl: String = "",
    val aid: Long = 0,
    val bvid: String = "",
    val cid: Long = 0,
    val seasonId: Int = 0,
    val epId: Int = 0,
    val pgcType: Int = 0,
    val title: String = "",
    val coverUrl: String = "",
    val ownerName: String = "",
    val category: String = "",
    val description: String = "",
    val durationMs: Int = 0,
    val episodes: MutableList<Episode> = mutableListOf(),
    var focusIndex: Int = 0,
    val accessNote: String = "",
) {
    val isPgc get() = kind == MediaKind.PGC
    val isMovie get() = kind == MediaKind.PGC && pgcType == 2
    val focusEpisode get() = episodes.getOrNull(focusIndex.coerceIn(0, (episodes.size - 1).coerceAtLeast(0)))
    val typeLabel: String
        get() = if (kind == MediaKind.VIDEO) category.ifBlank { "视频" } else when (pgcType) {
            1 -> "番剧"; 2 -> "电影"; 3 -> "纪录片"; 4 -> "国创";
            5 -> "电视剧"; 6 -> "综艺"; 7 -> "纪录片"; else -> "番剧"
        }
}

data class VideoFormat(
    val id: Int,
    val codecId: Int = 0,
    val codecFamily: String = "",
    val codecs: String = "",
    val width: Int = 0,
    val height: Int = 0,
    val fps: Double = 0.0,
    val bandwidth: Long = 0,
    val shortName: String = "",
    val url: String = "",
    val backups: List<String> = emptyList(),
    val isHdr: Boolean = false,
    val isDolbyVision: Boolean = false,
) {
    val label: String
        get() {
            val parts = mutableListOf(shortName)
            if (width > 0 && height > 0) parts.add("${width}×$height")
            if (fps > 0) parts.add("%.0f fps".format(fps))
            if (codecFamily.isNotEmpty()) parts.add(codecFamily)
            if (isDolbyVision && !shortName.contains("杜比")) parts.add("杜比视界")
            if (isHdr && !shortName.contains("HDR")) parts.add("HDR")
            return parts.joinToString(" · ")
        }
}

data class AudioFormat(
    val id: Int,
    val codecs: String = "",
    val mimeType: String = "audio/mp4",
    val bandwidth: Long = 0,
    val samplingRate: Int = 0,
    val url: String = "",
    val backups: List<String> = emptyList(),
    val shortName: String = "",
    val isHiRes: Boolean = false,
    val isDolby: Boolean = false,
) {
    val isFlac: Boolean
        get() = isHiRes || id == 30251 || mimeType.contains("flac", true) || codecs.contains("flac", true)
    val label: String
        get() {
            val p = mutableListOf(shortName)
            if (isFlac) p.add("FLAC 无损")
            if (isDolby) p.add("杜比全景声")
            if (samplingRate > 0) p.add("%.1f kHz".format(samplingRate / 1000.0))
            if (bandwidth > 0) p.add("${bandwidth / 1000} kbps")
            return p.distinct().joinToString(" · ")
        }
}

data class DurlPart(
    val url: String,
    val backups: List<String> = emptyList(),
    val size: Long = 0,
    val lengthMs: Long = 0,
    val order: Int = 0,
)

data class QualityOption(val id: Int, val label: String)

data class PlayInfo(
    var videos: List<VideoFormat> = emptyList(),
    var audios: List<AudioFormat> = emptyList(),
    var directParts: List<DurlPart> = emptyList(),
    var isPreview: Boolean = false,
    var notice: String = "",
    var formatKind: String = "",
    var advertisedQualities: List<QualityOption> = emptyList(),
) {
    val hasDash get() = videos.isNotEmpty()
    val hasDirect get() = directParts.isNotEmpty()
    val has4K get() = videos.any { it.height >= 2000 || it.id == 120 }
    val has1080P get() = videos.any { it.id >= 80 || it.height >= 1080 }
    val hasHiRes get() = audios.any { it.isFlac }
    val highestAdvertisedId get() = advertisedQualities.maxOfOrNull { it.id } ?: 0
    val advertisedSummary get() = advertisedQualities.sortedByDescending { it.id }.take(5).joinToString(" / ") { it.label }

    fun bestVideo(codecPref: String = "自动"): VideoFormat? = orderVideos(videos, codecPref).firstOrNull()
    fun bestAudio(): AudioFormat? = orderAudios(audios).firstOrNull()
    fun findVideo(targetId: Int, codecPref: String): VideoFormat? {
        var pool = videos
        if (targetId > 0) {
            val exact = videos.filter { it.id == targetId }
            pool = if (exact.isNotEmpty()) exact else {
                val lower = videos.filter { it.id < targetId }
                if (lower.isNotEmpty()) {
                    val bestTier = lower.maxOf { it.id }
                    lower.filter { it.id == bestTier }
                } else videos
            }
        }
        return orderVideos(pool, codecPref).firstOrNull()
    }
    fun findAudio(targetId: Int): AudioFormat? {
        if (targetId > 0) audios.firstOrNull { it.id == targetId }?.let { return it }
        return bestAudio()
    }

    companion object {
        fun orderVideos(source: Collection<VideoFormat>, codecPref: String): List<VideoFormat> {
            fun rank(v: VideoFormat): Int = if (codecPref in listOf("HEVC", "AVC", "AV1")) {
                if (v.codecFamily == codecPref) 0 else 1
            } else when (v.codecFamily) { "HEVC" -> 0; "AVC" -> 1; "AV1" -> 2; else -> 3 }
            return source.sortedWith(
                compareByDescending<VideoFormat> { if (it.height > 0) it.height else when (it.id) { 127 -> 4320; 120 -> 2160; else -> 0 } }
                    .thenBy { if (it.isDolbyVision) 1 else 0 }
                    .thenByDescending { it.id }
                    .thenByDescending { it.fps }
                    .thenBy { rank(it) }
                    .thenByDescending { it.bandwidth }
            )
        }
        fun orderAudios(source: Collection<AudioFormat>): List<AudioFormat> {
            fun rank(a: AudioFormat) = when {
                a.isHiRes -> 0; a.isDolby -> 1; a.id == 30280 -> 2;
                a.id == 30232 -> 3; a.id == 30216 -> 4; else -> 5
            }
            return source.sortedWith(compareBy<AudioFormat> { rank(it) }.thenByDescending { it.bandwidth })
        }
    }
}

data class UserProfile(
    val isLogin: Boolean = false,
    val mid: Long = 0,
    val name: String = "",
    val face: String = "",
    val level: Int = 0,
    val isVip: Boolean = false,
)

data class LibraryItem(
    val kind: String,
    val aid: Long = 0,
    val bvid: String = "",
    val cid: Long = 0,
    val title: String = "",
    val coverUrl: String = "",
    val ownerName: String = "",
    val durationMs: Int = 0,
    val progressMs: Long = 0,
    val badge: String = "",
    val link: String = "",
    val sourceType: Int = 0,
) {
    val linkOrVideo: String
        get() {
            if (bvid.isNotBlank()) return "https://www.bilibili.com/video/$bvid"
            if (aid > 0) return "https://www.bilibili.com/video/av$aid"
            if (link.isNotBlank()) {
                Regex("bilibili://video/(\\d+)").find(link)?.groupValues?.get(1)?.let {
                    return "https://www.bilibili.com/video/av$it"
                }
                if (link.startsWith("//")) return "https:$link"
                return link
            }
            return ""
        }
    val isPlayable: Boolean
        get() = bvid.isNotBlank() || aid > 0 || link.contains("/video/", true) ||
                link.contains("/bangumi/play/", true) || link.contains("/cheese/play/", true) ||
                link.contains("b23.tv", true) || link.contains("bili2233", true)
    val durationText: String get() = formatDuration(durationMs)
}

data class FavoriteFolder(val id: Long, val title: String, val mediaCount: Int) {
    override fun toString(): String = "$title（$mediaCount）"
}

data class FavoritePage(
    val items: List<LibraryItem> = emptyList(),
    val page: Int = 1,
    val pageSize: Int = 40,
    val total: Int = 0,
    val hasMore: Boolean = false,
) {
    val numPages: Int
        get() = when {
            total > 0 && pageSize > 0 -> ((total + pageSize - 1) / pageSize).coerceAtLeast(1)
            hasMore -> page + 1
            else -> page
        }
}

data class SearchResult(
    val type: String = "video",
    val title: String = "",
    val aid: Long = 0,
    val bvid: String = "",
    val seasonId: Int = 0,
    val epSize: Int = 0,
    val coverUrl: String = "",
    val ownerName: String = "",
    val meta: String = "",
    val durationText: String = "",
    val badge: String = "",
    val styles: String = "",
    val link: String = "",
    val playCount: Long = 0,
) {
    val isBangumi: Boolean get() = type == "bangumi"
    val isPlayable: Boolean get() = link.isNotBlank()
    val displayMeta: String
        get() {
            val parts = mutableListOf<String>()
            if (meta.isNotBlank()) parts.add(meta)
            if (!isBangumi && playCount > 0) parts.add("播放 " + formatPlayCount(playCount))
            return parts.joinToString("  ·  ")
        }
}

data class SearchPage(
    val items: List<SearchResult> = emptyList(),
    val page: Int = 1,
    val numPages: Int = 1,
    val total: Int = 0,
    val keyword: String = "",
    val type: String = "video",
) {
    val hasMore: Boolean get() = page < numPages
}

data class LocalCacheItem(
    val id: String,
    val title: String,
    val quality: String = "",
    val coverUrl: String = "",
    val videoUri: String = "",
    val audioUri: String = "",
    val videoName: String = "",
    val audioName: String = "",
    val totalBytes: Long = 0,
    val durationMs: Int = 0,
    val sourceDir: String = "",
    val fromSaf: Boolean = false,
) {
    val hasAudio: Boolean get() = audioUri.isNotBlank()
    val qualityText: String get() = quality.ifBlank { "本地缓存" }
}

fun formatPlayCount(value: Long): String = when {
    value >= 100_000_000 -> "%.1f 亿".format(value / 100_000_000.0).replace(".0 ", " ")
    value >= 10_000 -> "%.1f 万".format(value / 10_000.0).replace(".0 ", " ")
    else -> value.toString()
}

fun formatDuration(ms: Int): String {
    if (ms <= 0) return ""
    val t = ms / 1000
    return if (t >= 3600) "%d:%02d:%02d".format(t / 3600, t % 3600 / 60, t % 60) else "%d:%02d".format(t / 60, t % 60)
}

fun humanBytes(bytes: Long): String {
    if (bytes <= 0) return "0 B"
    val units = arrayOf("B", "KB", "MB", "GB", "TB")
    var v = bytes.toDouble(); var i = 0
    while (v >= 1024 && i < units.size - 1) { v /= 1024; i++ }
    return if (i == 0) "${v.toLong()} B" else "%.2f %s".format(v, units[i])
}

fun humanSpeed(bytesPerSec: Double): String = if (bytesPerSec <= 0) "" else humanBytes(bytesPerSec.toLong()) + "/s"

fun humanEta(remaining: Long, speed: Double): String {
    if (remaining <= 0) return "00:00"
    if (speed <= 1) return "--:--"
    val sec = (remaining / speed).toInt()
    return if (sec >= 3600) "%d:%02d:%02d".format(sec / 3600, sec % 3600 / 60, sec % 60) else "%02d:%02d".format(sec / 60, sec % 60)
}
