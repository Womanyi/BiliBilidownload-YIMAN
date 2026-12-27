package com.manyi.lianyinbilidown.data

import android.content.Context
import android.net.Uri
import android.os.Environment
import android.provider.DocumentsContract
import android.util.Log
import androidx.documentfile.provider.DocumentFile
import com.arthenica.ffmpegkit.FFmpegKit
import com.arthenica.ffmpegkit.ReturnCode
import com.manyi.lianyinbilidown.model.LocalCacheItem
import com.manyi.lianyinbilidown.net.BiliApi
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File

/** 扫描 Android 设备上的 B 站离线缓存（entry.json + video.m4s / audio.m4s）或用户指定的 SAF 目录。 */
object LocalCacheScanner {
    private val videoNames = listOf("video.m4s", "video.blv", "video.mp4", "video.flv", "video.mkv", "0.blv", "0.m4s", "0.mp4", "0.flv")
    private val audioNames = listOf("audio.m4s", "audio.blv", "audio.m4a", "audio.aac", "audio.mp3", "audio.flac", "audio.flv", "1.blv", "1.m4s", "1.m4a", "1.aac")
    private val videoExts = setOf("m4s", "blv", "mp4", "flv", "mkv", "mov", "webm")
    private val audioExts = setOf("m4s", "blv", "m4a", "aac", "mp3", "flac", "ogg", "flv")

    data class EntryMeta(val title: String, val quality: String, val coverUrl: String, val durationMs: Int)

