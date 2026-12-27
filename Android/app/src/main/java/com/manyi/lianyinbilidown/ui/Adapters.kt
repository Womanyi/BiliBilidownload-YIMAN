package com.manyi.lianyinbilidown.ui

import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.Typeface
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.CheckBox
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.Space
import android.widget.TextView
import androidx.recyclerview.widget.DiffUtil
import androidx.recyclerview.widget.ListAdapter
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.button.MaterialButton
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.DownloadTask
import com.manyi.lianyinbilidown.data.OutputFile
import com.manyi.lianyinbilidown.data.TaskStatus
import com.manyi.lianyinbilidown.model.Episode
import com.manyi.lianyinbilidown.model.LibraryItem
import com.manyi.lianyinbilidown.model.SearchResult
import com.manyi.lianyinbilidown.model.humanBytes
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class EpisodeAdapter(
    private val onChecked: () -> Unit,
    private val onFocus: (Episode) -> Unit,
) : RecyclerView.Adapter<EpisodeAdapter.VH>() {
    private var data: List<Episode> = emptyList()
    private val checked = linkedSetOf<String>()
    private var focusKey: String? = null

    fun submit(items: List<Episode>, checkedKeys: Collection<String>, focus: String?) {
        data = items
        checked.clear(); checked.addAll(checkedKeys)
        focusKey = focus
        notifyDataSetChanged()
    }

    fun checkedEpisodes(): List<Episode> = data.filter { checked.contains(it.key) }
    fun checkedCount(): Int = data.count { checked.contains(it.key) }
    fun checkMain(select: Boolean) {
        data.filter { it.isMain && !it.badge.contains("预告") && !it.group.contains("预告") && !it.group.contains("花絮") }
            .forEach { if (select) checked.add(it.key) else checked.remove(it.key) }
        notifyDataSetChanged(); onChecked()
    }
    fun clearChecks() { checked.clear(); notifyDataSetChanged(); onChecked() }
    fun check(ep: Episode) {
        if (checked.add(ep.key)) { notifyDataSetChanged(); onChecked() }
    }
    fun focusFirst(): Episode? = data.firstOrNull()

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        val ctx = parent.context
        val row = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(ctx.dp(10), ctx.dp(4), ctx.dp(10), ctx.dp(4))
            layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        val check = CheckBox(ctx).apply {
            buttonTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(
                ctx.color(R.color.weilian_primary), ctx.color(R.color.weilian_outline_variant)
            ))
            minWidth = 0; minimumWidth = 0
        }
        val text = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL }
        val title = ctx.text("", 14f, R.color.weilian_on_surface).apply { ellipsize(1) }
        val meta = ctx.caption("").apply { ellipsize(1) }
        text.addView(title); text.addView(meta)
        val duration = ctx.text("", 11f, R.color.weilian_icon_muted)
        row.addView(check)
        row.addView(text, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        row.addView(duration)
        return VH(row, check, title, meta, duration)
    }

    override fun onBindViewHolder(holder: VH, position: Int) {
        val ep = data[position]
        holder.title.text = ep.episodeTitle
        val meta = buildString {
            if (ep.group.isNotBlank() && ep.group != "正片") append(ep.group)
            if (ep.badge.isNotBlank()) { if (isNotEmpty()) append(" · "); append(ep.badge) }
            if (isEmpty()) append(if (ep.isMain) "正片" else "花絮")
        }
        holder.meta.text = meta
        holder.duration.text = ep.durationText
        holder.check.setOnCheckedChangeListener(null)
        holder.check.isChecked = checked.contains(ep.key)
        holder.check.setOnCheckedChangeListener { _, isChecked ->
            if (isChecked) checked.add(ep.key) else checked.remove(ep.key)
            onChecked()
        }
        holder.itemView.setBackgroundColor(
            if (ep.key == focusKey) holder.itemView.context.color(R.color.weilian_primary_container) else Color.TRANSPARENT
        )
        holder.itemView.setOnClickListener {
            focusKey = ep.key
            holder.itemView.setBackgroundColor(holder.itemView.context.color(R.color.weilian_primary_container))
            onFocus(ep)
        }
    }

    override fun getItemCount(): Int = data.size

    class VH(
        item: View, val check: CheckBox, val title: TextView, val meta: TextView, val duration: TextView,
    ) : RecyclerView.ViewHolder(item)
}

