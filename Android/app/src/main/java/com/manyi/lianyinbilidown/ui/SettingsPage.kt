package com.manyi.lianyinbilidown.ui

import android.graphics.Color
import android.view.Gravity
import android.view.ViewGroup
import android.widget.CheckBox
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.SeekBar
import android.widget.Spinner
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatDelegate
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.CookieParser

class SettingsPage(private val owner: MainActivity) : ScrollView(owner) {
    private val folderValue = owner.caption("")
    private val accountValue = owner.caption("")
    private val concurrencyValue = owner.text("2 个任务", 13f, R.color.weilian_on_surface, true)
    private val segmentsValue = owner.text("16 段", 13f, R.color.weilian_on_surface, true)
    private val concurrency = SeekBar(owner).apply { max = 3; progress = 1 }
    private val segments = SeekBar(owner).apply { max = 60; progress = 12 }
    private val codec = owner.spinner(listOf("自动（HEVC 优先）", "HEVC", "AVC", "AV1"))
    private val template = field("文件名模板", "{title} [{quality}]")
    private val theme = owner.spinner(listOf("跟随系统", "浅色", "深色"))
    private val proxyMode = owner.spinner(listOf("跟随系统代理", "不使用代理", "自定义代理"))
    private val proxyUrl = field("代理地址", "http://127.0.0.1:7890")

