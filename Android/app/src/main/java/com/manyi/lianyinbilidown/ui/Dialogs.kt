package com.manyi.lianyinbilidown.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.graphics.Color
import android.text.InputType
import android.view.Gravity
import android.view.ViewGroup
import android.widget.CheckBox
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import androidx.lifecycle.lifecycleScope
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.QueuePlanner
import com.manyi.lianyinbilidown.model.AudioFormat
import com.manyi.lianyinbilidown.model.Episode
import com.manyi.lianyinbilidown.model.MediaInfo
import com.manyi.lianyinbilidown.model.MediaKind
import com.manyi.lianyinbilidown.model.PlayInfo
import com.manyi.lianyinbilidown.model.VideoFormat
import kotlinx.coroutines.launch

object Dialogs {
    fun showBatch(owner: MainActivity) {
        val root = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(8), owner.dp(18), owner.dp(4))
        }
        val input = EditText(owner).apply {
            hint = "一行一个链接或分享文本，最多 100 条"
            minLines = 5
            maxLines = 8
            textSize = 13f
            setTextColor(owner.color(R.color.weilian_on_surface))
            setHintTextColor(owner.color(R.color.weilian_icon_muted))
            background = owner.roundedBg(owner.color(R.color.weilian_surface_variant), 12f, owner.color(R.color.weilian_outline))
            setPadding(owner.dp(12), owner.dp(10), owner.dp(12), owner.dp(10))
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
        }
        val allMain = CheckBox(owner).apply { text = "番剧 / 电影导入全部正片"; textSize = 12f }
        val audioOnly = CheckBox(owner).apply { text = "仅下载音频"; textSize = 12f }
        val status = owner.caption("等待开始…").apply { setPadding(0, owner.dp(6), 0, 0) }
        root.addView(input, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, owner.dp(150)))
        root.addView(allMain); root.addView(audioOnly); root.addView(status)
        val dialog = AlertDialog.Builder(owner)
            .setTitle("批量导入")
            .setView(ScrollView(owner).apply { addView(root) })
            .setNegativeButton("关闭", null)
            .setPositiveButton("开始导入", null)
            .create()
        dialog.setOnShowListener {
            val button = dialog.getButton(AlertDialog.BUTTON_POSITIVE)
            button.setOnClickListener {
                val lines = input.text.toString().split('\n', '\r')
                    .map { it.trim() }.filter { it.isNotEmpty() }.distinct().take(100)
                if (lines.isEmpty()) { status.text = "请先粘贴至少一个链接"; return@setOnClickListener }
                button.isEnabled = false
                dialog.getButton(AlertDialog.BUTTON_NEGATIVE).isEnabled = false
                owner.lifecycleScope.launch {
                    var added = 0
                    var failed = 0
                    for ((i, link) in lines.withIndex()) {
                        status.text = "正在解析 ${i + 1} / ${lines.size}…"
                        try {
                            val tasks = QueuePlanner.fromLink(AppCore.api, link, allMain.isChecked, audioOnly.isChecked, AppCore.settings.codecPreference)
                            AppCore.queue.addTasks(tasks)
                            added += tasks.size
                        } catch (e: Exception) { failed++ }
                    }
                    dialog.dismiss()
                    owner.toast("已加入 $added 个任务" + if (failed > 0) "，$failed 条失败" else "")
                    if (added > 0) owner.openTasks()
                }
            }
        }
        dialog.show()
    }

    fun showDirect(owner: MainActivity, media: MediaInfo, ep: Episode, play: PlayInfo?, video: VideoFormat?, audio: AudioFormat?) {
        val videoLinks = mutableListOf<String>()
        val audioLinks = mutableListOf<String>()
        if (play != null) {
            if (play.directParts.isNotEmpty()) {
                play.directParts.forEach { videoLinks.add(it.url); videoLinks.addAll(it.backups) }
            } else {
                video?.let { videoLinks.add(it.url); videoLinks.addAll(it.backups) }
                audio?.let { audioLinks.add(it.url); audioLinks.addAll(it.backups) }
            }
        }
        val pageUrl = if (media.kind == MediaKind.PGC && ep.epId > 0) "https://www.bilibili.com/bangumi/play/ep${ep.epId}"
        else "https://www.bilibili.com/video/${media.bvid.ifBlank { "av" + media.aid }}" + if (ep.page > 1) "?p=${ep.page}" else ""
        val danmaku = if (ep.cid > 0) AppCore.api.danmakuUrl(ep.cid) else ""
        val text = buildString {
            appendLine("涟音 BiliDown · 直链导出")
            appendLine("作品：${media.title}")
            appendLine("剧集：${ep.episodeTitle}")
            appendLine("提示：直链带 B 站 CDN 时效签名，通常约 2 小时后失效，失效后重新解析。")
            appendLine()
            appendLine("===== 视频直链 =====")
            appendLine(videoLinks.distinct().joinToString("\n").ifBlank { "（无独立视频直链）" })
            appendLine()
            appendLine("===== 音频直链 =====")
            appendLine(audioLinks.distinct().joinToString("\n").ifBlank { "（无独立音频直链）" })
            appendLine()
            appendLine("===== 封面 =====")
            appendLine(media.coverUrl.ifBlank { "（无）" })
            appendLine()
            appendLine("===== 弹幕 XML =====")
            appendLine(danmaku.ifBlank { "（无）" })
            appendLine()
            appendLine("===== 页面地址 =====")
            appendLine(pageUrl)
        }
        val tv = TextView(owner).apply {
            this.text = text
            textSize = 11f
            typeface = android.graphics.Typeface.MONOSPACE
            setTextColor(owner.color(R.color.weilian_on_surface))
            setTextIsSelectable(true)
            setPadding(owner.dp(16), owner.dp(10), owner.dp(16), owner.dp(10))
        }
        val dialog = AlertDialog.Builder(owner)
            .setTitle("导出直链")
            .setView(ScrollView(owner).apply { addView(tv) })
            .setPositiveButton("复制全部") { _, _ -> copy(owner, text, "全部直链") }
            .setNeutralButton("复制视频") { _, _ -> copy(owner, videoLinks.distinct().joinToString("\n"), "视频直链") }
            .setNegativeButton("关闭", null)
            .create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_NEUTRAL).isEnabled = videoLinks.isNotEmpty()
        }
        dialog.show()
    }

    private fun copy(owner: MainActivity, text: String, label: String) {
        if (text.isBlank()) { owner.toast("没有可复制的直链"); return }
        val cm = owner.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText(label, text))
        owner.toast("$label 已复制到剪贴板")
    }
}
