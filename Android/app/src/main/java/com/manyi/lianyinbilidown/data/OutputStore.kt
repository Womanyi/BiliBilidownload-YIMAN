package com.manyi.lianyinbilidown.data

import android.content.Context
import android.content.ContentValues
import android.content.ContentUris
import android.database.Cursor
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.DocumentsContract
import androidx.documentfile.provider.DocumentFile
import com.manyi.lianyinbilidown.model.Episode
import com.manyi.lianyinbilidown.model.MediaInfo
import com.manyi.lianyinbilidown.model.MediaKind
import java.io.File

data class OutputFile(
    val name: String,
    val uri: String,
    val size: Long,
    val modified: Long,
    val mime: String,
)

class OutputStore(private val context: Context, private val settings: SettingsStore) {
    val defaultDir: File
        get() {
            val base = context.getExternalFilesDir(Environment.DIRECTORY_MOVIES) ?: context.filesDir
            return File(base, "LianyinBiliDown").apply { mkdirs() }
        }

    fun targetLabel(): String {
        val tree = settings.downloadTree()
        return when {
            tree != null -> settings.customDownloadLabel ?: "已选择的文件夹"
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q -> "公共媒体库 LianyinBiliDown（视频 Movies / 音频 Music / 图片 Pictures / 其他 Download）"
            else -> defaultDir.absolutePath
        }
    }

