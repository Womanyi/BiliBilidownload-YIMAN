package com.manyi.lianyinbilidown.ui

import android.content.Intent
import android.net.Uri
import android.view.Gravity
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.widget.AppCompatImageView
import com.manyi.lianyinbilidown.BuildConfig
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.model.humanBytes

class AboutPage(private val owner: MainActivity) : ScrollView(owner) {
    init {
        isFillViewport = true
        setBackgroundColor(owner.color(R.color.weilian_background))
        val content = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(18), owner.dp(18), owner.dp(18), owner.dp(28))
        }
        content.addView(section("关于"))
        content.addView(caption("关于涟音、关于作者，也关于每一份被认真收藏的喜欢").apply { setPadding(0, owner.dp(4), 0, owner.dp(14)) })

        val hero = owner.card(22f).apply {
            setContentPadding(owner.dp(18), owner.dp(18), owner.dp(18), owner.dp(18))
        }
        val heroRow = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val logo = AppCompatImageView(owner).apply {
            setImageResource(R.drawable.ic_app_logo)
            layoutParams = LinearLayout.LayoutParams(owner.dp(72), owner.dp(72))
        }
        val heroText = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(owner.dp(14), 0, 0, 0)
            addView(text("涟音 BiliDown", 23f, R.color.weilian_on_surface, true))
            addView(text("v${BuildConfig.VERSION_NAME}", 12f, R.color.weilian_primary).apply { setPadding(0, owner.dp(3), 0, 0) })
            addView(caption("ManYi（LuLu） · 独立开发").apply { setPadding(0, owner.dp(5), 0, 0) })
            addView(caption("womanyi2023@outlook.com").apply { setPadding(0, owner.dp(2), 0, 0) })
        }
        heroRow.addView(logo); heroRow.addView(heroText, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        hero.addView(heroRow)
        content.addView(hero, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { bottomMargin = owner.dp(12) })

        val tagline = owner.card(18f).apply { setContentPadding(owner.dp(16), owner.dp(14), owner.dp(16), owner.dp(14)) }
        val taglineContent = LinearLayout(owner).apply {
            orientation = LinearLayout.VERTICAL
            addView(text("把喜欢的画面与声音，轻轻收进记忆里♪", 15f, R.color.weilian_on_surface, true))
            addView(caption("支持视频 / 多 P / 番剧 / 电影，4K 与 Hi-Res 档位，直链导出、官方播放器预览、批量导入、封面 / 弹幕下载与稍后再看 / 收藏夹。").apply { setPadding(0, owner.dp(6), 0, 0) })
            addView(caption("手机版继续使用微涟 M3 设计语言，并保留桌面版全部功能。").apply { setPadding(0, owner.dp(4), 0, 0) })
        }
        tagline.addView(taglineContent)
        content.addView(tagline, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { bottomMargin = owner.dp(12) })

        content.addView(docRow("用户协议与免责声明", "agreement.md", R.drawable.ic_info))
        content.addView(docRow("更新日志", "changelog.md", R.drawable.ic_queue))
        content.addView(docRow("第三方开源许可", "licenses.md", R.drawable.ic_link))
        content.addView(docRow("使用说明 README", "readme.md", R.drawable.ic_download))
        content.addView(docRow("最近一次崩溃日志（排查用）", "crash", R.drawable.ic_info))

        val mail = owner.outlineButton("发送邮件给作者").apply {
            setOnClickListener {
                runCatching { owner.startActivity(Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:womanyi2023@outlook.com?subject=" + Uri.encode("关于 涟音 BiliDown Android")))) }
            }
        }
        val site = owner.outlineButton("访问哔哩哔哩").apply {
            setOnClickListener { runCatching { owner.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://www.bilibili.com"))) } }
        }
        val links = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; setPadding(0, owner.dp(10), 0, 0) }
        links.addView(mail, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        links.addView(site, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = owner.dp(8) })
        content.addView(links)

        content.addView(caption("与哔哩哔哩（Bilibili）官方无隶属关系；Bilibili 名称与商标归其权利人所有。下载内容版权归原作者与出品方所有，请仅用于个人学习、欣赏或合法备份。").apply {
            setPadding(0, owner.dp(18), 0, 0)
        })
        content.addView(text("© 2026 ManYi（LuLu） · 涟音 BiliDown v${BuildConfig.VERSION_NAME}", 11f, R.color.weilian_icon_muted).apply {
            setPadding(0, owner.dp(10), 0, 0)
        })
        addView(content)
    }

    private fun docRow(title: String, asset: String, icon: Int): android.view.View {
        val card = owner.card(16f).apply {
            setContentPadding(owner.dp(14), owner.dp(12), owner.dp(14), owner.dp(12))
            setOnClickListener { showDoc(title, asset) }
            isClickable = true
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { bottomMargin = owner.dp(8) }
        }
        val row = LinearLayout(owner).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        val ic = AppCompatImageView(owner).apply {
            setImageResource(icon)
            setColorFilter(owner.color(R.color.weilian_primary))
            layoutParams = LinearLayout.LayoutParams(owner.dp(22), owner.dp(22))
        }
        row.addView(ic)
        row.addView(text(title, 14f, R.color.weilian_on_surface, true).apply { setPadding(owner.dp(10), 0, 0, 0) }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        row.addView(text("›", 22f, R.color.weilian_icon_muted))
        card.addView(row)
        return card
    }

    private fun showDoc(title: String, asset: String) {
        val text = runCatching {
            if (asset == "crash") {
                val f = java.io.File(owner.filesDir, "crash-last.txt")
                if (f.exists()) f.readText() else "暂时没有崩溃记录。"
            } else {
                owner.assets.open("docs/$asset").bufferedReader().use { it.readText() }
            }
        }.getOrElse { "文档资源未找到：$asset" }
        val tv = TextView(owner).apply {
            this.text = text
            textSize = 12f
            setTextColor(owner.color(R.color.weilian_on_surface))
            setPadding(owner.dp(18), owner.dp(12), owner.dp(18), owner.dp(12))
            setLineSpacing(owner.dp(2).toFloat(), 1f)
        }
        val scroll = ScrollView(owner).apply { addView(tv) }
        AlertDialog.Builder(owner)
            .setTitle(title)
            .setView(scroll)
            .setPositiveButton("知道了") { d, _ -> d.dismiss() }
            .show()
    }

    fun onShown() { }
    fun onAuthChanged() { }
}
