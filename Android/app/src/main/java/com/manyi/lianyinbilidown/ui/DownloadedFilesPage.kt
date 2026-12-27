package com.manyi.lianyinbilidown.ui

import android.net.Uri
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.button.MaterialButton
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.OutputFile
import com.manyi.lianyinbilidown.model.humanBytes
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** 底部导航“已下载”页面：集中管理下载完成后的文件（打开 / 删除 / 刷新 / 打开下载文件夹）。 */
class DownloadedFilesPage(private val owner: MainActivity) : FrameLayout(owner) {
    private val adapter = DownloadedFileAdapter(
        onOpen = { file -> owner.openOutputFile(file.uri) },
        onDelete = { file -> confirmDelete(file) },
    )
    private val summary: TextView = owner.caption("正在读取下载目录…")
    private val emptyTitle = owner.text("还没有已下载的文件", 19f, R.color.weilian_on_surface, true).apply { gravity = Gravity.CENTER }
    private val emptyHint = owner.caption("去「下载」粘贴一个 B 站链接，把喜欢的视频收进来吧♪").apply {
        gravity = Gravity.CENTER
        setPadding(0, owner.dp(8), 0, 0)
    }
    private val emptyBox = LinearLayout(owner).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        visibility = View.GONE
        addView(emptyTitle); addView(emptyHint)
    }
    private val refreshButton: MaterialButton = owner.outlineButton("刷新列表")
    private val openFolderButton: MaterialButton = owner.primaryButton("打开下载文件夹", R.drawable.ic_folder)
    private val grantButton: MaterialButton = owner.outlineButton("授权读取历史文件")
    private var loadJob: Job? = null
    private var loading = false

    init {
        setBackgroundColor(owner.color(R.color.weilian_background))
        val root = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(16), owner.dp(18), 0)
        }
        root.addView(section("已下载文件"))
        root.addView(summary, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(4) })
        val actions = LinearLayout(owner).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, owner.dp(10), 0, owner.dp(6))
        }
        listOf(refreshButton, openFolderButton).forEachIndexed { i, b ->
            b.textSize = 12f
            b.minHeight = owner.dp(36); b.minimumHeight = owner.dp(36)
            b.setPadding(owner.dp(10), 0, owner.dp(10), 0)
            actions.addView(b, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { if (i > 0) marginStart = owner.dp(8) })
        }
        root.addView(actions)
        grantButton.apply {
            textSize = 12f
            minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            visibility = View.GONE
            setOnClickListener { owner.requestMediaReadPermission() }
        }
        root.addView(grantButton, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { bottomMargin = owner.dp(4) })

        val frame = FrameLayout(owner).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        val list = RecyclerView(owner).apply {
            layoutManager = LinearLayoutManager(owner)
            adapter = this@DownloadedFilesPage.adapter
            clipToPadding = false
            setPadding(0, owner.dp(2), 0, owner.dp(16))
        }
        frame.addView(list, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        frame.addView(emptyBox, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        root.addView(frame)
        addView(root, LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        refreshButton.setOnClickListener { refreshFiles() }
        openFolderButton.setOnClickListener { owner.openDownloadFolder() }
    }

    fun onShown() {
        updateGrantButton()
        refreshFiles()
    }

    fun onAuthChanged() { }

    /** 缺少媒体读取权限时，显示“授权读取历史文件”按钮（由用户主动点击申请，打开页面时不自动弹权限框）。 */
    private fun updateGrantButton() {
        grantButton.visibility = try {
            if (owner.missingMediaPermissions().isNotEmpty()) View.VISIBLE else View.GONE
        } catch (_: Throwable) {
            View.GONE
        }
    }

    private fun refreshFiles() {
        if (loading) return
        loadJob?.cancel()
        try {
            loadJob = owner.lifecycleScope.launch {
                loading = true
                refreshButton.isEnabled = false
                summary.text = "正在读取下载目录…"
                try {
                    val files = withContext(Dispatchers.IO) { AppCore.outputStore.listFiles() }
                    adapter.submitList(files)
                    emptyBox.visibility = if (files.isEmpty()) View.VISIBLE else View.GONE
                    summary.text = if (files.isEmpty()) {
                        "下载目录还是空的：${AppCore.outputStore.targetLabel()}"
                    } else {
                        "共 ${files.size} 个文件 · 合计 ${humanBytes(files.sumOf { it.size })} · ${AppCore.outputStore.targetLabel()}"
                    }
                    updateGrantButton()
                } catch (e: CancellationException) {
                    throw e
                } catch (t: Throwable) {
                    summary.text = "读取下载目录失败：${t.message ?: t.javaClass.simpleName}"
                } finally {
                    loading = false
                    refreshButton.isEnabled = true
                }
            }
        } catch (t: Throwable) {
            loading = false
            refreshButton.isEnabled = true
            summary.text = "读取下载目录失败：${t.message ?: t.javaClass.simpleName}"
        }
    }

    private fun confirmDelete(file: OutputFile) {
        try {
            AlertDialog.Builder(owner)
                .setTitle("删除文件")
                .setMessage("确定要删除这个文件吗？\n\n${file.name}\n${humanBytes(file.size)}\n\n删除后无法恢复。")
                .setNegativeButton("取消", null)
                .setPositiveButton("删除") { _, _ ->
                    owner.lifecycleScope.launch {
                        try {
                            val ok = withContext(Dispatchers.IO) { AppCore.outputStore.delete(file.uri) }
                            if (ok) {
                                owner.toast("已删除：${file.name}")
                                refreshFiles()
                            } else {
                                owner.requestDeleteFile(Uri.parse(file.uri)) {
                                    owner.toast("已删除：${file.name}")
                                    refreshFiles()
                                }
                            }
                        } catch (t: Throwable) {
                            owner.toast("删除失败：${t.message ?: t.javaClass.simpleName}")
                        }
                    }
                }
                .show()
        } catch (t: Throwable) {
            owner.toast("删除失败：${t.message ?: t.javaClass.simpleName}")
        }
    }
}