class TaskAdapter(
    private val onPause: (DownloadTask) -> Unit,
    private val onResume: (DownloadTask) -> Unit,
    private val onCancel: (DownloadTask) -> Unit,
    private val onRetry: (DownloadTask) -> Unit,
    private val onRemove: (DownloadTask) -> Unit,
    private val onOpen: (DownloadTask) -> Unit,
) : ListAdapter<DownloadTask, TaskAdapter.VH>(diff) {
    companion object {
        val diff = object : DiffUtil.ItemCallback<DownloadTask>() {
            override fun areItemsTheSame(oldItem: DownloadTask, newItem: DownloadTask) = oldItem.id == newItem.id
            override fun areContentsTheSame(oldItem: DownloadTask, newItem: DownloadTask) = oldItem == newItem
        }
    }

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        val ctx = parent.context
        val card = ctx.card(18f).apply {
            layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = ctx.dp(10)
            }
            setContentPadding(ctx.dp(12), ctx.dp(12), ctx.dp(12), ctx.dp(10))
        }
        val root = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL }
        val top = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val cover = ctx.coverView(104, 58)
        val texts = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL; setPadding(ctx.dp(10), 0, 0, 0) }
        val title = ctx.text("", 14f, R.color.weilian_on_surface, true).apply { ellipsize(2) }
        val subtitle = ctx.caption("").apply { ellipsize(1) }
        texts.addView(title); texts.addView(subtitle)
        top.addView(cover); top.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val progress = ProgressBar(ctx, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100
            progressTintList = ColorStateList.valueOf(ctx.color(R.color.weilian_primary))
            progressBackgroundTintList = ColorStateList.valueOf(ctx.color(R.color.weilian_surface_container_high))
            minimumHeight = ctx.dp(6)
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ctx.dp(6)).apply { topMargin = ctx.dp(10) }
        }
        val info = ctx.caption("").apply { setPadding(0, ctx.dp(4), 0, ctx.dp(2)) }
        val actions = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.END; setPadding(0, ctx.dp(4), 0, 0) }
        root.addView(top); root.addView(progress); root.addView(info); root.addView(actions)
        card.addView(root)
        return VH(card, cover, title, subtitle, progress, info, actions)
    }

    override fun onBindViewHolder(holder: VH, position: Int) {
        val task = getItem(position)
        val ctx = holder.itemView.context
        holder.cover.load(task.coverUrl.ifBlank { task.media.coverUrl })
        holder.title.text = task.displayTitle
        holder.subtitle.text = task.subtitle
        holder.progress.progress = when (task.status) {
            TaskStatus.COMPLETED -> 100
            TaskStatus.MERGING -> (task.mergeProgress.coerceIn(0f, 1f) * 100).toInt()
            else -> (task.progress * 100).toInt()
        }
        holder.info.text = when (task.status) {
            TaskStatus.DOWNLOADING -> "${humanBytes(task.downloaded)} / ${if (task.total > 0) humanBytes(task.total) else "…"}  ·  ${if (task.speed > 0) humanBytes(task.speed.toLong()) + "/s" else "连接中"}" +
                    if (task.total > 0) "  ·  预计剩余 ${task.etaText}" else ""
            TaskStatus.MERGING -> "FFmpeg 无损封装中 · 已完成 ${task.mergePercent}%（仅封装，不重新编码）"
            TaskStatus.COMPLETED -> humanBytes(if (task.total > 0) task.total else task.downloaded)
            TaskStatus.PAUSED -> "已保留断点，可继续下载"
            TaskStatus.FAILED -> task.error
            else -> task.stage
        }
        holder.actions.removeAllViews()
        fun addAction(text: String, action: () -> Unit) {
            val b = ctx.outlineButton(text).apply {
                textSize = 12f
                minHeight = ctx.dp(32); minimumHeight = ctx.dp(32)
                setPadding(ctx.dp(10), 0, ctx.dp(10), 0)
                layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ctx.dp(32)).apply { marginStart = ctx.dp(6) }
                setOnClickListener { action() }
            }
            holder.actions.addView(b)
        }
        when (task.status) {
            TaskStatus.QUEUED -> addAction("取消") { onCancel(task) }
            TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING -> {
                addAction("暂停") { onPause(task) }
                addAction("取消") { onCancel(task) }
            }
            TaskStatus.PAUSED -> { addAction("继续") { onResume(task) }; addAction("取消") { onCancel(task) } }
            TaskStatus.COMPLETED -> { addAction("打开") { onOpen(task) }; addAction("移除") { onRemove(task) } }
            TaskStatus.FAILED -> { addAction("重试") { onRetry(task) }; addAction("移除") { onRemove(task) } }
            TaskStatus.CANCELED -> { addAction("重试") { onRetry(task) }; addAction("移除") { onRemove(task) } }
        }
    }

    class VH(
        item: View, val cover: ImageView, val title: TextView, val subtitle: TextView,
        val progress: ProgressBar, val info: TextView, val actions: LinearLayout,
    ) : RecyclerView.ViewHolder(item)
}