    suspend fun scan(context: Context, treeUri: Uri?): List<LocalCacheItem> = withContext(Dispatchers.IO) {
        val result = linkedMapOf<String, LocalCacheItem>()
        if (treeUri != null) {
            runCatching {
                val tree = DocumentFile.fromTreeUri(context, treeUri)
                if (tree != null) scanSaf(context, tree, 0, result)
            }.onFailure { Log.w("LocalCacheScanner", "saf scan: ${it.message}") }
        }
        val roots = mutableListOf<File>()
        roots.add(File(context.filesDir, "bili-cache"))
        context.getExternalFilesDir(null)?.let {
            roots.add(File(it, "bili-cache"))
            roots.add(File(it, "BiliCache"))
        }
        roots.add(File("/sdcard/Android/data/tv.danmaku.bili/download"))
        roots.add(File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), "bilibili"))
        for (root in roots) {
            Log.i("LocalCacheScanner", "root ${root.absolutePath} exists=${root.exists()} canRead=${root.canRead()}")
            if (!root.exists() || !root.canRead()) continue
            runCatching { scanDir(root, 0, result) }.onFailure { Log.w("LocalCacheScanner", "scan ${root.path}: ${it.message}") }
        }
        Log.i("LocalCacheScanner", "scan done items=${result.size}")
        result.values.sortedByDescending { it.title }
    }

    private fun scanSaf(context: Context, dir: DocumentFile, depth: Int, out: MutableMap<String, LocalCacheItem>) {
        if (depth > 6) return
        val children = runCatching { dir.listFiles().toList() }.getOrNull() ?: return
        val entry = children.firstOrNull { it.isFile && it.name.equals("entry.json", ignoreCase = true) }
        val video = pick(children, videoNames, videoExts, "video")
        val audio = pick(children, audioNames, audioExts, "audio")
        if (video != null && (entry != null || audio != null)) {
            val meta = parseEntry(context) {
                entry?.let { runCatching { context.contentResolver.openInputStream(it.uri)?.bufferedReader()?.use { r -> r.readText() } }.getOrNull() }
            }
            val title = meta?.title?.takeIf { it.isNotBlank() } ?: dir.name?.takeIf { it.isNotBlank() } ?: "本地缓存视频"
            val size = (video.length().coerceAtLeast(0)) + (audio?.length()?.coerceAtLeast(0) ?: 0)
            val item = LocalCacheItem(
                id = "saf:${video.uri}",
                title = title, quality = meta?.quality.orEmpty(), coverUrl = meta?.coverUrl.orEmpty(),
                videoUri = video.uri.toString(), audioUri = audio?.uri?.toString().orEmpty(),
                videoName = video.name.orEmpty(), audioName = audio?.name.orEmpty(),
                totalBytes = size, durationMs = meta?.durationMs ?: 0,
                sourceDir = dir.uri.toString(), fromSaf = true,
            )
            out[item.id] = item
            return
        }
        for (child in children) {
            if (!child.isDirectory) continue
            val name = child.name.orEmpty()
            if (name.startsWith(".")) continue
            runCatching { scanSaf(context, child, depth + 1, out) }
        }
    }

    private fun scanDir(dir: File, depth: Int, out: MutableMap<String, LocalCacheItem>) {
        if (depth > 6) return
        val files = runCatching { dir.listFiles()?.toList() }.getOrNull() ?: return
        val entry = files.firstOrNull { it.isFile && it.name.equals("entry.json", ignoreCase = true) }
        val video = pickFiles(files, videoNames, videoExts, "video")
        val audio = pickFiles(files, audioNames, audioExts, "audio")
        if (video != null && (entry != null || audio != null)) {
            val meta = parseEntry(null) { entry?.let { runCatching { it.readText() }.getOrNull() } }
            val title = meta?.title?.takeIf { it.isNotBlank() } ?: dir.name.takeIf { it.isNotBlank() } ?: "本地缓存视频"
            val size = video.length().coerceAtLeast(0) + (audio?.length()?.coerceAtLeast(0) ?: 0)
            val item = LocalCacheItem(
                id = "file:${video.absolutePath}",
                title = title, quality = meta?.quality.orEmpty(), coverUrl = meta?.coverUrl.orEmpty(),
                videoUri = video.absolutePath, audioUri = audio?.absolutePath.orEmpty(),
                videoName = video.name, audioName = audio?.name.orEmpty(),
                totalBytes = size, durationMs = meta?.durationMs ?: 0,
                sourceDir = dir.absolutePath, fromSaf = false,
            )
            out[item.id] = item
            return
        }
        for (child in files) {
            if (!child.isDirectory) continue
            if (child.name.startsWith(".")) continue
            runCatching { scanDir(child, depth + 1, out) }
        }
    }

    private fun pick(files: List<DocumentFile>, priority: List<String>, exts: Set<String>, keyword: String): DocumentFile? {
        for (name in priority) files.firstOrNull { it.isFile && it.name.equals(name, ignoreCase = true) }?.let { return it }
        return files.firstOrNull { f ->
            if (!f.isFile) return@firstOrNull false
            val n = f.name.orEmpty().lowercase()
            n.contains(keyword) && !n.contains(if (keyword == "video") "audio" else "video") && n.substringAfterLast('.', "") in exts
        }
    }

    private fun pickFiles(files: List<File>, priority: List<String>, exts: Set<String>, keyword: String): File? {
        for (name in priority) files.firstOrNull { it.isFile && it.name.equals(name, ignoreCase = true) }?.let { return it }
        return files.firstOrNull { f ->
            if (!f.isFile) return@firstOrNull false
            val n = f.name.lowercase()
            n.contains(keyword) && !n.contains(if (keyword == "video") "audio" else "video") && n.substringAfterLast('.', "") in exts
        }
    }

    fun parseEntry(context: Context?, reader: () -> String?): EntryMeta? {
        val text = reader() ?: return null
        return runCatching {
            val root = JSONObject(text)
            val downloadTitle = root.optString("download_title")
            val downloadSubtitle = root.optString("download_subtitle")
            val rawTitle = root.optString("title")
            val page = root.optJSONObject("page_data")
            val part = page?.optString("part").orEmpty()
            val pageDuration = page?.optLong("duration", 0) ?: 0L
            val title = when {
                downloadTitle.isNotBlank() -> {
                    if (downloadSubtitle.isNotBlank() && downloadSubtitle != downloadTitle && !downloadTitle.contains(downloadSubtitle))
                        "$downloadTitle - $downloadSubtitle" else downloadTitle
                }
                rawTitle.isNotBlank() -> {
                    if (part.isNotBlank() && part != rawTitle && !rawTitle.contains(part)) "$rawTitle - $part" else rawTitle
                }
                part.isNotBlank() -> part
                else -> ""
            }
            val typeTag = root.optString("type_tag")
            var quality = when {
                typeTag.toIntOrNull() != null && (typeTag.toIntOrNull() ?: 0) > 0 -> BiliApi.shortQuality(typeTag.toInt())
                typeTag.isNotBlank() -> typeTag
                else -> ""
            }
            if (quality.isBlank()) {
                val pref = root.optInt("prefered_quality", root.optInt("preferred_quality", 0))
                if (pref > 0) quality = BiliApi.shortQuality(pref)
            }
            var cover = root.optString("cover").ifBlank { root.optString("user_cover") }
            if (cover.startsWith("//")) cover = "https:$cover"
            val durationMs = ((if (pageDuration > 0) pageDuration else root.optLong("duration", 0)) * 1000L).coerceAtMost(Int.MAX_VALUE.toLong()).toInt()
            EntryMeta(title.trim(), quality, cover, durationMs)
        }.getOrNull()
    }
}

