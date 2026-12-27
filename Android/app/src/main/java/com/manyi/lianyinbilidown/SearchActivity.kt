package com.manyi.lianyinbilidown

import android.content.Intent
import android.os.Bundle
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.ui.SearchAdapter
import com.manyi.lianyinbilidown.ui.caption
import com.manyi.lianyinbilidown.ui.color
import com.manyi.lianyinbilidown.ui.colorState
import com.manyi.lianyinbilidown.ui.dp
import com.manyi.lianyinbilidown.ui.iconButton
import com.manyi.lianyinbilidown.ui.outlineButton
import com.manyi.lianyinbilidown.ui.primaryButton
import com.manyi.lianyinbilidown.ui.roundedBg
import com.manyi.lianyinbilidown.ui.section
import com.manyi.lianyinbilidown.ui.text
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/** 搜索 B 站视频 / 番剧：支持关键词、类型切换、上一页 / 下一页翻页与一键解析。 */
class SearchActivity : AppCompatActivity() {
    private lateinit var input: EditText
    private lateinit var clearButton: View
    private lateinit var typeVideo: com.google.android.material.button.MaterialButton
    private lateinit var typeBangumi: com.google.android.material.button.MaterialButton
    private lateinit var status: TextView
    private lateinit var adapter: SearchAdapter
    private lateinit var emptyView: TextView
    private lateinit var prevButton: com.google.android.material.button.MaterialButton
    private lateinit var nextButton: com.google.android.material.button.MaterialButton
    private lateinit var pageInfo: TextView
    private lateinit var pagerRow: LinearLayout
    private var searchType = "video"
    private var page = 1
    private var numPages = 1
    private var total = 0
    private var loading = false
    private var job: Job? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.statusBarColor = color(R.color.weilian_background)
        window.navigationBarColor = color(R.color.weilian_nav_bg)
        val night = (resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) ==
                android.content.res.Configuration.UI_MODE_NIGHT_YES
        WindowInsetsControllerCompat(window, window.decorView).apply {
            isAppearanceLightStatusBars = !night
            isAppearanceLightNavigationBars = !night
        }

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(color(R.color.weilian_background))
            setPadding(dp(16), dp(10), dp(16), dp(10))
        }
        val top = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val back = iconButton(R.drawable.ic_back)
        back.setOnClickListener { finish() }
        top.addView(back)
        top.addView(section("搜索 B 站视频 / 番剧").apply { setPadding(dp(8), 0, 0, 0) }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        root.addView(top)

        val searchRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(10), 0, 0)
        }
        input = EditText(this).apply {
            hint = "输入关键词，例如：凡人修仙传"
            textSize = 14f
            setTextColor(color(R.color.weilian_on_surface))
            setHintTextColor(color(R.color.weilian_icon_muted))
            background = roundedBg(color(R.color.weilian_surface_variant), 13f, color(R.color.weilian_outline))
            setPadding(dp(13), dp(11), dp(13), dp(11))
            maxLines = 2
            imeOptions = EditorInfo.IME_ACTION_SEARCH
            setOnEditorActionListener { _, actionId, _ ->
                if (actionId == EditorInfo.IME_ACTION_SEARCH) { doSearch(1); true } else false
            }
        }
        clearButton = iconButton(R.drawable.ic_close).apply {
            visibility = View.GONE
            contentDescription = "清空搜索关键词"
            setOnClickListener { input.setText("") }
        }
        val searchButton = primaryButton("搜索", R.drawable.ic_search).apply {
            setOnClickListener { doSearch(1) }
        }
        searchRow.addView(input, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        searchRow.addView(clearButton, LinearLayout.LayoutParams(dp(42), dp(44)).apply { marginStart = dp(6) })
        searchRow.addView(searchButton, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, dp(44)).apply { marginStart = dp(6) })
        root.addView(searchRow)
        input.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) { clearButton.visibility = if (s.isNullOrEmpty()) View.GONE else View.VISIBLE }
        })

        val typeRow = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL; setPadding(0, dp(8), 0, 0) }
        typeVideo = outlineButton("视频")
        typeBangumi = outlineButton("番剧")
        listOf(typeVideo, typeBangumi).forEachIndexed { i, b ->
            b.textSize = 13f
            b.minHeight = dp(36); b.minimumHeight = dp(36)
            b.setOnClickListener {
                val newType = if (i == 0) "video" else "bangumi"
                if (searchType != newType) {
                    searchType = newType
                    updateTypeTabs()
                    if (input.text.toString().trim().isNotEmpty()) doSearch(1)
                }
            }
            typeRow.addView(b, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { if (i > 0) marginStart = dp(8) })
        }
        root.addView(typeRow)

        status = caption("输入关键词开始搜索；未登录也可以搜索，若提示 412 请稍等几秒再试或先登录。").apply {
            setPadding(dp(2), dp(8), dp(2), dp(6))
        }
        root.addView(status)

        val frame = FrameLayout(this).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        adapter = SearchAdapter { item -> openResult(item.link) }
        val list = RecyclerView(this).apply {
            layoutManager = LinearLayoutManager(this@SearchActivity)
            adapter = this@SearchActivity.adapter
            setPadding(0, dp(4), 0, dp(8))
            clipToPadding = false
        }
        frame.addView(list, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        emptyView = text("输入关键词，开始寻找想收藏的视频或番剧吧♪", 14f, R.color.weilian_on_surface_variant).apply {
            gravity = Gravity.CENTER
            setPadding(dp(20), dp(20), dp(20), dp(20))
        }
        frame.addView(emptyView, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        root.addView(frame)

        pagerRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            visibility = View.GONE
            setPadding(0, dp(4), 0, 0)
        }
        prevButton = outlineButton("上一页").apply {
            textSize = 12f; minHeight = dp(36); minimumHeight = dp(36)
            setOnClickListener { if (!loading && page > 1) doSearch(page - 1) }
        }
        nextButton = outlineButton("下一页").apply {
            textSize = 12f; minHeight = dp(36); minimumHeight = dp(36)
            setOnClickListener { if (!loading && page < numPages) doSearch(page + 1) }
        }
        pageInfo = caption("").apply { gravity = Gravity.CENTER }
        pagerRow.addView(prevButton, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        pagerRow.addView(pageInfo, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1.8f))
        pagerRow.addView(nextButton, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = dp(6) })
        root.addView(pagerRow)

        setContentView(root)
        updateTypeTabs()
        updatePager()
    }

    private fun updateTypeTabs() {
        typeVideo.backgroundTintList = colorState(if (searchType == "video") R.color.weilian_primary else R.color.weilian_surface)
        typeVideo.setTextColor(color(if (searchType == "video") R.color.weilian_on_primary else R.color.weilian_on_surface))
        typeBangumi.backgroundTintList = colorState(if (searchType == "bangumi") R.color.weilian_primary else R.color.weilian_surface)
        typeBangumi.setTextColor(color(if (searchType == "bangumi") R.color.weilian_on_primary else R.color.weilian_on_surface))
    }

    private fun updatePager() {
        pagerRow.visibility = if (page > 0 && (adapter.itemCount > 0 || total > 0)) View.VISIBLE else View.GONE
        prevButton.isEnabled = !loading && page > 1
        nextButton.isEnabled = !loading && page < numPages
        pageInfo.text = if (total > 0 || adapter.itemCount > 0) "第 $page / $numPages 页 · 共 $total 条" else ""
    }

    private fun doSearch(targetPage: Int) {
        val keyword = input.text.toString().trim()
        if (keyword.isEmpty()) {
            status.text = "请先输入要搜索的关键词。"
            status.setTextColor(color(R.color.weilian_warning))
            return
        }
        job?.cancel()
        val type = searchType
        job = lifecycleScope.launch {
            loading = true
            status.setTextColor(color(R.color.weilian_on_surface_variant))
            status.text = "正在搜索「$keyword」第 $targetPage 页…"
            updatePager()
            try {
                val result = AppCore.api.search(keyword, type, targetPage)
                if (!isActive) return@launch
                page = result.page
                numPages = result.numPages.coerceAtLeast(1)
                total = result.total
                adapter.submitList(result.items)
                emptyView.visibility = if (result.items.isEmpty()) View.VISIBLE else View.GONE
                emptyView.text = if (result.items.isEmpty()) "没有找到相关结果，换个关键词试试吧♪" else ""
                val typeName = if (type == "video") "视频" else "番剧"
                status.text = if (result.items.isEmpty()) "没有找到「$keyword」相关的$typeName。" else "搜索「$keyword」· $typeName · 第 $page / $numPages 页 · 共 $total 条"
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                status.setTextColor(color(R.color.weilian_error))
                status.text = "搜索失败：${e.message}"
                emptyView.visibility = if (adapter.itemCount == 0) View.VISIBLE else View.GONE
                emptyView.text = "搜索失败\n${e.message}"
            } finally {
                loading = false
                updatePager()
            }
        }
    }

    private fun openResult(link: String) {
        if (link.isBlank()) return
        val intent = Intent(this, MainActivity::class.java).apply {
            addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP)
            putExtra("open_link", link)
        }
        startActivity(intent)
        finish()
    }

    override fun onDestroy() {
        job?.cancel()
        super.onDestroy()
    }
}
