package com.manyi.lianyinbilidown.ui

import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.DownloadTask
import com.manyi.lianyinbilidown.data.TaskStatus
import com.manyi.lianyinbilidown.model.humanBytes
import com.manyi.lianyinbilidown.model.humanSpeed
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.launch

class TasksPage(private val owner: MainActivity) : FrameLayout(owner) {
    private val adapter = TaskAdapter(
        onPause = { AppCore.queue.pause(it.id) },
        onResume = { AppCore.queue.resume(it.id) },
        onCancel = { AppCore.queue.cancel(it.id) },
        onRetry = { AppCore.queue.retry(it.id) },
        onRemove = { AppCore.queue.remove(it.id) },
        onOpen = { owner.openTask(it) },
    )
    private val countView = owner.caption("")
    private val empty = LinearLayout(owner).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        visibility = View.GONE
        addView(text("还没有下载任务", 20f, R.color.weilian_on_surface, true))
        addView(owner.caption("去「下载」粘贴链接，把第一段喜欢收进来吧♪").apply { setPadding(0, owner.dp(8), 0, 0) })
    }

    init {
        setBackgroundColor(owner.color(R.color.weilian_background))
        val root = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(16), owner.dp(18), 0)
        }
        root.addView(section("任务队列"))
        root.addView(countView, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(4) })
        val actions = LinearLayout(owner).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, owner.dp(10), 0, owner.dp(6))
        }
        val pause = owner.outlineButton("全部暂停").apply {
            textSize = 12f; minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { AppCore.queue.pauseAll() }
        }
        val resume = owner.outlineButton("全部继续").apply {
            textSize = 12f; minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { AppCore.queue.resumeAll() }
        }
        val clear = owner.outlineButton("清除已完成").apply {
            textSize = 12f; minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { AppCore.queue.clearFinished() }
        }
        val folder = owner.outlineButton("下载目录").apply {
            textSize = 12f; minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { owner.openDownloadFolderHint() }
        }
        actions.addView(pause); actions.addView(resume); actions.addView(clear); actions.addView(folder)
        root.addView(actions)
        val frame = FrameLayout(owner).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        val list = RecyclerView(owner).apply {
            layoutManager = LinearLayoutManager(owner)
            adapter = this@TasksPage.adapter
            clipToPadding = false
            setPadding(0, owner.dp(2), 0, owner.dp(16))
        }
        frame.addView(list, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        frame.addView(empty, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        root.addView(frame)
        addView(root, LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        owner.lifecycleScope.launch {
            AppCore.queue.tasks.collectLatest { tasks ->
                adapter.submitList(tasks)
                empty.visibility = if (tasks.isEmpty()) View.VISIBLE else View.GONE
                val active = tasks.count { it.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING) }
                val queued = tasks.count { it.status == TaskStatus.QUEUED }
                val done = tasks.count { it.status == TaskStatus.COMPLETED }
                val speed = tasks.filter { it.status == TaskStatus.DOWNLOADING }.sumOf { it.speed }
                countView.text = if (tasks.isEmpty()) "下载任务会整齐地排在这里" else
                    "共 ${tasks.size} 个  ·  进行中 $active  ·  排队 $queued  ·  已完成 $done" + if (speed > 0) "  ·  ${humanSpeed(speed)}" else ""
            }
        }
    }

    fun onShown() { }
    fun onAuthChanged() { }
}
