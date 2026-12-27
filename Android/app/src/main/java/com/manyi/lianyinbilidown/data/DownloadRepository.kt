package com.manyi.lianyinbilidown.data

import android.content.Context
import android.util.Log
import com.arthenica.ffmpegkit.FFmpegKit
import com.arthenica.ffmpegkit.ReturnCode
import com.manyi.lianyinbilidown.model.*
import com.manyi.lianyinbilidown.net.ApiException
import com.manyi.lianyinbilidown.net.BiliApi
import com.manyi.lianyinbilidown.net.Http
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import java.io.File
import java.io.FileOutputStream
import java.io.InputStream
import java.net.HttpURLConnection
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong
import kotlin.coroutines.coroutineContext
import kotlin.math.ceil

class DownloadRepository(
    private val context: Context,
    private val api: BiliApi,
    private val settings: SettingsStore,
    private val cookies: CookieStore,
    private val outputStore: OutputStore,
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val _tasks = MutableStateFlow<List<DownloadTask>>(emptyList())
    val tasks: StateFlow<List<DownloadTask>> = _tasks.asStateFlow()
    private val jobs = ConcurrentHashMap<String, Job>()
    private val pauseFlags = ConcurrentHashMap<String, Boolean>()
    private val cancelFlags = ConcurrentHashMap<String, Boolean>()
    private val lock = Any()
    private var running = 0
    private val lastSample = ConcurrentHashMap<String, Pair<Long, Long>>()

    init {
        scope.launch {
            while (isActive) {
                delay(700)
                tickSpeeds()
            }
        }
    }

    fun addTasks(newTasks: List<DownloadTask>) {
        if (newTasks.isEmpty()) return
        _tasks.update { current -> current + newTasks }
        startService()
        pump()
    }

    fun pause(id: String) {
        val task = task(id) ?: return
        if (task.status == TaskStatus.QUEUED) {
            updateTask(id) { it.copy(status = TaskStatus.PAUSED, stage = "已暂停", speed = 0.0) }
            return
        }
        if (task.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING)) {
            pauseFlags[id] = true
            updateTask(id) { it.copy(status = TaskStatus.PAUSED, stage = "已暂停", speed = 0.0) }
            jobs[id]?.cancel()
        }
    }

    fun resume(id: String) {
        val task = task(id) ?: return
        if (task.status != TaskStatus.PAUSED) return
        pauseFlags.remove(id)
        cancelFlags.remove(id)
        updateTask(id) { it.copy(status = TaskStatus.QUEUED, stage = "排队中", error = "", mergeProgress = 0f) }
        startService()
        pump()
    }

    fun retry(id: String) {
        val task = task(id) ?: return
        if (task.status !in setOf(TaskStatus.FAILED, TaskStatus.CANCELED)) return
        pauseFlags.remove(id)
        cancelFlags.remove(id)
        updateTask(id) { it.copy(status = TaskStatus.QUEUED, stage = "排队中", error = "", outputPath = "", mergeProgress = 0f) }
        startService()
        pump()
    }

    fun cancel(id: String) {
        val task = task(id) ?: return
        cancelFlags[id] = true
        if (task.status == TaskStatus.QUEUED || task.status == TaskStatus.PAUSED || task.status == TaskStatus.FAILED) {
            updateTask(id) { it.copy(status = TaskStatus.CANCELED, stage = "已取消", speed = 0.0) }
            tempDir(id).deleteRecursively()
            return
        }
        jobs[id]?.cancel()
    }

    fun remove(id: String) {
        val task = task(id) ?: return
        if (task.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING)) return
        _tasks.update { it.filterNot { t -> t.id == id } }
        tempDir(id).deleteRecursively()
    }

    fun pauseAll() { _tasks.value.forEach { if (it.status in setOf(TaskStatus.QUEUED, TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING)) pause(it.id) } }
    fun resumeAll() { _tasks.value.forEach { if (it.status == TaskStatus.PAUSED) resume(it.id) } }
    fun clearFinished() {
        val removed = _tasks.value.filter { it.status in setOf(TaskStatus.COMPLETED, TaskStatus.CANCELED) }
        _tasks.update { list -> list.filterNot { it.status in setOf(TaskStatus.COMPLETED, TaskStatus.CANCELED) } }
        removed.forEach { tempDir(it.id).deleteRecursively() }
    }

    fun onConcurrencyChanged() = pump()

    fun activeCount(): Int = _tasks.value.count { it.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING) }

    private fun task(id: String): DownloadTask? = _tasks.value.firstOrNull { it.id == id }

    private fun updateTask(id: String, transform: (DownloadTask) -> DownloadTask) {
        _tasks.update { list -> list.map { if (it.id == id) transform(it) else it } }
    }

    private fun addProgress(id: String, delta: Long) {
        if (delta <= 0) return
        _tasks.update { list -> list.map { if (it.id == id) it.copy(downloaded = it.downloaded + delta) else it } }
    }

    private fun pump() {
        synchronized(lock) {
            val max = settings.maxConcurrent
            while (running < max) {
                val next = _tasks.value.firstOrNull { it.status == TaskStatus.QUEUED } ?: break
                updateTask(next.id) { it.copy(status = TaskStatus.RESOLVING, stage = "正在获取最新下载地址…", error = "") }
                running++
                val job = scope.launch { runTask(next.id) }
                jobs[next.id] = job
            }
        }
    }

    private fun startService() {
        runCatching { DownloadService.start(context) }
            .onFailure { Log.w("DownloadRepository", "service start: ${it.message}") }
    }

    private fun tempDir(id: String): File = File(context.cacheDir, "downloads/$id")

    private suspend fun runTask(id: String) {
        val startTask = task(id) ?: return
        var resumed = false
        var lastMergeBucket = -1
        try {
            val plan = resolvePlan(startTask)
            coroutineContext.ensureActive()
            if (pauseFlags[id] == true || cancelFlags[id] == true) throw CancellationException()
            resumed = true
            updateTask(id) {
                it.copy(
                    status = TaskStatus.DOWNLOADING,
                    stage = "正在下载" + if (plan.audioOnly) "音频" else "视频",
                    qualitySummary = plan.qualitySummary,
                    isPreview = plan.isPreview,
                    total = 0,
                    mergeProgress = 0f,
                )
            }
            val dir = tempDir(id)
            dir.mkdirs()
            val keyFile = File(dir, "format.key")
            val key = plan.formatKey()
            if (!keyFile.exists() || keyFile.readText() != key) {
                dir.listFiles()?.forEach { f -> if (f.isFile) f.delete() }
                keyFile.writeText(key)
            }
            val streams = buildStreams(plan, dir)
            downloadStreams(id, streams, dir)
            coroutineContext.ensureActive()
            updateTask(id) { it.copy(status = TaskStatus.MERGING, stage = "FFmpeg 无损封装中…", speed = 0.0, mergeProgress = 0f) }
            val durationMs = when {
                startTask.episode.durationMs > 0 -> startTask.episode.durationMs
                plan.directParts.isNotEmpty() -> plan.directParts.sumOf { it.lengthMs }.toInt()
                else -> startTask.media.durationMs
            }
            val muxed = mux(plan, dir, durationMs) { p ->
                val v = p.coerceIn(0f, 1f)
                val bucket = (v * 10).toInt()
                if (bucket > lastMergeBucket) {
                    lastMergeBucket = bucket
                    Log.i("DownloadRepository", "merge progress ${(v * 100).toInt()}%")
                }
                updateTask(id) {
                    it.copy(
                        mergeProgress = v,
                        stage = "FFmpeg 无损封装中… ${(v * 100).toInt()}%",
                    )
                }
            }
            coroutineContext.ensureActive()
            if (pauseFlags[id] == true || cancelFlags[id] == true) throw CancellationException()
            val name = plan.outputStem + muxed.extension
            val saved = outputStore.save(muxed.file, name, muxed.mime)
            updateTask(id) {
                it.copy(
                    status = TaskStatus.COMPLETED,
                    stage = "已完成",
                    outputPath = saved,
                    downloaded = if (it.total > 0) it.total else it.downloaded,
                    speed = 0.0,
                    mergeProgress = 1f,
                    error = "",
                )
            }
            runCatching { dir.deleteRecursively() }
            Log.i("DownloadRepository", "completed: $name")
        } catch (e: CancellationException) {
            if (cancelFlags[id] == true) {
                updateTask(id) { it.copy(status = TaskStatus.CANCELED, stage = "已取消", speed = 0.0) }
                runCatching { tempDir(id).deleteRecursively() }
            } else {
                updateTask(id) {
                    it.copy(status = TaskStatus.PAUSED, stage = "已暂停", speed = 0.0,
                        error = if (resumed) "" else it.error)
                }
            }
        } catch (e: Exception) {
            Log.e("DownloadRepository", "task failed", e)
            updateTask(id) {
                it.copy(status = TaskStatus.FAILED, stage = "下载失败", speed = 0.0,
                    error = e.message ?: "未知错误")
            }
        } finally {
            cancelFlags.remove(id)
            pauseFlags.remove(id)
            jobs.remove(id)
            lastSample.remove(id)
            synchronized(lock) { running = (running - 1).coerceAtLeast(0) }
            pump()
        }
    }

    private suspend fun resolvePlan(task: DownloadTask): ResolvedPlan {
        val play = api.getPlayInfo(task.media, task.episode)
        val video = if (!task.audioOnly) play.findVideo(task.qualityId, task.codecPref)
            ?: play.bestVideo(task.codecPref) else null
        val audio = if (play.hasDash) play.findAudio(task.audioId) else null
        if (play.hasDash && video == null && !task.audioOnly)
            throw ApiException("当前账号没有返回可用的视频轨道。")
        if (play.hasDash && task.audioOnly && audio == null)
            throw ApiException("当前内容没有可单独提取的音轨。")
        val direct = if (!play.hasDash) play.directParts else emptyList()
        if (!play.hasDash && direct.isEmpty())
            throw ApiException("没有解析到可用的视频流，可能受账号权益或版权限制。")
        val summary = when {
            !play.hasDash -> "MP4 源文件"
            task.audioOnly -> audio?.shortName ?: "音频"
            else -> {
                val v = video?.shortName ?: "原画"
                if (audio != null && (audio.isFlac || audio.isDolby)) "$v + ${audio.shortName}" else v
            }
        }
        val partial = ResolvedPlan(
            media = task.media, episode = task.episode, play = play,
            video = video, audio = audio, directParts = direct,
            audioOnly = task.audioOnly, isPreview = play.isPreview,
            qualitySummary = summary, notice = play.notice, outputStem = "",
        )
        return partial.copy(outputStem = FileRules.buildStem(settings.fileNameTemplate, task.media, task.episode, partial))
    }

    private data class StreamSpec(
        val name: String,
        val label: String,
        val url: String,
        val backups: List<String>,
        val finalFile: File,
        val size: Long = 0,
        val supportsRange: Boolean = false,
        val activeUrl: String = "",
    )

    private fun buildStreams(plan: ResolvedPlan, dir: File): List<StreamSpec> {
        if (plan.kind == PlanKind.DIRECT) {
            return plan.directParts.mapIndexed { i, p ->
                StreamSpec(
                    name = "direct_$i.bin",
                    label = if (plan.directParts.size > 1) "视频文件 ${i + 1}/${plan.directParts.size}" else "视频文件",
                    url = p.url, backups = p.backups, finalFile = File(dir, "direct_$i.bin"),
                )
            }
        }
        if (plan.audioOnly) {
            val a = plan.audio ?: throw ApiException("没有可用音频。")
            return listOf(StreamSpec("audio.m4s", "音频轨", a.url, a.backups, File(dir, "audio.m4s")))
        }
        val list = mutableListOf<StreamSpec>()
        val v = plan.video ?: throw ApiException("没有可用视频。")
        list.add(StreamSpec("video.m4s", "视频轨", v.url, v.backups, File(dir, "video.m4s")))
        plan.audio?.let { a -> list.add(StreamSpec("audio.m4s", "音频轨", a.url, a.backups, File(dir, "audio.m4s"))) }
        return list
    }

    private data class Probed(val url: String, val size: Long, val supportsRange: Boolean)

    private fun probe(spec: StreamSpec): Probed {
        var last: Exception? = null
        for (url in listOf(spec.url) + spec.backups) {
            for (attempt in 0..1) {
                var conn: HttpURLConnection? = null
                try {
                    conn = Http.open(url, settings, cookies.cookieHeader)
                    conn.setRequestProperty("Range", "bytes=0-0")
                    val code = conn.responseCode
                    if (code == 206) {
                        val range = conn.getHeaderField("Content-Range").orEmpty()
                        val total = range.substringAfterLast('/', "0").toLongOrNull() ?: 0
                        if (total > 0) return Probed(url, total, true)
                    } else if (code == 200) {
                        val length = conn.contentLengthLong
                        return Probed(url, if (length > 0) length else 0, false)
                    }
                    throw IllegalStateException("HTTP $code")
                } catch (e: Exception) {
                    last = e
                    if (attempt == 0) Thread.sleep(300)
                } finally { conn?.disconnect() }
            }
        }
        throw java.io.IOException("无法连接下载服务器${last?.message?.let { "（$it）" } ?: ""}")
    }

    private suspend fun downloadStreams(taskId: String, specs: List<StreamSpec>, dir: File) {
        val probed = ArrayList<StreamSpec>()
        var total = 0L
        for (spec in specs) {
            val p = probe(spec)
            val size = p.size
            val updated = spec.copy(url = p.url, activeUrl = p.url, size = size, supportsRange = p.supportsRange)
            probed.add(updated)
            total += size
        }
        updateTask(taskId) { it.copy(total = total) }
        var initial = 0L
        val segments = probed.map { spec ->
            val count = if (spec.supportsRange && spec.size > 0) {
                ceil(spec.size / (1024.0 * 1024.0)).toInt().coerceIn(1, settings.segments)
            } else 1
            val segSize = if (count > 0) ceil(spec.size.toDouble() / count).toLong() else 0
            val segs = (0 until count).map { i ->
                val start = i * segSize
                val end = if (spec.size > 0) minOf(spec.size - 1, start + segSize - 1) else -1L
                val part = File(dir, "${spec.name}.part$i")
                if (part.exists()) {
                    initial += if (spec.supportsRange && end >= 0) minOf(part.length(), end - start + 1) else part.length()
                }
                Segment(i, start, end, part)
            }
            Triple(spec, count, segs)
        }
        updateTask(taskId) { it.copy(downloaded = initial) }
        for ((spec, _, segmentsList) in segments) {
            if (spec.finalFile.exists() && spec.size > 0 && spec.finalFile.length() == spec.size) continue
            downloadOne(taskId, spec, segmentsList)
            mergeParts(spec, segmentsList)
        }
    }

    private data class Segment(val index: Int, val start: Long, val end: Long, val part: File)

    private suspend fun downloadOne(taskId: String, spec: StreamSpec, segments: List<Segment>) = coroutineScope {
        segments.map { seg ->
            async(Dispatchers.IO) { downloadSegment(taskId, spec, seg) }
        }.awaitAll()
    }

    private suspend fun downloadSegment(taskId: String, spec: StreamSpec, seg: Segment) {
        val expected = if (spec.supportsRange && seg.end >= 0) seg.end - seg.start + 1 else spec.size
        var attempt = 0
        while (true) {
            coroutineContext.ensureActive()
            var existing = if (seg.part.exists()) seg.part.length() else 0
            if (expected > 0 && existing >= expected) return
            var conn: HttpURLConnection? = null
            try {
                val url = if (attempt == 0 || spec.backups.isEmpty()) spec.activeUrl
                else spec.backups[(attempt - 1) % spec.backups.size]
                conn = Http.open(url, settings, cookies.cookieHeader)
                if (spec.supportsRange && seg.end >= 0) {
                    conn.setRequestProperty("Range", "bytes=${seg.start + existing}-${seg.end}")
                }
                val code = conn.responseCode
                if (code != 200 && code != 206) throw java.io.IOException("HTTP $code")
                val input = Http.readStream(conn)
                FileOutputStream(seg.part, true).use { out ->
                    val buf = ByteArray(128 * 1024)
                    var written = existing
                    var pending = 0L
                    while (true) {
                        coroutineContext.ensureActive()
                        val n = input.read(buf)
                        if (n <= 0) break
                        out.write(buf, 0, n)
                        written += n
                        pending += n
                        if (pending >= 256 * 1024) {
                            addProgress(taskId, pending)
                            pending = 0
                        }
                        if (expected > 0 && written >= expected) break
                    }
                    if (pending > 0) addProgress(taskId, pending)
                }
                input.close()
                if (expected > 0 && seg.part.length() < expected) {
                    throw java.io.IOException("分段不完整 ${seg.part.length()}/$expected")
                }
                return
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                attempt++
                if (attempt >= 4) throw java.io.IOException("下载${spec.label}失败：${e.message}")
                Thread.sleep(350L * attempt)
            } finally { conn?.disconnect() }
        }
    }

    private fun mergeParts(spec: StreamSpec, segments: List<Segment>) {
        if (spec.size > 0 && spec.finalFile.exists() && spec.finalFile.length() == spec.size) return
        val tmp = File(spec.finalFile.parentFile, spec.finalFile.name + ".joining")
        FileOutputStream(tmp).use { out ->
            segments.forEach { seg ->
                if (!seg.part.exists()) throw java.io.IOException("分段文件缺失：${seg.part.name}")
                seg.part.inputStream().use { it.copyTo(out, 1024 * 1024) }
            }
        }
        if (spec.size > 0 && tmp.length() != spec.size) {
            tmp.delete()
            throw java.io.IOException("${spec.label}大小校验失败（${tmp.length()} / ${spec.size}）")
        }
        tmp.renameTo(spec.finalFile)
        segments.forEach { it.part.delete() }
    }

    private data class MuxResult(val file: File, val extension: String, val mime: String)

    private suspend fun mux(plan: ResolvedPlan, dir: File, durationMs: Int, onProgress: (Float) -> Unit): MuxResult {
        val progressFile = File(dir, "ffmpeg-progress.txt")
        if (plan.kind == PlanKind.DIRECT) {
            val first = File(dir, "direct_0.bin")
            if (!first.exists()) throw ApiException("临时视频文件不存在。")
            val source = if (plan.directParts.size > 1) {
                val list = File(dir, "concat.txt")
                list.writeText(plan.directParts.indices.joinToString("\n") { "file '${File(dir, "direct_$it.bin").absolutePath.replace("'", "'\\''")}'" })
                val joined = File(dir, "joined.mp4")
                val multi = plan.audioOnly
                runFfmpegSuspend(listOf("-y", "-hide_banner", "-loglevel", "error", "-f", "concat", "-safe", "0",
                    "-i", list.absolutePath, "-c", "copy", joined.absolutePath), progressFile, durationMs) { p ->
                    onProgress(if (multi) p * 0.65f else p)
                }
                joined
            } else first
            if (!plan.audioOnly) {
                onProgress(1f)
                val ext = if (plan.play.formatKind == "flv" && plan.directParts.size == 1) ".flv" else ".mp4"
                return MuxResult(source, ext, if (ext == ".flv") "video/x-flv" else "video/mp4")
            }
            val out = File(dir, "audio.m4a")
            val base = if (plan.directParts.size > 1) 0.65f else 0f
            val scale = if (plan.directParts.size > 1) 0.35f else 1f
            runFfmpegSuspend(listOf("-y", "-hide_banner", "-loglevel", "error", "-i", source.absolutePath,
                "-vn", "-map", "0:a:0", "-c:a", "copy", "-movflags", "+faststart", out.absolutePath), progressFile, durationMs) { p ->
                onProgress(base + p * scale)
            }
            return MuxResult(out, ".m4a", "audio/mp4")
        }
        if (plan.audioOnly) {
            val a = plan.audio ?: throw ApiException("没有可用音频。")
            val ext = when {
                a.isFlac -> ".flac"
                a.isDolby || a.codecs.startsWith("ec-3", true) || a.codecs.startsWith("ac-3", true) -> ".mka"
                else -> ".m4a"
            }
            val out = File(dir, "audio$ext")
            val args = mutableListOf("-y", "-hide_banner", "-loglevel", "error",
                "-i", File(dir, "audio.m4s").absolutePath, "-vn", "-map", "0:a:0", "-c:a", "copy")
            if (ext == ".m4a") args.addAll(listOf("-movflags", "+faststart"))
            args.add(out.absolutePath)
            runFfmpegSuspend(args, progressFile, durationMs, onProgress)
            return MuxResult(out, ext, when (ext) { ".flac" -> "audio/flac"; ".mka" -> "audio/x-matroska"; else -> "audio/mp4" })
        }
        val video = File(dir, "video.m4s")
        if (!video.exists()) throw ApiException("临时视频文件不存在。")
        val audio = File(dir, "audio.m4s")
        val hasAudio = plan.audio != null && audio.exists()
        val ext = if (hasAudio && plan.audio?.isFlac == true) ".mkv" else ".mp4"
        val out = File(dir, "output$ext")
        val args = mutableListOf("-y", "-hide_banner", "-loglevel", "error", "-i", video.absolutePath)
        if (hasAudio) args.addAll(listOf("-i", audio.absolutePath))
        args.addAll(listOf("-map", "0:v:0"))
        if (hasAudio) args.addAll(listOf("-map", "1:a:0"))
        args.addAll(listOf("-c", "copy", "-map_metadata", "-1"))
        if (ext == ".mp4") args.addAll(listOf("-movflags", "+faststart"))
        args.add(out.absolutePath)
        runFfmpegSuspend(args, progressFile, durationMs, onProgress)
        return MuxResult(out, ext, if (ext == ".mkv") "video/x-matroska" else "video/mp4")
    }

    private suspend fun runFfmpegSuspend(args: List<String>, progressFile: File, durationMs: Int, onProgress: (Float) -> Unit) = coroutineScope {
        runCatching { progressFile.delete() }
        val full = args.toMutableList()
        full.addAll(1, listOf("-progress", progressFile.absolutePath, "-nostats"))
        val poller = launch {
            while (isActive) {
                delay(160)
                val p = readFfmpegProgress(progressFile, durationMs)
                if (p >= 0f) onProgress(p)
            }
        }
        try {
            val session = withContext(Dispatchers.IO) { FFmpegKit.executeWithArguments(full.toTypedArray()) }
            val finalP = readFfmpegProgress(progressFile, durationMs)
            if (finalP >= 0f) onProgress(if (finalP > 0.999f) 1f else finalP)
            if (!ReturnCode.isSuccess(session.returnCode)) {
                val err = session.output.orEmpty().takeLast(600)
                throw java.io.IOException("FFmpeg 封装失败：$err")
            }
            onProgress(1f)
        } finally {
            poller.cancel()
            runCatching { progressFile.delete() }
        }
    }

    private fun readFfmpegProgress(file: File, durationMs: Int): Float {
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
        val seconds = us / 1_000_000.0
        return (seconds / (durationMs / 1000.0)).toFloat().coerceIn(0f, 0.999f)
    }

    private fun tickSpeeds() {
        val now = System.currentTimeMillis()
        _tasks.value.filter { it.status == TaskStatus.DOWNLOADING }.forEach { task ->
            val last = lastSample[task.id]
            if (last != null) {
                val sec = (now - last.second) / 1000.0
                val delta = task.downloaded - last.first
                if (sec > 0.2) {
                    val speed = (delta / sec).coerceAtLeast(0.0)
                    if (speed > 0.0) Log.i("DownloadRepository", "speed ${speed.toLong()} B/s downloaded=${task.downloaded}")
                    updateTask(task.id) { it.copy(speed = speed) }
                }
            }
            lastSample[task.id] = task.downloaded to now
        }
    }

    fun shutdown() {
        _tasks.value.forEach { if (it.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING)) pause(it.id) }
        scope.cancel()
    }
}