class LibraryAdapter(
    private val onChecked: () -> Unit,
    private val onOpen: (LibraryItem) -> Unit,
) : ListAdapter<LibraryItem, LibraryAdapter.VH>(diff) {
    companion object {
        val diff = object : DiffUtil.ItemCallback<LibraryItem>() {
            override fun areItemsTheSame(oldItem: LibraryItem, newItem: LibraryItem) = oldItem.linkOrVideo == newItem.linkOrVideo
            override fun areContentsTheSame(oldItem: LibraryItem, newItem: LibraryItem) = oldItem == newItem
        }
    }

    val checked = linkedSetOf<String>()

    fun selectedItems(): List<LibraryItem> = currentList.filter { checked.contains(it.linkOrVideo) && it.isPlayable }
    fun itemKey(item: LibraryItem) = item.linkOrVideo

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        val ctx = parent.context
        val card = ctx.card(18f).apply {
            layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = ctx.dp(10)
            }
            setContentPadding(ctx.dp(10), ctx.dp(10), ctx.dp(10), ctx.dp(10))
        }
        val row = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val check = CheckBox(ctx).apply {
            buttonTintList = ColorStateList.valueOf(ctx.color(R.color.weilian_primary))
            minWidth = 0; minimumWidth = 0
        }
        val cover = ctx.coverView(112, 64)
        val texts = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL; setPadding(ctx.dp(10), 0, 0, 0) }
        val title = ctx.text("", 14f, R.color.weilian_on_surface, true).apply { ellipsize(2) }
        val meta = ctx.caption("").apply { ellipsize(1) }
        texts.addView(title); texts.addView(meta)
        row.addView(check); row.addView(cover); row.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        card.addView(row)
        return VH(card, check, cover, title, meta)
    }

    override fun onBindViewHolder(holder: VH, position: Int) {
        val item = getItem(position)
        holder.cover.load(item.coverUrl)
        holder.title.text = item.title
        holder.meta.text = listOfNotNull(
            item.ownerName.takeIf { it.isNotBlank() },
            item.durationText.takeIf { it.isNotBlank() },
            item.badge.takeIf { it.isNotBlank() },
            if (!item.isPlayable) "非视频 / 不可下载" else null,
        ).joinToString("  ·  ")
        holder.title.setTextColor(holder.itemView.context.color(if (item.isPlayable) R.color.weilian_on_surface else R.color.weilian_icon_muted))
        holder.check.setOnCheckedChangeListener(null)
        holder.check.isChecked = checked.contains(item.linkOrVideo)
        holder.check.setOnCheckedChangeListener { _, isChecked ->
            if (isChecked) checked.add(item.linkOrVideo) else checked.remove(item.linkOrVideo)
            onChecked()
        }
        holder.itemView.setOnClickListener { onOpen(item) }
    }

    class VH(item: View, val check: CheckBox, val cover: ImageView, val title: TextView, val meta: TextView) : RecyclerView.ViewHolder(item)
}

