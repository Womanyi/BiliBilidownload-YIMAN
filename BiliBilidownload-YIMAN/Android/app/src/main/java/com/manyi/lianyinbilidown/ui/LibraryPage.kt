package com.manyi.lianyinbilidown.ui

import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.ArrayAdapter
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.Spinner
import android.widget.TextView
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.button.MaterialButton
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.QueuePlanner
import com.manyi.lianyinbilidown.model.FavoriteFolder
import com.manyi.lianyinbilidown.model.LibraryItem
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch

class LibraryPage(private val owner: MainActivity) : FrameLayout(owner) {
    private val adapter = LibraryAdapter(
        onChecked = { updateToolbar() },
        onOpen = { item -> if (item.isPlayable) { owner.openDownload(); owner.downloadPage.openLink(item.linkOrVideo) } else owner.toast("这条收藏不是可解析的视频 / 番剧") },
    )
    private val status = owner.caption("登录后可快速查看稍后再看与收藏夹。")
    private val emptyTitle = owner.text("还没有读取内容", 19f, R.color.weilian_on_surface, true).apply { gravity = Gravity.CENTER }
    private val emptyHint = owner.caption("登录 B 站后可查看稍后再看与收藏夹").apply { gravity = Gravity.CENTER; setPadding(0, owner.dp(6), 0, owner.dp(14)) }
    private val emptyLogin = owner.primaryButton("登录 B 站").apply {
        setOnClickListener { owner.showLogin() }
    }
    private val emptyBox = LinearLayout(owner).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        addView(emptyTitle); addView(emptyHint); addView(emptyLogin)
    }
    private val tabLater = owner.primaryButton("稍后再看")
    private val tabFavorite = owner.outlineButton("收藏夹")
    private val folderSpinner: Spinner = owner.spinner(listOf("收藏夹"))
    private val refreshButton = owner.outlineButton("刷新")
    private val selectAllButton = owner.outlineButton("全选")
    private val downloadButton = owner.primaryButton("下载选中")
    private val folderRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; visibility = View.GONE }
    private val pagerRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; visibility = View.GONE }
    private val prevButton = owner.outlineButton("上一页")
    private val nextButton = owner.outlineButton("下一页")
    private val moreButton = owner.primaryButton("加载更多")
    private val pageInfo = owner.caption("").apply { gravity = Gravity.CENTER }
    private var favoriteMode = false
    private var loading = false
    private var folders: List<FavoriteFolder> = emptyList()
    private val favoriteItems = mutableListOf<LibraryItem>()
    private var favoritePage = 1
    private var favoriteTotal = 0
    private var favoriteNumPages = 1
    private var favoriteHasMore = false
    private var loadJob: Job? = null
    private var generation = 0

    init {
        setBackgroundColor(owner.color(R.color.weilian_background))
        val root = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(16), owner.dp(18), 0)
        }
        root.addView(section("稍后再看 · 收藏夹"))
        root.addView(status.apply { setPadding(0, owner.dp(4), 0, owner.dp(8)) })
        val tabs = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL }
        tabLater.textSize = 13f; tabLater.minHeight = owner.dp(38); tabLater.minimumHeight = owner.dp(38)
        tabFavorite.textSize = 13f; tabFavorite.minHeight = owner.dp(38); tabFavorite.minimumHeight = owner.dp(38)
        tabs.addView(tabLater, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        tabs.addView(tabFavorite, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(8) })
        root.addView(tabs)
        folderRow.setPadding(0, owner.dp(8), 0, 0)
        folderRow.addView(owner.caption("收藏夹").apply { setPadding(0, 0, owner.dp(8), 0) })
        folderSpinner.layoutParams = LinearLayout.LayoutParams(0, owner.dp(40), 1f)
        folderRow.addView(folderSpinner)
        root.addView(folderRow)
        val tools = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(0, owner.dp(8), 0, owner.dp(6)) }
        listOf(refreshButton, selectAllButton, downloadButton).forEachIndexed { i, b ->
            b.textSize = 12f
            b.minHeight = owner.dp(34); b.minimumHeight = owner.dp(34)
            b.setPadding(owner.dp(9), 0, owner.dp(9), 0)
            tools.addView(b, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { if (i > 0) marginStart = owner.dp(8) })
        }
        root.addView(tools)
        val frame = FrameLayout(owner).apply { layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f) }
        val list = RecyclerView(owner).apply {
            layoutManager = LinearLayoutManager(owner)
            adapter = this@LibraryPage.adapter
            setPadding(0, owner.dp(4), 0, owner.dp(16))
            clipToPadding = false
        }
        frame.addView(list, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        frame.addView(emptyBox, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        root.addView(frame)
        pagerRow.setPadding(0, owner.dp(4), 0, owner.dp(8))
        listOf(prevButton, pageInfo, nextButton, moreButton).forEachIndexed { i, v ->
            if (v === pageInfo) {
                pagerRow.addView(v, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.4f))
            } else {
                (v as? MaterialButton)?.let { b ->
                    b.textSize = 12f
                    b.minHeight = owner.dp(34); b.minimumHeight = owner.dp(34)
                    b.setPadding(owner.dp(8), 0, owner.dp(8), 0)
                }
                pagerRow.addView(v, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { if (i > 0) marginStart = owner.dp(6) })
            }
        }
        root.addView(pagerRow)
        addView(root, LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        tabLater.setOnClickListener { switchTab(false) }
        tabFavorite.setOnClickListener { switchTab(true) }
        refreshButton.setOnClickListener { refresh() }
        selectAllButton.setOnClickListener { toggleAll() }
        downloadButton.setOnClickListener { downloadSelected() }
        prevButton.setOnClickListener { if (!loading && favoritePage > 1) loadFavoritePage(favoritePage - 1, false) }
        nextButton.setOnClickListener { if (!loading && favoritePage < favoriteNumPages) loadFavoritePage(favoritePage + 1, false) }
        moreButton.setOnClickListener { if (!loading && favoriteHasMore && favoritePage < favoriteNumPages) loadFavoritePage(favoritePage + 1, true) }
        folderSpinner.setOnItemSelectedListener(object : android.widget.AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: android.widget.AdapterView<*>?, view: View?, position: Int, id: Long) {
                if (!loading && favoriteMode && position in folders.indices) refresh()
            }
            override fun onNothingSelected(parent: android.widget.AdapterView<*>?) {}
        })
        refresh()
    }

    fun onShown() {
        if (!loading && adapter.currentList.isEmpty()) refresh()
    }

    fun onAuthChanged() { refresh() }

    private fun switchTab(favorite: Boolean) {
        if (favoriteMode == favorite && adapter.currentList.isNotEmpty()) return
        favoriteMode = favorite
        tabLater.setBackgroundTintList(owner.colorState(if (favorite) R.color.weilian_surface else R.color.weilian_primary))
        tabLater.setTextColor(owner.color(if (favorite) R.color.weilian_on_surface else R.color.weilian_on_primary))
        tabFavorite.setBackgroundTintList(owner.colorState(if (favorite) R.color.weilian_primary else R.color.weilian_surface))
        tabFavorite.setTextColor(owner.color(if (favorite) R.color.weilian_on_primary else R.color.weilian_on_surface))
        folderRow.visibility = if (favorite) View.VISIBLE else View.GONE
        pagerRow.visibility = if (favorite) View.VISIBLE else View.GONE
        favoriteItems.clear()
        favoritePage = 1
        refresh()
    }

    private fun refresh() {
        if (!isLoggedIn()) {
            loadJob?.cancel()
            adapter.submitList(emptyList())
            adapter.checked.clear()
            favoriteItems.clear()
            favoritePage = 1
            pagerRow.visibility = View.GONE
            emptyTitle.text = "还没有登录"
            emptyHint.text = "登录 B 站后可查看稍后再看与收藏夹"
            emptyLogin.visibility = View.VISIBLE
            emptyBox.visibility = View.VISIBLE
            status.text = "未登录 · 登录后可访问稍后再看与收藏夹"
            updateToolbar()
            return
        }
        emptyLogin.visibility = View.GONE
        loadJob?.cancel()
        val gen = ++generation
        loadJob = owner.lifecycleScope.launch {
            loading = true
            status.text = if (favoriteMode) "正在读取收藏夹…" else "正在读取稍后再看…"
            emptyBox.visibility = View.GONE
            try {
                if (favoriteMode) {
                    if (folders.isEmpty()) {
                        folders = AppCore.api.getFavoriteFolders()
                        if (gen != generation) return@launch
                        folderSpinner.adapter = ArrayAdapter(owner, android.R.layout.simple_spinner_dropdown_item, folders)
                        if (folders.isNotEmpty()) folderSpinner.setSelection(0)
                    }
                    val folder = folders.getOrNull(folderSpinner.selectedItemPosition)
                    if (folder != null) loadFavoriteItems(folder, gen, 1, false)
                } else {
                    val items = AppCore.api.getWatchLater()
                    if (gen != generation) return@launch
                    pagerRow.visibility = View.GONE
                    favoriteItems.clear()
                    adapter.checked.clear()
                    adapter.submitList(items)
                    emptyBox.visibility = if (items.isEmpty()) View.VISIBLE else View.GONE
                    emptyTitle.text = "稍后再看还是空的"
                    emptyHint.text = "去 B 站收藏一些喜欢的内容吧♪"
                    status.text = "稍后再看 · ${items.size} 条"
                }
            } catch (e: Exception) {
                if (gen == generation) {
                    status.text = "读取失败：${e.message}"
                    emptyBox.visibility = View.VISIBLE
                    emptyTitle.text = "读取失败"
                    emptyHint.text = e.message ?: "请重新登录后刷新"
                }
            } finally {
                if (gen == generation) { loading = false; updateToolbar() }
            }
        }
    }

    private suspend fun loadFavoriteItems(folder: FavoriteFolder, gen: Int, page: Int, append: Boolean) {
        val result = AppCore.api.getFavoritePage(folder.id, page, 40)
        if (gen != generation) return
        favoritePage = result.page
        favoriteTotal = result.total
        favoriteNumPages = result.numPages.coerceAtLeast(1)
        favoriteHasMore = result.hasMore && result.items.isNotEmpty()
        if (append) {
            val existing = favoriteItems.map { it.linkOrVideo }.toHashSet()
            result.items.forEach { if (existing.add(it.linkOrVideo)) favoriteItems.add(it) }
        } else {
            favoriteItems.clear()
            favoriteItems.addAll(result.items)
            adapter.checked.clear()
        }
        adapter.submitList(favoriteItems.toList())
        emptyBox.visibility = if (favoriteItems.isEmpty()) View.VISIBLE else View.GONE
        emptyTitle.text = "这个收藏夹还没有可下载的视频"
        emptyHint.text = "切换收藏夹或去 B 站添加内容"
        val total = if (favoriteTotal > 0) favoriteTotal else favoriteItems.size
        status.text = "收藏夹「${folder.title}」 · 第 $favoritePage / $favoriteNumPages 页 · 已加载 ${favoriteItems.size} / 共 $total 条"
        pagerRow.visibility = View.VISIBLE
        updatePager()
    }

    private fun loadFavoritePage(page: Int, append: Boolean) {
        val folder = folders.getOrNull(folderSpinner.selectedItemPosition) ?: return
        val gen = generation
        loadJob?.cancel()
        loadJob = owner.lifecycleScope.launch {
            loading = true
            status.text = "正在读取收藏夹「${folder.title}」第 $page 页…"
            updateToolbar()
            try {
                loadFavoriteItems(folder, gen, page, append)
            } catch (e: kotlinx.coroutines.CancellationException) { throw e }
            catch (e: Exception) {
                status.text = "读取失败：${e.message}"
                owner.toast("读取失败：${e.message}")
            } finally {
                loading = false
                updateToolbar()
            }
        }
    }

    private fun updatePager() {
        prevButton.isEnabled = !loading && favoriteMode && favoritePage > 1
        nextButton.isEnabled = !loading && favoriteMode && favoritePage < favoriteNumPages
        moreButton.isEnabled = !loading && favoriteMode && favoriteHasMore && favoritePage < favoriteNumPages
        val total = if (favoriteTotal > 0) favoriteTotal else favoriteItems.size
        pageInfo.text = if (favoriteMode && favoriteItems.isNotEmpty()) "第 $favoritePage / $favoriteNumPages 页 · 已加载 ${favoriteItems.size} / 共 $total 条" else ""
    }

    private fun isLoggedIn(): Boolean = AppCore.cookies.hasCookie || AppCore.api.currentUser.isLogin

    private fun updateToolbar() {
        val selected = adapter.checked.size
        downloadButton.isEnabled = selected > 0 && !loading
        selectAllButton.text = if (adapter.currentList.isNotEmpty() && selected == adapter.currentList.size) "清空" else "全选"
        selectAllButton.isEnabled = adapter.currentList.isNotEmpty() && !loading
        refreshButton.isEnabled = !loading
        updatePager()
    }

    private fun toggleAll() {
        val all = adapter.currentList.isNotEmpty() && adapter.checked.size == adapter.currentList.size
        if (all) adapter.checked.clear()
        else adapter.currentList.filter { it.isPlayable }.forEach { adapter.checked.add(it.linkOrVideo) }
        adapter.notifyDataSetChanged()
        updateToolbar()
    }

    private fun downloadSelected() {
        val selected = adapter.selectedItems()
        if (selected.isEmpty()) { owner.toast("先勾选要下载的条目"); return }
        loading = true
        updateToolbar()
        owner.lifecycleScope.launch {
            var count = 0
            var failed = 0
            selected.forEachIndexed { i, item ->
                status.text = "正在创建下载任务 ${i + 1} / ${selected.size}…"
                try {
                    val tasks = QueuePlanner.fromLink(AppCore.api, item.linkOrVideo, false, false, AppCore.settings.codecPreference)
                    AppCore.queue.addTasks(tasks)
                    count += tasks.size
                } catch (e: Exception) { failed++ }
            }
            loading = false
            status.text = "已加入 $count 个任务" + if (failed > 0) "，$failed 条失败" else ""
            owner.toast("已加入 $count 个任务")
            if (count > 0) owner.openTasks()
            updateToolbar()
        }
    }
}