    /**
     * 把完成后的临时文件保存到用户选择目录或默认 Movies/LianyinBiliDown。
     * 返回可展示的路径/URI；最终文件名自动避免覆盖。
     */
    fun save(temp: File, desiredName: String, mime: String = "application/octet-stream"): String {
        val treeUri = settings.downloadTree()
        return if (treeUri != null) {
            val tree = DocumentFile.fromTreeUri(context, treeUri)
                ?: throw IllegalStateException("下载目录授权已失效，请在设置中重新选择。")
            var name = desiredName
            var file = tree.findFile(name)
            var i = 2
            while (file != null) {
                name = File(desiredName).nameWithoutExtension + " ($i)." + File(desiredName).extension
                file = tree.findFile(name)
                i++
            }
            val doc = tree.createFile(mime, name) ?: throw IllegalStateException("无法在所选目录创建文件。")
            context.contentResolver.openOutputStream(doc.uri)?.use { out ->
                temp.inputStream().use { input -> input.copyTo(out) }
            } ?: throw IllegalStateException("无法写入所选目录。")
            doc.uri.toString()
        } else if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            saveToMediaStore(temp, desiredName, mime)
        } else {
            val dir = defaultDir
            var target = File(dir, desiredName)
            var i = 2
            while (target.exists()) {
                target = File(dir, File(desiredName).nameWithoutExtension + " ($i)." + File(desiredName).extension)
                i++
            }
            temp.copyTo(target, overwrite = false)
            target.absolutePath
        }
    }

    private fun saveToMediaStore(temp: File, desiredName: String, mime: String): String {
        val collection = when {
            mime.startsWith("video/") -> MediaStore.Video.Media.EXTERNAL_CONTENT_URI
            mime.startsWith("audio/") -> MediaStore.Audio.Media.EXTERNAL_CONTENT_URI
            mime.startsWith("image/") -> MediaStore.Images.Media.EXTERNAL_CONTENT_URI
            else -> MediaStore.Downloads.EXTERNAL_CONTENT_URI
        }
        val relative = when {
            mime.startsWith("video/") -> Environment.DIRECTORY_MOVIES + "/LianyinBiliDown"
            mime.startsWith("audio/") -> Environment.DIRECTORY_MUSIC + "/LianyinBiliDown"
            mime.startsWith("image/") -> Environment.DIRECTORY_PICTURES + "/LianyinBiliDown"
            else -> Environment.DIRECTORY_DOWNLOADS + "/LianyinBiliDown"
        }
        val values = ContentValues().apply {
            put(MediaStore.MediaColumns.DISPLAY_NAME, desiredName)
            put(MediaStore.MediaColumns.MIME_TYPE, mime)
            put(MediaStore.MediaColumns.RELATIVE_PATH, relative)
            put(MediaStore.MediaColumns.IS_PENDING, 1)
        }
        val uri = context.contentResolver.insert(collection, values)
            ?: throw IllegalStateException("无法在公共媒体库创建文件。")
        try {
            context.contentResolver.openOutputStream(uri)?.use { out ->
                temp.inputStream().use { input -> input.copyTo(out) }
            } ?: throw IllegalStateException("无法写入公共媒体库。")
            val done = ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }
            context.contentResolver.update(uri, done, null, null)
            return uri.toString()
        } catch (e: Exception) {
            runCatching { context.contentResolver.delete(uri, null, null) }
            throw e
        }
    }

    fun saveBytes(bytes: ByteArray, desiredName: String, mime: String = "application/octet-stream"): String {
        val tmp = File(context.cacheDir, "extra-${System.nanoTime()}-$desiredName")
        tmp.writeBytes(bytes)
        return try { save(tmp, desiredName, mime) } finally { tmp.delete() }
    }

    /** 列出当前下载目录中已完成的文件（SAF 目录 / Android 10+ 公共媒体库 / Android 7.1–9 应用目录）；任何异常都不会向外抛出。 */
    fun listFiles(): List<OutputFile> {
        val result = mutableListOf<OutputFile>()
        try {
            collectFiles(result)
        } catch (t: Throwable) {
            android.util.Log.w("OutputStore", "listFiles failed: ${t.javaClass.simpleName}: ${t.message}")
        }
        return try {
            result.sortedByDescending { it.modified }
        } catch (_: Throwable) {
            result
        }
    }

    private fun collectFiles(result: MutableList<OutputFile>) {
        val treeUri = try { settings.downloadTree() } catch (_: Throwable) { null }
        if (treeUri != null) {
            val tree = runCatching { DocumentFile.fromTreeUri(context, treeUri) }.getOrNull() ?: return
            runCatching {
                tree.listFiles().forEach { doc ->
                    if (doc.isFile) {
                        result.add(OutputFile(doc.name ?: "未命名", doc.uri.toString(), doc.length(), doc.lastModified(), doc.type ?: mimeForName(doc.name.orEmpty())))
                    }
                }
            }
            return
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            val dirs = listOf(
                Environment.DIRECTORY_MOVIES to MediaStore.Video.Media.EXTERNAL_CONTENT_URI,
                Environment.DIRECTORY_MUSIC to MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,
                Environment.DIRECTORY_PICTURES to MediaStore.Images.Media.EXTERNAL_CONTENT_URI,
                Environment.DIRECTORY_DOWNLOADS to MediaStore.Downloads.EXTERNAL_CONTENT_URI,
            )
            val projection = arrayOf(
                MediaStore.MediaColumns._ID, MediaStore.MediaColumns.DISPLAY_NAME,
                MediaStore.MediaColumns.SIZE, MediaStore.MediaColumns.DATE_MODIFIED,
                MediaStore.MediaColumns.MIME_TYPE,
            )
            for ((dir, collection) in dirs) {
                val relative = "$dir/LianyinBiliDown/"
                // 只按本应用的下载目录过滤：卸载重装后 owner_package_name 可能变为 NULL，仍应能看到历史文件。
                val selection = "${MediaStore.MediaColumns.RELATIVE_PATH} = ?"
                val args = arrayOf(relative)
                runCatching {
                    context.contentResolver.query(collection, projection, selection, args, "${MediaStore.MediaColumns.DATE_MODIFIED} DESC")?.use { c: Cursor ->
                        val idCol = c.getColumnIndexOrThrow(MediaStore.MediaColumns._ID)
                        val nameCol = c.getColumnIndexOrThrow(MediaStore.MediaColumns.DISPLAY_NAME)
                        val sizeCol = c.getColumnIndexOrThrow(MediaStore.MediaColumns.SIZE)
                        val dateCol = c.getColumnIndexOrThrow(MediaStore.MediaColumns.DATE_MODIFIED)
                        val mimeCol = c.getColumnIndexOrThrow(MediaStore.MediaColumns.MIME_TYPE)
                        while (c.moveToNext()) {
                            val id = c.getLong(idCol)
                            val name = c.getString(nameCol) ?: "未命名"
                            val mime = c.getString(mimeCol) ?: mimeForName(name)
                            result.add(OutputFile(name, ContentUris.withAppendedId(collection, id).toString(), c.getLong(sizeCol), c.getLong(dateCol) * 1000L, mime))
                        }
                        android.util.Log.i("OutputStore", "list $relative -> rows=${c.count}")
                    } ?: android.util.Log.w("OutputStore", "list $relative -> query returned null")
                }.onFailure { android.util.Log.w("OutputStore", "list $relative failed: ${it.javaClass.simpleName}: ${it.message}") }
            }
            if (result.isEmpty()) {
                // MediaStore 查询无结果时，再尝试直接读取公共 Movies 目录（旧文件 / 已授权读取权限时有效）。
                runCatching {
                    val dir = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_MOVIES), "LianyinBiliDown")
                    dir.listFiles()?.forEach { f ->
                        if (f.isFile) result.add(OutputFile(f.name, f.absolutePath, f.length(), f.lastModified(), mimeForName(f.name)))
                    }
                }
            }
            return
        }
        runCatching {
            defaultDir.listFiles()?.forEach { f ->
                if (f.isFile) result.add(OutputFile(f.name, f.absolutePath, f.length(), f.lastModified(), mimeForName(f.name)))
            }
        }
    }

    fun delete(uriOrPath: String): Boolean {
        return try {
            if (uriOrPath.startsWith("content://")) {
                context.contentResolver.delete(Uri.parse(uriOrPath), null, null) > 0
            } else {
                val f = File(uriOrPath)
                f.exists() && f.delete()
            }
        } catch (e: Exception) {
            false
        }
    }

    /** 返回系统文件管理器可打开的本应用下载目录文档 URI。 */
    fun defaultFolderDocumentUri(): Uri {
        val tree = settings.downloadTree()
        if (tree != null) {
            return runCatching {
                val docId = DocumentsContract.getTreeDocumentId(tree)
                DocumentsContract.buildDocumentUriUsingTree(tree, docId)
            }.getOrDefault(tree)
        }
        val relative = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            "primary:Movies/LianyinBiliDown"
        } else {
            "primary:Android/data/${context.packageName}/files/Movies/LianyinBiliDown"
        }
        return DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", relative)
    }

    fun defaultPublicFolderExists(): Boolean {
        if (settings.downloadTree() != null) return true
        val dir = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_MOVIES), "LianyinBiliDown")
        } else defaultDir
        return dir.exists()
    }

    fun mimeForName(name: String): String = when (name.substringAfterLast('.', "").lowercase()) {
        "mp4" -> "video/mp4"; "mkv" -> "video/x-matroska"; "flv" -> "video/x-flv"; "webm" -> "video/webm"
        "flac" -> "audio/flac"; "m4a" -> "audio/mp4"; "mka" -> "audio/x-matroska"; "mp3" -> "audio/mpeg"
        "jpg", "jpeg" -> "image/jpeg"; "png" -> "image/png"; "webp" -> "image/webp"
        "xml" -> "text/xml"; "txt" -> "text/plain"; else -> "application/octet-stream"
    }
}