    init {
        isFillViewport = true
        setBackgroundColor(owner.color(R.color.weilian_background))
        val content = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(18), owner.dp(18), owner.dp(28))
        }
        content.addView(section("设置"))
        content.addView(caption("把下载习惯调成你喜欢的样子；设置保存在本机。").apply { setPadding(0, owner.dp(4), 0, owner.dp(12)) })

        // 账号
        val accountCard = card("B 站账号")
        accountValue.text = "未登录 · 登录后可访问高清档位、稍后再看和收藏夹"
        accountCard.addView(accountValue, cardParams(0, owner.dp(4)))
        val loginRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val login = owner.primaryButton("登录 / 粘贴 Cookie")
        login.setOnClickListener { owner.showLogin() }
        val cookieFile = owner.outlineButton("导入 cookies.txt")
        cookieFile.setOnClickListener { owner.pickCookieFile() }
        val logout = owner.outlineButton("退出")
        logout.setOnClickListener {
            AppCore.cookies.clear(); refresh(); owner.updateAccountChip(); owner.toast("已退出登录")
        }
        loginRow.addView(login, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        loginRow.addView(cookieFile, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(8) })
        loginRow.addView(logout, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { marginStart = owner.dp(8) })
        accountCard.addView(loginRow, cardParams(owner.dp(10), 0))
        content.addView(accountCard, cardParams(0, owner.dp(10)))

        // 下载目录
        val folderCard = card("下载目录")
        folderValue.text = AppCore.outputStore.targetLabel()
        folderCard.addView(folderValue, cardParams(0, owner.dp(4)))
        val folderRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL }
        folderRow.addView(owner.outlineButton("选择文件夹").apply {
            setOnClickListener { owner.pickDownloadTree() }
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        folderRow.addView(owner.outlineButton("恢复默认").apply {
            setOnClickListener {
                AppCore.settings.downloadTreeUri = null
                AppCore.settings.customDownloadLabel = null
                refresh(); owner.toast("已恢复默认下载目录")
            }
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(8) })
        folderCard.addView(folderRow, cardParams(owner.dp(10), 0))
        content.addView(folderCard, cardParams(0, owner.dp(10)))

        // 下载参数
        val downloadCard = card("下载参数")
        val concRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        concRow.addView(textInline("同时下载任务"), LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        concRow.addView(concurrencyValue)
        downloadCard.addView(concRow, cardParams(0, 0))
        downloadCard.addView(concurrency, cardParams(0, owner.dp(6)))
        val segRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        segRow.addView(textInline("分段下载线程（4–64）"), LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        segRow.addView(segmentsValue)
        downloadCard.addView(segRow, cardParams(0, 0))
        downloadCard.addView(segments, cardParams(0, owner.dp(6)))
        downloadCard.addView(labeledField("默认视频编码偏好", codec), cardParams(0, owner.dp(4)))
        downloadCard.addView(template, cardParams(owner.dp(10), 0))
        content.addView(downloadCard, cardParams(0, owner.dp(10)))

        // 主题与网络
        val appearanceCard = card("外观与网络")
        appearanceCard.addView(labeledField("主题模式", theme), cardParams(0, owner.dp(4)))
        appearanceCard.addView(labeledField("网络代理", proxyMode), cardParams(owner.dp(8), owner.dp(4)))
        appearanceCard.addView(proxyUrl, cardParams(0, 0))
        content.addView(appearanceCard, cardParams(0, owner.dp(10)))

        val save = owner.primaryButton("保存设置")
        save.setOnClickListener { saveSettings() }
        content.addView(save, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = owner.dp(6) })

        val footer = owner.caption("版本 v" + com.manyi.lianyinbilidown.BuildConfig.VERSION_NAME + " · 作者 ManYi（LuLu） · womanyi2023@outlook.com").apply {
            gravity = Gravity.CENTER
            setPadding(0, owner.dp(18), 0, 0)
        }
        content.addView(footer)
        addView(content)

        concurrency.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(sb: SeekBar?, progress: Int, fromUser: Boolean) { concurrencyValue.text = "${progress + 1} 个任务" }
            override fun onStartTrackingTouch(sb: SeekBar?) {}
            override fun onStopTrackingTouch(sb: SeekBar?) {}
        })
        segments.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(sb: SeekBar?, progress: Int, fromUser: Boolean) { segmentsValue.text = "${progress + 4} 段" }
            override fun onStartTrackingTouch(sb: SeekBar?) {}
            override fun onStopTrackingTouch(sb: SeekBar?) {}
        })
        theme.setSelection(AppCore.settings.themeMode.coerceIn(0, 2))
        proxyMode.setSelection(when (AppCore.settings.proxyMode) { "none" -> 1; "custom" -> 2; else -> 0 })
        codec.setSelection(when (AppCore.settings.codecPreference) { "HEVC" -> 1; "AVC" -> 2; "AV1" -> 3; else -> 0 })
        concurrency.progress = AppCore.settings.maxConcurrent - 1
        segments.progress = AppCore.settings.segments - 4
        proxyUrl.text?.clear(); proxyUrl.text?.append(AppCore.settings.proxyUrl)
        template.text?.clear(); template.text?.append(AppCore.settings.fileNameTemplate)
        refresh()
    }

    fun refresh() {
        folderValue.text = AppCore.outputStore.targetLabel()
        val p = AppCore.api.currentUser
        accountValue.text = if (AppCore.cookies.hasCookie && p.isLogin)
            "已登录：${p.name}  ·  LV${p.level}" + if (p.isVip) "  ·  大会员" else ""
        else "未登录 · 登录后可访问高清档位、稍后再看和收藏夹"
    }

    private fun saveSettings() {
        AppCore.settings.maxConcurrent = concurrency.progress + 1
        AppCore.settings.segments = segments.progress + 4
        AppCore.settings.codecPreference = when (codec.selectedItemPosition) { 1 -> "HEVC"; 2 -> "AVC"; 3 -> "AV1"; else -> "自动" }
        AppCore.settings.fileNameTemplate = template.text.toString().ifBlank { "{title} [{quality}]" }
        AppCore.settings.proxyMode = when (proxyMode.selectedItemPosition) { 1 -> "none"; 2 -> "custom"; else -> "system" }
        AppCore.settings.proxyUrl = proxyUrl.text.toString().trim()
        if (AppCore.settings.proxyMode == "custom" && !AppCore.settings.proxyUrl.startsWith("http")) {
            owner.toast("自定义代理需以 http:// 或 https:// 开头"); return
        }
        val oldTheme = AppCore.settings.themeMode
        AppCore.settings.themeMode = theme.selectedItemPosition
        AppCore.queue.onConcurrencyChanged()
        owner.toast("设置已保存")
        if (oldTheme != AppCore.settings.themeMode) {
            AppCompatDelegate.setDefaultNightMode(
                when (AppCore.settings.themeMode) {
                    1 -> AppCompatDelegate.MODE_NIGHT_NO
                    2 -> AppCompatDelegate.MODE_NIGHT_YES
                    else -> AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
                }
            )
            owner.recreate()
        }
        refresh()
    }

    private fun card(title: String): LinearLayout {
        val c = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(15), owner.dp(14), owner.dp(15), owner.dp(14))
            background = owner.roundedBg(owner.color(R.color.weilian_surface), 18f, owner.color(R.color.weilian_outline))
        }
        c.addView(text(title, 15f, R.color.weilian_on_background, true), LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        return c
    }

    private fun cardParams(top: Int = 0, bottom: Int = 0): LinearLayout.LayoutParams =
        LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
            topMargin = top; this.bottomMargin = bottom
        }

    private fun textInline(s: String): TextView = text(s, 13f, R.color.weilian_on_surface_variant)

    private fun field(hint: String, default: String): EditText = EditText(owner).apply {
        this.hint = hint
        setText(default)
        textSize = 13f
        setTextColor(owner.color(R.color.weilian_on_surface))
        setHintTextColor(owner.color(R.color.weilian_icon_muted))
        background = owner.roundedBg(owner.color(R.color.weilian_surface_variant), 12f, owner.color(R.color.weilian_outline))
        setPadding(owner.dp(12), owner.dp(10), owner.dp(12), owner.dp(10))
        isSingleLine = true
    }

    fun onShown() { refresh() }
    fun onAuthChanged() { refresh() }
}