/** 把本地 B 站缓存无损封装为可播放的 MP4 / MKV，并保存到应用的下载目录。 */
object LocalCacheMerger {
    suspend fun merge(
        context: Context,
        item: LocalCacheItem,
        outputStore: OutputStore,
        onProgress: (Float) -> Unit = {},
    ): String = withContext(Dispatchers.IO) {
        if (item.videoUri.isBlank()) throw IllegalStateException("缓存目录里没有找到视频轨文件。")
        val work = File(context.cacheDir, "localmux/${System.nanoTime()}")
        work.mkdirs()
        try {
            val videoPath = materialize(context, item.videoUri, File(work, "video.src"))
            val audioPath = if (item.hasAudio) materialize(context, item.audioUri, File(work, "audio.src")) else null
            val ext = if (item.audioUri.endsWith(".flac", true)) ".mkv" else ".mp4"
            val out = File(work, "output$ext")
            val args = mutableListOf("-y", "-hide_banner", "-loglevel", "error", "-i", videoPath)
            if (audioPath != null) args.addAll(listOf("-i", audioPath))
            args.addAll(listOf("-map", "0:v:0"))
            if (audioPath != null) args.addAll(listOf("-map", "1:a:0"))
            args.addAll(listOf("-c", "copy", "-map_metadata", "-1"))
            if (ext == ".mp4") args.addAll(listOf("-movflags", "+faststart"))
            args.add(out.absolutePath)
            val progressFile = File(work, "progress.txt")
            runFfmpeg(args, progressFile, item.durationMs, onProgress)
            if (!out.exists() || out.length() <= 0L) throw java.io.IOException("FFmpeg 没有生成有效的输出文件。")
            var stem = FileRules.sanitize(item.title, 120)
            if (!stem.contains("本地合成")) stem += " [本地合成]"
            val name = stem + ext
            val saved = outputStore.save(out, name, if (ext == ".mkv") "video/x-matroska" else "video/mp4")
            onProgress(1f)
            Log.i("LocalCacheMerger", "merged: $name")
            saved
        } finally {
            runCatching { work.deleteRecursively() }
        }
    }

    private fun materialize(context: Context, uriOrPath: String, target: File): String {
        if (!uriOrPath.startsWith("content://")) {
            val f = File(uriOrPath.removePrefix("file://"))
            if (!f.exists()) throw java.io.IOException("找不到缓存文件：${f.name}")
            return f.absolutePath
        }
        val uri = Uri.parse(uriOrPath)
        context.contentResolver.openInputStream(uri)?.use { input ->
            target.outputStream().use { out -> input.copyTo(out, 1024 * 1024) }
        } ?: throw java.io.IOException("无法读取缓存文件（授权可能已失效）。")
        return target.absolutePath
    }

    private suspend fun runFfmpeg(args: List<String>, progressFile: File, durationMs: Int, onProgress: (Float) -> Unit) = coroutineScope {
        runCatching { progressFile.delete() }
        val full = args.toMutableList()
        full.addAll(1, listOf("-progress", progressFile.absolutePath, "-nostats"))
        val poller = launch {
            while (isActive) {
                delay(160)
                val p = readProgress(progressFile, durationMs)
                if (p >= 0f) onProgress(p)
            }
        }
        try {
            val session = FFmpegKit.executeWithArguments(full.toTypedArray())
            if (!ReturnCode.isSuccess(session.returnCode)) {
                val err = session.output.orEmpty().takeLast(600)
                throw java.io.IOException("FFmpeg 合成失败：$err")
            }
            onProgress(1f)
        } finally {
            poller.cancel()
            runCatching { progressFile.delete() }
        }
    }

    private fun readProgress(file: File, durationMs: Int): Float {
        val text = runCatching { if (file.exists()) file.readText() else "" }.getOrDefault("")
        if (text.isBlank()) return -1f
        if (text.contains("progress=end")) return 1f
        var us = -1L
        for (raw in text.lineSequence()) {
            val line = raw.trim()
            if (line.startsWith("out_time_us=")) line.removePrefix("out_time_us=").toLongOrNull()?.let { us = it }
            else if (line.startsWith("out_time_ms=")) line.removePrefix("out_time_ms=").toLongOrNull()?.let { us = it }
        }
        if (us < 0) return -1f
        if (durationMs <= 50) return 0f
        return (us / 1_000_000.0 / (durationMs / 1000.0)).toFloat().coerceIn(0f, 0.999f)
    }
}