object FileRules {
    private val invalid = "<>:\"/\\\\|?*".toSet() + ('\u0000'..'\u001f').toSet()

    fun sanitize(name: String, maxLength: Int = 140): String {
        val sb = StringBuilder()
        name.normalizeUnicode().forEach { c -> sb.append(if (c in invalid) '_' else c) }
        var s = sb.toString().replace(Regex("\\s+"), " ").trim().trimEnd('.', ' ')
        if (s.length > maxLength) s = s.take(maxLength).trimEnd('.', ' ')
        if (s.isEmpty()) s = "未命名"
        val base = s.substringBefore('.').uppercase()
        if (base in setOf("CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9")) s = "_$s"
        return s
    }

    fun String.normalizeUnicode(): String = java.text.Normalizer.normalize(this, java.text.Normalizer.Form.NFC)

    fun fullTitle(media: MediaInfo, ep: Episode): String {
        if (media.kind == MediaKind.PGC) {
            val parts = mutableListOf(media.title)
            if (ep.group.isNotBlank() && ep.group != "正片" && !media.title.contains(ep.group)) parts.add(ep.group)
            val t = ep.episodeTitle
            if (t != "正片" && !t.contains(media.title)) parts.add(t)
            else if (t == "正片" && !media.isMovie) parts.add(t)
            return parts.joinToString(" - ")
        }
        return if (media.episodes.size > 1) "${media.title} - ${ep.episodeTitle}" else media.title
    }

    fun buildStem(template: String, media: MediaInfo, ep: Episode, plan: ResolvedPlan): String {
        val quality = plan.qualitySummary + if (plan.isPreview) " 试看" else ""
        val full = fullTitle(media, ep)
        fun value(token: String): String = when (token.lowercase()) {
            "title" -> full
            "videotitle" -> media.title
            "episode" -> ep.episodeTitle
            "group" -> ep.group
            "page" -> "%02d".format(ep.page)
            "quality" -> quality
            "audio" -> plan.audio?.shortName ?: if (plan.audioOnly) plan.qualitySummary else ""
            "bvid" -> ep.bvid.ifBlank { media.bvid.ifBlank { "ep${ep.epId}" } }
            "author" -> media.ownerName
            else -> "{$token}"
        }
        val pattern = Regex("\\{([a-zA-Z]+)\\}")
        var stem = pattern.replace(template.ifBlank { "{title} [{quality}]" }) { value(it.groupValues[1]) }
        if (plan.isPreview && !stem.contains("试看")) stem += " [试看]"
        return sanitize(stem, 135)
    }
}
