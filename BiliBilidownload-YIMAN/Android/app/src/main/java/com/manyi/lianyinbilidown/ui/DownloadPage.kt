package com.manyi.lianyinbilidown.ui

import android.content.ClipboardManager
import android.content.Context
import android.graphics.Color
import android.text.Editable
import android.text.TextUtils
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.ArrayAdapter
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.PopupMenu
import android.widget.ProgressBar
import android.widget.ScrollView
import android.widget.Spinner
import android.widget.Switch
import android.widget.TextView
import androidx.appcompat.widget.AppCompatImageView
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.button.MaterialButton
import com.google.android.material.card.MaterialCardView
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.DownloadTask
import com.manyi.lianyinbilidown.data.FileRules
import com.manyi.lianyinbilidown.data.LocalCacheMerger
import com.manyi.lianyinbilidown.data.LocalCacheScanner
import com.manyi.lianyinbilidown.model.*
import com.manyi.lianyinbilidown.net.ApiException
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class DownloadPage(private val owner: MainActivity) : ScrollView(owner) {
    private val input: EditText = EditText(owner).apply {
        hint = "粘贴视频 / 番剧 / 电影链接，或输入 BV / av / ep / ss 号"
        textSize = 14f
        setTextColor(owner.color(R.color.weilian_on_surface))
        setHintTextColor(owner.color(R.color.weilian_icon_muted))
        background = owner.roundedBg(owner.color(R.color.weilian_surface_variant), 13f, owner.color(R.color.weilian_outline))
        setPadding(owner.dp(13), owner.dp(11), owner.dp(13), owner.dp(11))
        minLines = 1
        maxLines = 3
        setSingleLine(false)
    }
    private val notice = TextView(owner).apply {
        textSize = 12f
        setTextColor(owner.color(R.color.weilian_on_surface_variant))
        setPadding(owner.dp(12), owner.dp(9), owner.dp(12), owner.dp(9))
        background = owner.roundedBg(owner.color(R.color.weilian_primary_container), 12f)
        visibility = View.GONE
    }
    private val resultCard: MaterialCardView = owner.card(20f).apply {
        visibility = View.GONE
        setContentPadding(owner.dp(14), owner.dp(14), owner.dp(14), owner.dp(14))
        layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(10) }
    }
    private val cover = owner.coverView(124, 70)
    private val title = owner.text("", 17f, R.color.weilian_on_surface, true).apply { maxLines = 2; ellipsize = TextUtils.TruncateAt.END }
    private val meta = owner.caption("").apply { maxLines = 1; ellipsize = TextUtils.TruncateAt.END }
    private val qualitySpinner: Spinner = owner.spinner(emptyList())
    private val audioSpinner: Spinner = owner.spinner(emptyList())
    private val audioOnly = Switch(owner).apply {
        text = "仅下载音频"
        textSize = 12f
        setTextColor(owner.color(R.color.weilian_on_surface_variant))
        thumbTintList = owner.colorState(R.color.weilian_primary)
    }
    private val previewButton = owner.outlineButton("预览")
    private val moreButton = owner.iconButton(R.drawable.ic_more)
    private val addButton = owner.primaryButton("开始下载", R.drawable.ic_download)
    private val episodeCard: MaterialCardView = owner.card(20f).apply {
        visibility = View.GONE
        layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(10) }
    }
    private val episodeList = RecyclerView(owner).apply {
        layoutManager = LinearLayoutManager(owner)
        setPadding(0, owner.dp(2), 0, owner.dp(2))
        isNestedScrollingEnabled = true
        layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, owner.dp(236))
    }
    private val episodeCount = owner.caption("").apply { setPadding(owner.dp(12), 0, 0, owner.dp(4)) }
    private val episodeAdapter = EpisodeAdapter(
        onChecked = { updateEpisodeCount() },
        onFocus = { ep ->
            val m = media
            if (m != null) {
                focus = ep
                m.focusIndex = m.episodes.indexOf(ep).coerceAtLeast(0)
                handleEpisodeFocus(ep)
            }
        }
    )
    private var media: MediaInfo? = null
    private var focus: Episode? = null
    private var play: PlayInfo? = null
    private var videoList: List<VideoFormat> = emptyList()
    private var audioList: List<AudioFormat> = emptyList()
    private var selectedQualityId = 0
    private var selectedAudioId = 0
    private var selectedCodec = ""
    private var updating = false
    private var parseJob: Job? = null
    private var formatJob: Job? = null

    private data class CacheMergeUi(
        var progress: Float = 0f,
        var status: String = "等待合成",
        var running: Boolean = false,
        var done: Boolean = false,
        var failed: Boolean = false,
        var output: String = "",
    )

    private data class CacheRowUi(
        val item: LocalCacheItem,
        val status: TextView,
        val button: MaterialButton,
        val bar: ProgressBar,
    )

    private lateinit var localCard: MaterialCardView
    private lateinit var cacheTreeLabel: TextView
    private lateinit var cacheStatus: TextView
    private lateinit var cacheList: LinearLayout
    private lateinit var localBody: LinearLayout
    private lateinit var localChevron: TextView
    private lateinit var localSummary: TextView
    private lateinit var scanCacheButton: MaterialButton
    private var localExpanded = false
    private var lastFileCount = 0
    private val cacheRows = mutableMapOf<String, CacheRowUi>()
    private val mergeStates = mutableMapOf<String, CacheMergeUi>()
    private var localCacheItems: List<LocalCacheItem> = emptyList()

    private fun updateEpisodeCount() {
        episodeCount.text = "已选 ${episodeAdapter.checkedCount()} 项  ·  点击文字行预览该集"
    }

    private fun handleEpisodeFocus(ep: Episode) {
        episodeAdapter.check(ep)
        episodeAdapter.notifyDataSetChanged()
        owner.lifecycleScope.launch { loadPlay(ep, true) }
    }

    init {
        episodeList.adapter = episodeAdapter
        isFillViewport = true
        setBackgroundColor(owner.color(R.color.weilian_background))
        val content = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(16), owner.dp(18), owner.dp(24))
        }
        content.addView(section("下载"))
        content.addView(caption("粘贴 B 站链接，把喜欢的视频、番剧与电影收进本地。").apply { setPadding(0, owner.dp(4), 0, owner.dp(12)) })

        val searchCard = owner.card(20f).apply {
            setContentPadding(owner.dp(12), owner.dp(12), owner.dp(12), owner.dp(12))
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        val searchContent = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        val inputRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        inputRow.addView(input, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val clearInputButton = owner.iconButton(R.drawable.ic_close).apply {
            visibility = View.GONE
            contentDescription = "清空输入框"
            setOnClickListener {
                input.setText("")
                input.requestFocus()
            }
        }
        inputRow.addView(clearInputButton, LinearLayout.LayoutParams(owner.dp(42), owner.dp(44)).apply { marginStart = owner.dp(6) })
        input.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) { clearInputButton.visibility = if (s.isNullOrEmpty()) View.GONE else View.VISIBLE }
        })
        searchContent.addView(inputRow)
        val searchActions = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(0, owner.dp(8), 0, 0) }
        val paste = owner.outlineButton("粘贴")
        paste.setOnClickListener { pasteFromClipboard() }
        val batch = owner.outlineButton("批量导入")
        batch.setOnClickListener { Dialogs.showBatch(owner) }
        val searchOnline = owner.outlineButton("搜索", R.drawable.ic_search)
        searchOnline.setOnClickListener { owner.openSearch() }
        val localBtn = owner.outlineButton("本地文件", R.drawable.ic_folder)
        localBtn.setOnClickListener {
            setLocalExpanded(true)
            localCard.post { smoothScrollTo(0, localCard.top) }
            refreshFiles()
        }
        searchActions.addView(paste, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        searchActions.addView(batch, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.15f).apply { marginStart = owner.dp(6) })
        searchActions.addView(searchOnline, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(6) })
        searchActions.addView(localBtn, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.15f).apply { marginStart = owner.dp(6) })
        searchContent.addView(searchActions)
        val parse = owner.primaryButton("解析链接", R.drawable.ic_search).apply { setOnClickListener { parse() } }
        searchContent.addView(parse, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(8) })
        searchCard.addView(searchContent)
        content.addView(searchCard)
        content.addView(notice, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(8) })

        // 结果卡片
        val resultContent = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        val topRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.TOP }
        topRow.addView(cover)
        val info = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL; setPadding(owner.dp(12), 0, 0, 0) }
        info.addView(title)
        info.addView(meta, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(5) })
        info.addView(owner.caption("在线预览 / 直链 / 封面弹幕在右侧「更多」").apply { setPadding(0, owner.dp(5), 0, 0) })
        topRow.addView(info, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        resultContent.addView(topRow)

        val selects = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; setPadding(0, owner.dp(10), 0, 0) }
        val qualityBox = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        qualityBox.addView(owner.caption("画质").apply { setPadding(owner.dp(2), 0, 0, owner.dp(4)) })
        qualityBox.addView(qualitySpinner, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, owner.dp(42)))
        val audioBox = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        audioBox.addView(owner.caption("音轨").apply { setPadding(owner.dp(2), 0, 0, owner.dp(4)) })
        audioBox.addView(audioSpinner, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, owner.dp(42)))
        selects.addView(qualityBox, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.1f))
        selects.addView(audioBox, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 0.9f).apply { marginStart = owner.dp(8) })
        resultContent.addView(selects)
        val switchRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(0, owner.dp(6), 0, 0) }
        switchRow.addView(audioOnly, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        resultContent.addView(switchRow)
        val actions = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(0, owner.dp(8), 0, 0) }
        actions.addView(previewButton, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        actions.addView(moreButton, LinearLayout.LayoutParams(owner.dp(46), owner.dp(44)).apply { marginStart = owner.dp(8) })
        actions.addView(addButton, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.55f).apply { marginStart = owner.dp(8) })
        resultContent.addView(actions)
        resultCard.addView(resultContent)
        content.addView(resultCard)

        // 剧集卡片
        val epContent = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        val epHeader = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(owner.dp(14), owner.dp(10), owner.dp(14), 0) }
        epHeader.addView(owner.text("剧集 / 分 P", 15f, R.color.weilian_on_background, true), LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val selectMain = owner.outlineButton("全选正片").apply {
            textSize = 11f; minHeight = owner.dp(30); minimumHeight = owner.dp(30)
            setPadding(owner.dp(8), 0, owner.dp(8), 0)
            setOnClickListener { episodeAdapter.checkMain(true) }
        }
        val clear = owner.outlineButton("清空").apply {
            textSize = 11f; minHeight = owner.dp(30); minimumHeight = owner.dp(30)
            setPadding(owner.dp(8), 0, owner.dp(8), 0)
            setOnClickListener { episodeAdapter.clearChecks() }
        }
        epHeader.addView(selectMain); epHeader.addView(clear, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { marginStart = owner.dp(6) })
        epContent.addView(epHeader)
        epContent.addView(episodeCount.apply { setPadding(owner.dp(16), 0, 0, owner.dp(4)) })
        epContent.addView(episodeList)
        episodeCard.addView(epContent)
        episodeCard.setContentPadding(0, owner.dp(8), 0, owner.dp(8))
        content.addView(episodeCard)

        // 本地文件卡片：默认折叠（B 站缓存合成）；已下载文件管理已移动到「已下载」页面
        localCard = owner.card(20f).apply {
            setContentPadding(owner.dp(14), owner.dp(12), owner.dp(14), owner.dp(12))
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(10) }
        }
        val localContent = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        val localHeader = LinearLayout(owner).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            isClickable = true
            setOnClickListener { setLocalExpanded(!localExpanded) }
        }
        val localTitleCol = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        localTitleCol.addView(owner.text("本地文件", 16f, R.color.weilian_on_surface, true))
        localSummary = owner.caption("已下载 0 个 · 点击展开").apply { setPadding(0, owner.dp(2), 0, 0) }
        localTitleCol.addView(localSummary)
        localHeader.addView(localTitleCol, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val openFolderBtn = owner.outlineButton("打开下载文件夹", R.drawable.ic_folder).apply {
            textSize = 11f; minHeight = owner.dp(34); minimumHeight = owner.dp(34)
            setPadding(owner.dp(8), 0, owner.dp(8), 0)
            setOnClickListener { owner.openDownloadFolder() }
        }
        localHeader.addView(openFolderBtn)
        localChevron = owner.text("▸", 18f, R.color.weilian_on_surface_variant).apply {
            setPadding(owner.dp(8), 0, owner.dp(2), 0)
            gravity = Gravity.CENTER
        }
        localHeader.addView(localChevron)
        localContent.addView(localHeader)

        localBody = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            visibility = View.GONE
            setPadding(0, owner.dp(8), 0, 0)
        }
        localBody.addView(owner.caption("读取本机 B 站缓存（entry.json + video.m4s / audio.m4s）并合成可播放视频。").apply { setPadding(0, 0, 0, owner.dp(8)) })

        val cacheActions = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        scanCacheButton = owner.primaryButton("扫描 B 站缓存", R.drawable.ic_search).apply {
            textSize = 12f; minHeight = owner.dp(36); minimumHeight = owner.dp(36)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { scanLocalCache() }
        }
        val chooseCacheBtn = owner.outlineButton("选择缓存目录").apply {
            textSize = 12f; minHeight = owner.dp(36); minimumHeight = owner.dp(36)
            setPadding(owner.dp(10), 0, owner.dp(10), 0)
            setOnClickListener { owner.pickCacheTree() }
        }
        cacheActions.addView(scanCacheButton, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        cacheActions.addView(chooseCacheBtn, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(8) })
        localBody.addView(cacheActions)
        cacheTreeLabel = owner.caption("").apply { setPadding(0, owner.dp(5), 0, 0) }
        localBody.addView(cacheTreeLabel)
        cacheStatus = owner.caption("点击「扫描 B 站缓存」开始查找；也可以选择缓存目录。").apply { setPadding(0, owner.dp(4), 0, owner.dp(4)) }
        localBody.addView(cacheStatus)
        cacheList = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
        localBody.addView(cacheList)
        val manageFilesBtn = owner.primaryButton("管理已下载文件 →", R.drawable.ic_folder).apply {
            textSize = 12f; minHeight = owner.dp(38); minimumHeight = owner.dp(38)
            setOnClickListener { owner.showDownloadedFiles() }
        }
        localBody.addView(manageFilesBtn, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(10) })
        localContent.addView(localBody)
        localCard.addView(localContent)
        content.addView(localCard)

        addView(content)

        qualitySpinner.setOnItemSelectedListener(object : android.widget.AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: android.widget.AdapterView<*>?, view: View?, position: Int, id: Long) {
                if (updating) return
                videoList.getOrNull(position)?.let { selectedQualityId = it.id; selectedCodec = it.codecFamily }
            }
            override fun onNothingSelected(parent: android.widget.AdapterView<*>?) {}
        })
        audioSpinner.setOnItemSelectedListener(object : android.widget.AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: android.widget.AdapterView<*>?, view: View?, position: Int, id: Long) {
                if (updating) return
                audioList.getOrNull(position)?.let { selectedAudioId = it.id }
            }
            override fun onNothingSelected(parent: android.widget.AdapterView<*>?) {}
        })
        audioOnly.setOnCheckedChangeListener { _, _ -> qualitySpinner.isEnabled = !audioOnly.isChecked && videoList.isNotEmpty() }
        previewButton.setOnClickListener { media?.let { m -> focus?.let { ep -> owner.openPreview(m, ep) } } }
        moreButton.setOnClickListener { showMoreMenu() }
        addButton.setOnClickListener { addDownloads() }
        input.setOnEditorActionListener { _, actionId, _ ->
            if (actionId == android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH) { parse(); true } else false
        }
        input.imeOptions = android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH
    }

    fun openLink(link: String) {
        input.setText(link)
        parse()
    }

    private fun parse() {
        val text = input.text.toString().trim()
        if (text.isEmpty()) { owner.toast("先粘贴一个链接吧♪"); return }
        parseJob?.cancel()
        formatJob?.cancel()
        parseJob = owner.lifecycleScope.launch {
            updating = true
            notice.visibility = View.VISIBLE
            notice.text = "正在解析链接，寻找画面与声音的轨迹…"
            resultCard.visibility = View.GONE
            episodeCard.visibility = View.GONE
            try {
                val m = AppCore.api.resolve(text)
                media = m
                focus = m.focusEpisode
                selectedQualityId = 0; selectedAudioId = 0; selectedCodec = ""
                renderMedia(m)
                focus?.let { loadPlay(it, false) }
            } catch (e: CancellationException) { throw e }
            catch (e: Exception) {
                notice.text = e.message ?: "解析失败"
                notice.setBackgroundColor(owner.color(R.color.weilian_error_container))
                notice.setTextColor(owner.color(R.color.weilian_error))
            } finally { updating = false }
        }
    }

    private fun renderMedia(m: MediaInfo) {
        resultCard.visibility = View.VISIBLE
        WeilianMotion.enterUp(resultCard)
        cover.load(m.coverUrl)
        title.text = m.title
        val metaParts = mutableListOf<String>()
        if (m.ownerName.isNotBlank()) metaParts.add(m.ownerName)
        metaParts.add(m.typeLabel)
        if (m.kind == MediaKind.PGC) {
            val main = m.episodes.count { it.isMain }
            metaParts.add("共 ${m.episodes.size} 项")
            if (m.accessNote.isNotBlank()) metaParts.add(m.accessNote)
        } else {
            if (m.durationMs > 0) metaParts.add(formatDuration(m.durationMs))
            if (m.episodes.size > 1) metaParts.add("共 ${m.episodes.size} 个分 P")
        }
        meta.text = metaParts.joinToString("  ·  ")
        val showEpisodes = m.episodes.size > 1
        episodeCard.visibility = if (showEpisodes) View.VISIBLE else View.GONE
        if (showEpisodes) {
            WeilianMotion.enterUp(episodeCard, 60)
            val checked = setOfNotNull(focus?.key)
            episodeAdapter.submit(m.episodes, checked, focus?.key)
            episodeCount.text = "已选 ${episodeAdapter.checkedCount()} 项  ·  点击文字行预览该集"
        }
        notice.setBackgroundColor(owner.color(R.color.weilian_primary_container))
        notice.setTextColor(owner.color(R.color.weilian_on_surface_variant))
        notice.text = "正在获取画质与音轨…"
    }

    private suspend fun loadPlay(ep: Episode, preserve: Boolean) {
        val m = media ?: return
        formatJob?.cancel()
        notice.visibility = View.VISIBLE
        notice.setBackgroundColor(owner.color(R.color.weilian_primary_container))
        notice.setTextColor(owner.color(R.color.weilian_on_surface_variant))
        notice.text = "正在获取该集的清晰度与音轨…"
        try {
            val p = AppCore.api.getPlayInfo(m, ep)
            play = p
            videoList = if (p.hasDash) PlayInfo.orderVideos(p.videos, AppCore.settings.codecPreference) else emptyList()
            audioList = p.audios
            updating = true
            if (p.hasDash) {
                val labels = videoList.map { it.label }
                qualitySpinner.adapter = ArrayAdapter(owner, android.R.layout.simple_spinner_dropdown_item, labels)
                var qIndex = 0
                if (preserve && selectedQualityId > 0) {
                    val idx = videoList.indexOfFirst { it.id == selectedQualityId && (selectedCodec.isBlank() || it.codecFamily == selectedCodec) }
                    if (idx >= 0) qIndex = idx
                }
                qualitySpinner.setSelection(qIndex)
                qualitySpinner.isEnabled = !audioOnly.isChecked
                selectedQualityId = videoList[qIndex].id
                selectedCodec = videoList[qIndex].codecFamily
                val audioLabels = audioList.map { it.label }
                audioSpinner.adapter = ArrayAdapter(owner, android.R.layout.simple_spinner_dropdown_item, audioLabels)
                var aIndex = 0
                if (preserve && selectedAudioId > 0) audioSpinner.let { _ -> audioList.indexOfFirst { it.id == selectedAudioId }.let { if (it >= 0) aIndex = it } }
                audioSpinner.setSelection(aIndex)
                selectedAudioId = audioList.getOrNull(aIndex)?.id ?: 0
                audioSpinner.isEnabled = audioList.isNotEmpty()
            } else {
                qualitySpinner.adapter = ArrayAdapter(owner, android.R.layout.simple_spinner_dropdown_item, listOf("MP4 源文件（实际返回）"))
                audioSpinner.adapter = ArrayAdapter(owner, android.R.layout.simple_spinner_dropdown_item, listOf("音轨包含在视频中"))
                qualitySpinner.isEnabled = false
                audioSpinner.isEnabled = false
            }
            updating = false
            notice.text = p.notice.ifBlank { "画质与音轨已就绪，选择后即可加入下载。" }
            notice.setBackgroundColor(owner.color(if (p.isPreview) R.color.weilian_warning else R.color.weilian_primary_container))
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) {
            play = null
            updating = false
            notice.text = e.message ?: "获取播放信息失败"
            notice.setBackgroundColor(owner.color(R.color.weilian_error_container))
            notice.setTextColor(owner.color(R.color.weilian_error))
        }
    }

    private fun addDownloads() {
        val m = media ?: return
        val selected = if (episodeCard.visibility == View.VISIBLE) episodeAdapter.checkedEpisodes() else listOfNotNull(focus)
        if (selected.isEmpty()) { owner.toast("请先勾选至少一集 / 一个分 P"); return }
        val p = play
        if (p == null) { owner.toast("画质信息还在路上，请稍等"); return }
        if (p.hasDash && videoList.isEmpty() && !audioOnly.isChecked) { owner.toast("没有可用的视频轨道"); return }
        val codec = selectedCodec.ifBlank { AppCore.settings.codecPreference }
        val tasks = selected.map { ep ->
            DownloadTask(
                media = m, episode = ep, displayTitle = FileRules.fullTitle(m, ep),
                qualityId = selectedQualityId, codecPref = codec, audioId = selectedAudioId,
                audioOnly = audioOnly.isChecked, coverUrl = m.coverUrl,
            )
        }
        AppCore.queue.addTasks(tasks)
        owner.toast("已加入 ${tasks.size} 个任务")
        owner.openTasks()
    }

    private fun pasteFromClipboard() {
        val cm = owner.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
        val text = cm.primaryClip?.getItemAt(0)?.coerceToText(owner)?.toString().orEmpty()
        if (text.isBlank()) { owner.toast("剪贴板里没有文字"); return }
        input.setText(text)
        parse()
    }

    private fun showMoreMenu() {
        val m = media ?: return
        val ep = focus ?: return
        val popup = PopupMenu(owner, moreButton)
        popup.menu.add(0, 1, 0, "导出直链")
        popup.menu.add(0, 2, 1, "下载封面图片")
        popup.menu.add(0, 3, 2, "下载弹幕 XML")
        popup.setOnMenuItemClickListener { item ->
            when (item.itemId) {
                1 -> { Dialogs.showDirect(owner, m, ep, play, videoList.getOrNull(qualitySpinner.selectedItemPosition), audioList.getOrNull(audioSpinner.selectedItemPosition)); true }
                2 -> { downloadCover(m, ep); true }
                3 -> { downloadDanmaku(m, ep); true }
                else -> false
            }
        }
        popup.show()
    }

    private fun downloadCover(m: MediaInfo, ep: Episode) {
        if (m.coverUrl.isBlank()) { owner.toast("没有封面地址"); return }
        owner.lifecycleScope.launch {
            try {
                val bytes = AppCore.api.cover(m.coverUrl)
                val name = FileRules.sanitize(FileRules.fullTitle(m, ep) + " 封面") + ".jpg"
                val path = AppCore.outputStore.saveBytes(bytes, name, "image/jpeg")
                owner.toast("封面已保存：$path")
            } catch (e: Exception) { owner.toast("封面保存失败：${e.message}") }
        }
    }

    private fun downloadDanmaku(m: MediaInfo, ep: Episode) {
        if (ep.cid <= 0) { owner.toast("没有可用的弹幕 CID"); return }
        owner.lifecycleScope.launch {
            try {
                val bytes = AppCore.api.danmaku(ep.cid)
                val name = FileRules.sanitize(FileRules.fullTitle(m, ep) + " 弹幕") + ".xml"
                val path = AppCore.outputStore.saveBytes(bytes, name, "text/xml")
                owner.toast("弹幕已保存：$path")
            } catch (e: Exception) { owner.toast("弹幕保存失败：${e.message}") }
        }
    }

    // ------------------------------------------------------------------ 本地缓存合成 / 已下载文件管理

    fun refreshLocalCache() {
        cacheTreeLabel.text = AppCore.settings.cacheTreeLabel?.let { "自定义缓存目录：$it" }
            ?: "未选择自定义缓存目录（自动扫描应用 bili-cache 与 B 站默认下载目录）"
        scanLocalCache()
    }

    private fun scanLocalCache() {
        if (!scanCacheButton.isEnabled) return
        scanCacheButton.isEnabled = false
        cacheStatus.text = "正在扫描 B 站本地缓存…"
        cacheStatus.setTextColor(owner.color(R.color.weilian_on_surface_variant))
        owner.lifecycleScope.launch {
            try {
                val items = LocalCacheScanner.scan(owner, AppCore.settings.cacheTree())
                localCacheItems = items
                cacheStatus.text = if (items.isEmpty()) {
                    "没有找到 B 站本地缓存。可将 B 站缓存文件夹放入应用专属 bili-cache，或点「选择缓存目录」。"
                } else {
                    "找到 ${items.size} 个本地缓存，点击「合成」无损封装为 MP4（仅封装，不重新编码）。"
                }
                renderCacheList()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                cacheStatus.setTextColor(owner.color(R.color.weilian_error))
                cacheStatus.text = "扫描失败：${e.message}"
            } finally {
                scanCacheButton.isEnabled = true
            }
        }
    }

    private fun renderCacheList() {
        cacheList.removeAllViews()
        cacheRows.clear()
        if (localCacheItems.isEmpty()) return
        localCacheItems.take(100).forEach { item ->
            val state = mergeStates.getOrPut(item.id) { CacheMergeUi() }
            val row = LinearLayout(owner).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                background = owner.roundedBg(owner.color(R.color.weilian_surface_variant), 14f, owner.color(R.color.weilian_outline))
                setPadding(owner.dp(10), owner.dp(8), owner.dp(8), owner.dp(8))
                layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(6) }
            }
            val texts = LinearLayout(owner).apply { orientation = LinearLayout.VERTICAL }
            val titleView = owner.text(item.title, 13f, R.color.weilian_on_surface, true).apply { ellipsize(2) }
            val meta = owner.caption(
                "${item.qualityText} · ${humanBytes(item.totalBytes)} · ${item.videoName}" +
                        if (item.hasAudio) " + ${item.audioName}" else "（无独立音频轨）"
            ).apply { ellipsize(1); setPadding(0, owner.dp(2), 0, 0) }
            val status = owner.caption(state.status).apply { ellipsize(2); setPadding(0, owner.dp(2), 0, 0) }
            val bar = ProgressBar(owner, null, android.R.attr.progressBarStyleHorizontal).apply {
                max = 100
                progressTintList = owner.colorState(R.color.weilian_primary)
                progressBackgroundTintList = owner.colorState(R.color.weilian_surface_container_high)
                layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, owner.dp(5)).apply { topMargin = owner.dp(4) }
                visibility = View.GONE
            }
            texts.addView(titleView); texts.addView(meta); texts.addView(status); texts.addView(bar)
            val button = owner.primaryButton("合成").apply {
                textSize = 12f
                minWidth = owner.dp(64); minHeight = owner.dp(36); minimumHeight = owner.dp(36)
                setPadding(owner.dp(10), 0, owner.dp(10), 0)
                layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, owner.dp(36)).apply { marginStart = owner.dp(8) }
                setOnClickListener { onCacheAction(item) }
            }
            row.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            row.addView(button)
            cacheList.addView(row)
            val ui = CacheRowUi(item, status, button, bar)
            cacheRows[item.id] = ui
            updateCacheRow(ui, state)
        }
        if (localCacheItems.size > 100) {
            cacheList.addView(owner.caption("还有 ${localCacheItems.size - 100} 个缓存未显示，请缩小缓存目录范围。").apply { setPadding(0, owner.dp(6), 0, 0) })
        }
    }

    private fun updateCacheRow(ui: CacheRowUi, state: CacheMergeUi) {
        ui.status.text = state.status
        ui.status.setTextColor(owner.color(when {
            state.failed -> R.color.weilian_error
            state.done -> R.color.weilian_success
            state.running -> R.color.weilian_primary
            else -> R.color.weilian_on_surface_variant
        }))
        ui.bar.progress = (state.progress.coerceIn(0f, 1f) * 100).toInt()
        ui.bar.visibility = if (state.running || state.done || state.progress > 0f) View.VISIBLE else View.GONE
        when {
            state.running -> { ui.button.text = "合成中"; ui.button.isEnabled = false }
            state.done -> { ui.button.text = "打开"; ui.button.isEnabled = true }
            else -> { ui.button.text = "合成"; ui.button.isEnabled = true }
        }
    }

    private fun updateCacheRowById(id: String) {
        val ui = cacheRows[id] ?: return
        val state = mergeStates[id] ?: return
        if (ui.status.isAttachedToWindow) updateCacheRow(ui, state)
    }

    private fun onCacheAction(item: LocalCacheItem) {
        val state = mergeStates.getOrPut(item.id) { CacheMergeUi() }
        if (state.running) return
        if (state.done) {
            if (state.output.isNotBlank()) owner.openOutputFile(state.output)
            else { state.done = false; state.status = "输出文件已不存在，可重新合成"; updateCacheRowById(item.id) }
            return
        }
        state.running = true
        state.failed = false
        state.progress = 0f
        state.status = "准备无损合成…"
        updateCacheRowById(item.id)
        owner.lifecycleScope.launch {
            var lastUi = 0L
            try {
                val saved = LocalCacheMerger.merge(owner, item, AppCore.outputStore) { p ->
                    state.progress = p.coerceIn(0f, 1f)
                    val now = System.currentTimeMillis()
                    if (now - lastUi > 120 || p >= 1f) {
                        lastUi = now
                        owner.runOnUiThread {
                            if (state.running) {
                                state.status = "FFmpeg 合成中 ${(state.progress * 100).toInt()}% · 仅封装不重新编码"
                                updateCacheRowById(item.id)
                            }
                        }
                    }
                }
                state.output = saved
                state.done = true
                state.running = false
                state.progress = 1f
                state.status = "合成完成：$saved"
                updateCacheRowById(item.id)
                owner.toast("合成完成：$saved")
                refreshFiles()
            } catch (e: CancellationException) {
                state.running = false
                state.status = "已取消"
                updateCacheRowById(item.id)
                throw e
            } catch (e: Exception) {
                state.running = false
                state.failed = true
                state.status = "合成失败：${e.message}"
                updateCacheRowById(item.id)
                owner.toast("合成失败：${e.message}")
            }
        }
    }

    /** 首页“本地文件”卡片展开 / 收起；默认折叠。 */
    private fun setLocalExpanded(expanded: Boolean) {
        localExpanded = expanded
        localBody.visibility = if (expanded) View.VISIBLE else View.GONE
        localChevron.text = if (expanded) "▾" else "▸"
        localSummary.text = "已下载 $lastFileCount 个 · 点击${if (expanded) "收起" else "展开"}"
    }

    /** 刷新折叠条上的已下载数量（文件管理列表已移动到「已下载」页面）。 */
    private fun refreshFiles() {
        owner.lifecycleScope.launch {
            val count = withContext(Dispatchers.IO) { runCatching { AppCore.outputStore.listFiles().size }.getOrDefault(0) }
            lastFileCount = count
            localSummary.text = "已下载 $count 个 · 点击${if (localExpanded) "收起" else "展开"}"
        }
    }

    fun refreshLocalSummary() = refreshFiles()

    fun onShown() {
        setLocalExpanded(false)
        cacheTreeLabel.text = AppCore.settings.cacheTreeLabel?.let { "自定义缓存目录：$it" }
            ?: "未选择自定义缓存目录（自动扫描应用 bili-cache 与 B 站默认下载目录）"
        refreshFiles()
    }
    fun onAuthChanged() {
        if (media != null && focus != null) {
            owner.lifecycleScope.launch { loadPlay(focus!!, true) }
        }
    }
}
