package com.manyi.lianyinbilidown

import android.annotation.SuppressLint
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.webkit.CookieManager
import android.webkit.WebView
import android.webkit.WebViewClient
import android.view.Gravity
import android.view.ViewGroup
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.lifecycleScope
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.CookieParser
import com.manyi.lianyinbilidown.ui.caption
import com.manyi.lianyinbilidown.ui.color
import com.manyi.lianyinbilidown.ui.dp
import com.manyi.lianyinbilidown.ui.outlineButton
import com.manyi.lianyinbilidown.ui.primaryButton
import com.manyi.lianyinbilidown.ui.roundedBg
import com.manyi.lianyinbilidown.ui.section
import kotlinx.coroutines.launch

class LoginActivity : AppCompatActivity() {
    private lateinit var webView: WebView
    private lateinit var status: TextView
    private val handler = Handler(Looper.getMainLooper())
    private var checking = false
    private var finished = false
    private val poll = object : Runnable {
        override fun run() {
            if (finished) return
            checkCookies(false)
            handler.postDelayed(this, 1600)
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(color(R.color.weilian_background))
            setPadding(dp(16), dp(10), dp(16), dp(12))
        }
        val top = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        val back = uiKitBackButton()
        back.setOnClickListener { finish() }
        top.addView(back)
        top.addView(section("登录哔哩哔哩").apply { setPadding(dp(6), 0, 0, 0) }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        status = caption("登录成功后会自动识别并加密保存，仅保存在本机。")
        root.addView(top)
        root.addView(status, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = dp(4); bottomMargin = dp(8) })

        webView = WebView(this).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            settings.databaseEnabled = true
            settings.mixedContentMode = android.webkit.WebSettings.MIXED_CONTENT_NEVER_ALLOW
            CookieManager.getInstance().setAcceptCookie(true)
            CookieManager.getInstance().setAcceptThirdPartyCookies(this, true)
            webViewClient = object : WebViewClient() {
                override fun onPageFinished(view: WebView?, url: String?) {
                    super.onPageFinished(view, url)
                    status.text = "请在上方网页扫码或输入账号密码，登录后会自动回到涟音。"
                    checkCookies(false)
                }
            }
        }
        root.addView(webView)

        val actions = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.END
            setPadding(0, dp(10), 0, 0)
        }
        val paste = outlineButton("粘贴 Cookie")
        paste.setOnClickListener { showPasteDialog() }
        val done = primaryButton("完成登录")
        done.setOnClickListener { checkCookies(true) }
        actions.addView(paste)
        actions.addView(done, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { marginStart = dp(8) })
        root.addView(actions)
        setContentView(root)
        webView.loadUrl("https://passport.bilibili.com/login")
        handler.postDelayed(poll, 1200)
    }

    private fun uiKitBackButton() = com.google.android.material.button.MaterialButton(this, null, com.google.android.material.R.attr.materialIconButtonStyle).apply {
        setIconResource(R.drawable.ic_back)
        iconSize = dp(22)
        setIconTintResource(R.color.weilian_on_surface)
        minWidth = dp(38); minHeight = dp(38)
        backgroundTintList = android.content.res.ColorStateList.valueOf(Color.TRANSPARENT)
        insetTop = 0; insetBottom = 0
    }

    private fun readCookie(): String {
        val cm = CookieManager.getInstance()
        val all = buildString {
            append(cm.getCookie("https://www.bilibili.com").orEmpty())
            append("; ")
            append(cm.getCookie("https://passport.bilibili.com").orEmpty())
        }
        return CookieParser.fromWebCookie(all)
    }

    private fun checkCookies(manual: Boolean) {
        if (checking || finished) return
        val cookie = readCookie()
        if (cookie.isBlank()) {
            if (manual) status.text = "还没有检测到登录信息，请先在网页中完成登录。"
            return
        }
        checking = true
        status.text = "已检测到登录信息，正在验证账号…"
        lifecycleScope.launch {
            try {
                val profile = AppCore.api.validateCookie(cookie)
                if (profile.isLogin) {
                    AppCore.cookies.save(cookie, profile.name)
                    CookieManager.getInstance().flush()
                    status.text = "登录成功：${profile.name}，正在返回…"
                    finished = true
                    setResult(RESULT_OK, Intent().putExtra("name", profile.name))
                    finish()
                } else status.text = "Cookie 已失效或未完成登录，请重试。"
            } catch (e: Exception) {
                status.text = "验证失败：${e.message}"
            } finally { checking = false }
        }
    }

    private fun showPasteDialog() {
        val ctx = this
        val edit = EditText(ctx).apply {
            hint = "SESSDATA=...; bili_jct=...; DedeUserID=..."
            minLines = 4
            maxLines = 10
            setTextColor(color(R.color.weilian_on_surface))
            setHintTextColor(color(R.color.weilian_icon_muted))
            background = ctx.roundedBg(color(R.color.weilian_surface_variant), 12f, color(R.color.weilian_outline))
            setPadding(dp(12), dp(10), dp(12), dp(10))
        }
        AlertDialog.Builder(ctx)
            .setTitle("粘贴 Cookie")
            .setMessage("从浏览器复制 Cookie 或粘贴 cookies.txt 内容，需包含 SESSDATA。")
            .setView(edit)
            .setNegativeButton("取消", null)
            .setPositiveButton("验证并登录") { _, _ ->
                val cookie = CookieParser.normalize(edit.text.toString())
                if (cookie.isBlank()) { status.text = "没有识别到 SESSDATA，请检查内容。"; return@setPositiveButton }
                lifecycleScope.launch {
                    try {
                        val p = AppCore.api.validateCookie(cookie)
                        if (p.isLogin) {
                            AppCore.cookies.save(cookie, p.name)
                            finished = true
                            setResult(RESULT_OK, Intent().putExtra("name", p.name))
                            finish()
                        } else status.text = "这个 Cookie 不是有效登录态。"
                    } catch (e: Exception) { status.text = "验证失败：${e.message}" }
                }
            }
            .show()
    }

    override fun onDestroy() {
        handler.removeCallbacks(poll)
        runCatching { webView.destroy() }
        super.onDestroy()
    }
}
