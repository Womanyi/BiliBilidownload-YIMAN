package com.manyi.lianyinbilidown.data

import com.manyi.lianyinbilidown.model.*

enum class TaskStatus { QUEUED, RESOLVING, DOWNLOADING, MERGING, PAUSED, COMPLETED, FAILED, CANCELED }

data class DownloadTask(
    val id: String = java.util.UUID.randomUUID().toString(),
    val media: MediaInfo,
    val episode: Episode,
    val displayTitle: String,
    val qualityId: Int = 0,
    val codecPref: String = "自动",
    val audioId: Int = 0,
    val audioOnly: Boolean = false,
    val coverUrl: String = "",
    val status: TaskStatus = TaskStatus.QUEUED,
    val stage: String = "排队中",
    val downloaded: Long = 0,
    val total: Long = 0,
    val speed: Double = 0.0,
    val outputPath: String = "",
    val error: String = "",
    val isPreview: Boolean = false,
    val qualitySummary: String = "",
    val createdAt: Long = System.currentTimeMillis(),
    val mergeProgress: Float = 0f,
) {
    val progress: Float get() = if (status == TaskStatus.COMPLETED) 1f else if (total > 0) (downloaded.toDouble() / total).toFloat().coerceIn(0f, 1f) else 0f
    val mergePercent: Int get() = (mergeProgress.coerceIn(0f, 1f) * 100).toInt()
    val remainingBytes: Long get() = (total - downloaded).coerceAtLeast(0)
    val etaText: String
        get() = if (status == TaskStatus.DOWNLOADING && total > 0 && speed > 1) humanEta(remainingBytes, speed) else "--:--"
    val subtitle: String
        get() {
            val q = qualitySummary.ifBlank { if (audioOnly) "音频" else "最佳画质" }
            return when (status) {
                TaskStatus.QUEUED -> "排队中  ·  $q"
                TaskStatus.RESOLVING -> "正在获取最新下载地址…"
                TaskStatus.DOWNLOADING -> "$stage  ·  $q"
                TaskStatus.MERGING -> "FFmpeg 无损封装中… $mergePercent%"
                TaskStatus.PAUSED -> "已暂停  ·  $q"
                TaskStatus.COMPLETED -> "已完成  ·  $q"
                TaskStatus.FAILED -> error.ifBlank { "下载失败" }
                TaskStatus.CANCELED -> "已取消"
            }
        }
}

data class ResolvedPlan(
    val media: MediaInfo,
    val episode: Episode,
    val play: PlayInfo,
    val video: VideoFormat?,
    val audio: AudioFormat?,
    val directParts: List<DurlPart>,
    val audioOnly: Boolean,
    val isPreview: Boolean,
    val qualitySummary: String,
    val notice: String,
    val outputStem: String,
) {
    val kind: PlanKind get() = if (directParts.isNotEmpty()) PlanKind.DIRECT else PlanKind.DASH
    fun formatKey(): String = if (kind == PlanKind.DIRECT)
        "direct:${directParts.size}:${directParts.joinToString(",") { it.size.toString() }}:$audioOnly"
    else "dash:${video?.id}:${video?.codecFamily}:${audio?.id}:${audio?.codecs}:$audioOnly"
}

enum class PlanKind { DASH, DIRECT }