class SearchAdapter(private val onOpen: (SearchResult) -> Unit) : ListAdapter<SearchResult, SearchAdapter.VH>(diff) {
    companion object {
        val diff = object : DiffUtil.ItemCallback<SearchResult>() {
            override fun areItemsTheSame(oldItem: SearchResult, newItem: SearchResult) = oldItem.link == newItem.link
            override fun areContentsTheSame(oldItem: SearchResult, newItem: SearchResult) = oldItem == newItem
        }
    }

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        val ctx = parent.context
        val card = ctx.card(18f).apply {
            layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = ctx.dp(10)
            }
            setContentPadding(ctx.dp(10), ctx.dp(10), ctx.dp(10), ctx.dp(10))
        }
        val row = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val cover = ctx.coverView(112, 64)
        val texts = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL; setPadding(ctx.dp(10), 0, 0, 0) }
        val badge = ctx.tag("视频")
        val title = ctx.text("", 14f, R.color.weilian_on_surface, true).apply { ellipsize(2) }
        val meta = ctx.caption("").apply { ellipsize(1) }
        texts.addView(badge, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        texts.addView(title, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = ctx.dp(4) })
        texts.addView(meta, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = ctx.dp(3) })
        row.addView(cover); row.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        card.addView(row)
        card.setOnClickListener { }
        return VH(card, cover, badge, title, meta)
    }

    override fun onBindViewHolder(holder: VH, position: Int) {
        val item = getItem(position)
        val ctx = holder.itemView.context
        holder.cover.load(item.coverUrl)
        holder.badge.text = if (item.isBangumi) item.badge.ifBlank { "番剧" } else "视频"
        holder.badge.background = ctx.roundedBg(
            ctx.color(if (item.isBangumi) R.color.weilian_secondary_container else R.color.weilian_primary_container),
            10f,
        )
        holder.badge.setTextColor(ctx.color(if (item.isBangumi) R.color.weilian_on_secondary_container else R.color.weilian_on_primary_container))
        holder.title.text = item.title
        holder.meta.text = item.displayMeta
        holder.itemView.setOnClickListener { onOpen(item) }
    }

    class VH(item: View, val cover: ImageView, val badge: TextView, val title: TextView, val meta: TextView) : RecyclerView.ViewHolder(item)
}

class DownloadedFileAdapter(
    private val onOpen: (OutputFile) -> Unit,
    private val onDelete: (OutputFile) -> Unit,
) : ListAdapter<OutputFile, DownloadedFileAdapter.VH>(diff) {
    companion object {
        val diff = object : DiffUtil.ItemCallback<OutputFile>() {
            override fun areItemsTheSame(oldItem: OutputFile, newItem: OutputFile) = oldItem.uri == newItem.uri
            override fun areContentsTheSame(oldItem: OutputFile, newItem: OutputFile) = oldItem == newItem
        }
    }

    private val dateFormat = SimpleDateFormat("MM-dd HH:mm", Locale.getDefault())

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        return try {
            val ctx = parent.context
            val card = ctx.card(18f).apply {
                layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                    bottomMargin = ctx.dp(10)
                }
                setContentPadding(ctx.dp(12), ctx.dp(10), ctx.dp(10), ctx.dp(10))
            }
            val row = LinearLayout(ctx).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
            val texts = LinearLayout(ctx).apply { orientation = LinearLayout.VERTICAL }
            val name = ctx.text("", 14f, R.color.weilian_on_surface, true).apply { ellipsize(2) }
            val meta = ctx.caption("").apply { ellipsize(1); setPadding(0, ctx.dp(3), 0, 0) }
            texts.addView(name); texts.addView(meta)
            val open = ctx.outlineButton("打开").apply {
                textSize = 11f; minWidth = ctx.dp(50); minHeight = ctx.dp(32); minimumHeight = ctx.dp(32)
                setPadding(ctx.dp(8), 0, ctx.dp(8), 0)
            }
            val del = ctx.outlineButton("删除").apply {
                textSize = 11f; minWidth = ctx.dp(50); minHeight = ctx.dp(32); minimumHeight = ctx.dp(32)
                setPadding(ctx.dp(8), 0, ctx.dp(8), 0)
                setTextColor(ctx.color(R.color.weilian_error))
            }
            row.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            row.addView(open, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ctx.dp(32)).apply { marginStart = ctx.dp(4) })
            row.addView(del, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ctx.dp(32)).apply { marginStart = ctx.dp(4) })
            card.addView(row)
            VH(card, name, meta, open, del)
        } catch (t: Throwable) {
            // 任何机型上的渲染异常都退化为普通文本行，不让「已下载」页面闪退。
            val fallback = TextView(parent.context).apply {
                textSize = 13f
                setTextColor(color(R.color.weilian_on_surface))
                setPadding(16, 24, 16, 24)
                maxLines = 2
            }
            VH(fallback, fallback, null, null, null)
        }
    }

    override fun onBindViewHolder(holder: VH, position: Int) {
        try {
            val item = getItem(position)
            holder.name?.text = item.name
            holder.meta?.text = try {
                "${humanBytes(item.size)} · ${dateFormat.format(Date(item.modified))}"
            } catch (t: Throwable) {
                humanBytes(item.size)
            }
            holder.open?.setOnClickListener { onOpen(item) }
            holder.del?.setOnClickListener { onDelete(item) }
        } catch (_: Throwable) { }
    }

    class VH(item: View, val name: TextView?, val meta: TextView?, val open: MaterialButton?, val del: MaterialButton?) : RecyclerView.ViewHolder(item)
}
