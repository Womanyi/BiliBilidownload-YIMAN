package com.manyi.lianyinbilidown

import android.annotation.SuppressLint
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.view.Gravity
import android.view.ViewGroup
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import com.manyi.lianyinbilidown.ui.color
import com.manyi.lianyinbilidown.ui.dp
import com.manyi.lianyinbilidown.ui.iconButton
import com.manyi.lianyinbilidown.ui.section
import com.manyi.lianyinbilidown.ui.outlineButton

class PreviewActivity : AppCompatActivity() {
    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val bvid = intent.getStringExtra("bvid").orEmpty()
        val aid = intent.getLongExtra("aid", 0)
        val cid = intent.getLongExtra("cid", 0)
        val epId = intent.getIntExtra("epId", 0)
        val page = intent.getIntExtra("page", 1)
        val title = intent.getStringExtra("title").orEmpty()
        val params = mutableListOf<String>()
        if (bvid.isNotBlank()) params.add("bvid=" + Uri.encode(bvid))
        if (aid > 0) params.add("aid=$aid")
        if (cid > 0) params.add("cid=$cid")
        if (epId > 0) params.add("ep_id=$epId")
        if (page > 1) params.add("p=$page")
        params.addAll(listOf("autoplay=1", "high_quality=1", "danmaku=0", "as_wide=1"))
        val url = "https://player.bilibili.com/player.html?" + params.joinToString("&")

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(color(R.color.weilian_background))
            setPadding(dp(8), dp(8), dp(8), dp(8))
        }
        val top = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        val close = iconButton(R.drawable.ic_close)
        close.setOnClickListener { finish() }
        top.addView(close)
        top.addView(section(if (title.isBlank()) "预览播放" else title).apply {
            setPadding(dp(8), 0, dp(8), 0)
            maxLines = 1
            ellipsize = android.text.TextUtils.TruncateAt.END
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        root.addView(top)
        val web = WebView(this).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            settings.mediaPlaybackRequiresUserGesture = false
            webViewClient = WebViewClient()
            loadUrl(url)
        }
        root.addView(web)
        val open = outlineButton("在浏览器打开")
        open.setOnClickListener {
            runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url))) }
        }
        root.addView(open, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = dp(8) })
        setContentView(root)
    }
}
