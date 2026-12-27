package com.manyi.lianyinbilidown

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.DocumentsContract
import android.provider.MediaStore
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.result.IntentSenderRequest
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.widget.AppCompatImageView
import androidx.core.content.ContextCompat
import androidx.core.content.FileProvider
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.updatePadding
import androidx.documentfile.provider.DocumentFile
import androidx.lifecycle.lifecycleScope
import com.google.android.material.button.MaterialButton
import com.google.android.material.card.MaterialCardView
import com.manyi.lianyinbilidown.data.AppCore
import com.manyi.lianyinbilidown.data.CookieParser
import com.manyi.lianyinbilidown.data.DownloadTask
import com.manyi.lianyinbilidown.data.TaskStatus
import com.manyi.lianyinbilidown.model.Episode
import com.manyi.lianyinbilidown.model.MediaInfo
import com.manyi.lianyinbilidown.ui.AboutPage
import com.manyi.lianyinbilidown.ui.DownloadPage
import com.manyi.lianyinbilidown.ui.DownloadedFilesPage
import com.manyi.lianyinbilidown.ui.LibraryPage
import com.manyi.lianyinbilidown.ui.SettingsPage
import com.manyi.lianyinbilidown.ui.TasksPage
import com.manyi.lianyinbilidown.ui.color
import com.manyi.lianyinbilidown.ui.colorState
import com.manyi.lianyinbilidown.ui.caption
import com.manyi.lianyinbilidown.ui.dp
import com.manyi.lianyinbilidown.ui.outlineButton
import com.manyi.lianyinbilidown.ui.roundedBg
import com.manyi.lianyinbilidown.ui.section
import com.manyi.lianyinbilidown.ui.text
import kotlinx.coroutines.launch
import java.io.File

class MainActivity : AppCompatActivity() {
    lateinit var downloadPage: DownloadPage
        private set
    lateinit var tasksPage: TasksPage
        private set
    lateinit var downloadedFilesPage: DownloadedFilesPage
        private set
    lateinit var libraryPage: LibraryPage
        private set
    lateinit var settingsPage: SettingsPage
        private set
    lateinit var aboutPage: AboutPage
        private set

    private lateinit var pageHost: FrameLayout
    private lateinit var accountButton: MaterialButton
    private lateinit var navHost: LinearLayout
    private val navItems = mutableListOf<LinearLayout>()
    private val navIcons = mutableListOf<ImageView>()
    private val navLabels = mutableListOf<TextView>()
    private var current = 0

    private val pages: List<View>
        get() = listOf(downloadPage, tasksPage, downloadedFilesPage, libraryPage, settingsPage, aboutPage)

    private val treeLauncher = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri != null) {
            runCatching {
                contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION)
            }
            AppCore.settings.downloadTreeUri = uri.toString()
            AppCore.settings.customDownloadLabel = DocumentFile.fromTreeUri(this, uri)?.name ?: uri.toString()
            toast("下载目录已保存")
            settingsPage.refresh()
        }
    }

    private val cacheTreeLauncher = registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri != null) {
            runCatching {
                contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            AppCore.settings.cacheTreeUri = uri.toString()
            AppCore.settings.cacheTreeLabel = DocumentFile.fromTreeUri(this, uri)?.name ?: uri.toString()
            toast("B 站缓存目录已保存")
            downloadPage.refreshLocalCache()
        }
    }

    private val cookieLauncher = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@registerForActivityResult
        runCatching {
            val text = contentResolver.openInputStream(uri)?.bufferedReader()?.use { it.readText() }.orEmpty()
            val cookie = CookieParser.normalize(text)
            if (cookie.isBlank()) { toast("没有识别到 SESSDATA"); return@runCatching }
            lifecycleScope.launch {
                try {
                    val p = AppCore.api.validateCookie(cookie)
                    if (p.isLogin) {
                        AppCore.cookies.save(cookie, p.name)
                        updateAccountChip()
                        toast("已登录：${p.name}")
                        notifyAuthChanged()
                    } else toast("Cookie 已失效")
                } catch (e: Exception) { toast("导入失败：${e.message}") }
            }
        }.onFailure { toast("读取文件失败：${it.message}") }
    }

    private val loginLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        if (result.resultCode == RESULT_OK) {
            updateAccountChip()
            notifyAuthChanged()
            toast("登录成功")
        }
    }

    private val notificationLauncher = registerForActivityResult(ActivityResultContracts.RequestPermission()) { }

    private val mediaPermissionLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { _ ->
        runCatching {
            downloadPage.refreshLocalSummary()
            if (current == 2) downloadedFilesPage.onShown()
        }.onFailure { toast("刷新已下载列表失败：${it.message}") }
    }

    private var pendingDeleteDone: (() -> Unit)? = null
    private val deleteConsentLauncher = registerForActivityResult(ActivityResultContracts.StartIntentSenderForResult()) { result ->
        val done = pendingDeleteDone
        pendingDeleteDone = null
        if (result.resultCode == RESULT_OK) done?.invoke() else toast("已取消删除")
    }

    /**
     * 返回仍缺少的媒体读取权限：Android 13+ 使用 READ_MEDIA_*，Android 10–12 使用 READ_EXTERNAL_STORAGE；
     * Android 7.1–9 读取应用专属目录不需要权限，返回空数组。任何异常都按“无缺失”处理，避免影响页面打开。
     */
    fun missingMediaPermissions(): Array<String> = runCatching {
        val needed = when {
            Build.VERSION.SDK_INT >= 33 -> listOf(Manifest.permission.READ_MEDIA_VIDEO, Manifest.permission.READ_MEDIA_AUDIO, Manifest.permission.READ_MEDIA_IMAGES)
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q -> listOf(Manifest.permission.READ_EXTERNAL_STORAGE)
            else -> emptyList()
        }
        needed.filter { ContextCompat.checkSelfPermission(this, it) != PackageManager.PERMISSION_GRANTED }.toTypedArray()
    }.getOrDefault(emptyArray())

    /** 仅在用户点击「授权读取历史文件」时申请权限，不在打开「已下载」页时自动弹出。 */
    fun requestMediaReadPermission() {
        val missing = missingMediaPermissions()
        if (missing.isEmpty()) {
            if (current == 2) downloadedFilesPage.onShown()
            return
        }
        runCatching { mediaPermissionLauncher.launch(missing) }
            .onFailure { toast("申请权限失败：${it.message}") }
    }

    /** 对非本应用创建的历史媒体文件（如重装后 owner 为 NULL），Android 11+ 需通过系统确认框删除。 */
    fun requestDeleteFile(uri: Uri, onDeleted: () -> Unit) {
        if (Build.VERSION.SDK_INT >= 30 && uri.authority == MediaStore.AUTHORITY) {
            runCatching {
                val pending = MediaStore.createDeleteRequest(contentResolver, listOf(uri))
                pendingDeleteDone = onDeleted
                deleteConsentLauncher.launch(IntentSenderRequest.Builder(pending.intentSender).build())
            }.onFailure { toast("删除失败：${it.message}") }
            return
        }
        toast("删除失败：文件可能已不存在或没有权限")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(color(R.color.weilian_background))
        }

        val topBar = buildTopBar()
        pageHost = FrameLayout(this).apply {
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        downloadPage = DownloadPage(this)
        tasksPage = TasksPage(this)
        downloadedFilesPage = DownloadedFilesPage(this)
        libraryPage = LibraryPage(this)
        settingsPage = SettingsPage(this)
        aboutPage = AboutPage(this)
        pages.forEach { p ->
            pageHost.addView(p, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        }
        navHost = buildNav()
        root.addView(topBar)
        root.addView(pageHost)
        root.addView(navHost)
        setContentView(root)

        ViewCompat.setOnApplyWindowInsetsListener(root) { _, insets ->
            val bars = insets.getInsets(WindowInsetsCompat.Type.systemBars())
            topBar.updatePadding(top = bars.top)
            navHost.updatePadding(bottom = bars.bottom)
            insets
        }
        showPage(0)
        updateAccountChip()
        if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            notificationLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
        }
        lifecycleScope.launch { refreshAccount() }
        handleIntent(intent)
    }

    override fun onNewIntent(intent: Intent?) {
        super.onNewIntent(intent)
        intent?.let { setIntent(it); handleIntent(it) }
    }

    private fun handleIntent(intent: Intent) {
        val link = intent.getStringExtra("open_link")
        if (!link.isNullOrBlank()) {
            showPage(0)
            downloadPage.openLink(link)
            intent.removeExtra("open_link")
        } else if (intent.getBooleanExtra("open_tasks", false)) showPage(1)
    }

    private fun buildTopBar(): LinearLayout {
        val bar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(18), dp(8), dp(14), dp(6))
            setBackgroundColor(color(R.color.weilian_background))
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        val icon = AppCompatImageView(this).apply {
            setImageResource(R.drawable.ic_app_logo)
            layoutParams = LinearLayout.LayoutParams(dp(34), dp(34))
        }
        val brand = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(9), 0, 0, 0)
            addView(section("涟音 BiliDown").apply { textSize = 18f })
            addView(caption("把喜欢的画面与声音，轻轻收进记忆里"))
        }
        accountButton = outlineButton("登录").apply {
            textSize = 12f
            minHeight = dp(36); minimumHeight = dp(36)
            setPadding(dp(12), 0, dp(12), 0)
            setOnClickListener { onAccountClick() }
        }
        bar.addView(icon)
        bar.addView(brand, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        bar.addView(accountButton)
        return bar
    }

    private fun buildNav(): LinearLayout {
        val wrap = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = roundedBg(color(R.color.weilian_nav_bg), 0f)
        }
        wrap.addView(View(this).apply { setBackgroundColor(color(R.color.weilian_outline)); layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(1)) })
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            setPadding(dp(8), dp(7), dp(8), dp(8))
        }
        val entries = listOf(
            Triple("下载", R.drawable.ic_download, 0),
            Triple("任务", R.drawable.ic_queue, 1),
            Triple("已下载", R.drawable.ic_folder, 2),
            Triple("稍后再看", R.drawable.ic_star, 3),
            Triple("设置", R.drawable.ic_settings, 4),
            Triple("关于", R.drawable.ic_info, 5),
        )
        entries.forEach { (label, iconRes, index) ->
            val item = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER
                setPadding(dp(2), dp(6), dp(2), dp(5))
                layoutParams = LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
                setOnClickListener { showPage(index) }
            }
            val icon = AppCompatImageView(this).apply {
                setImageResource(iconRes)
                layoutParams = LinearLayout.LayoutParams(dp(23), dp(23))
            }
            val txt = text(label, 10f, R.color.weilian_on_surface_variant).apply {
                gravity = Gravity.CENTER
                setPadding(0, dp(3), 0, 0)
            }
            item.addView(icon); item.addView(txt)
            row.addView(item)
            navItems.add(item); navIcons.add(icon); navLabels.add(txt)
        }
        wrap.addView(row)
        return wrap
    }

    private fun showPage(index: Int) {
        current = index
        pages.forEachIndexed { i, p -> p.visibility = if (i == index) View.VISIBLE else View.GONE }
        navItems.forEachIndexed { i, item ->
            val selected = i == index
            item.background = if (selected) roundedBg(color(R.color.weilian_nav_selected), 14f) else null
            navIcons[i].setColorFilter(color(if (selected) R.color.weilian_primary else R.color.weilian_on_surface_variant))
            navLabels[i].setTextColor(color(if (selected) R.color.weilian_primary else R.color.weilian_on_surface_variant))
            item.animate().scaleX(if (selected) 1.04f else 1f).scaleY(if (selected) 1.04f else 1f).setDuration(170).start()
        }
        try {
            when (index) {
                0 -> downloadPage.onShown()
                1 -> tasksPage.onShown()
                2 -> downloadedFilesPage.onShown()
                3 -> libraryPage.onShown()
                4 -> settingsPage.onShown()
                5 -> aboutPage.onShown()
            }
        } catch (t: Throwable) {
            toast("打开页面出错：${t.message ?: t.javaClass.simpleName}")
        }
    }

    fun openTasks() = showPage(1)
    fun openDownload() = showPage(0)
    fun showDownloadedFiles() = showPage(2)
    fun openSettings() = showPage(4)

    fun showLogin() {
        loginLauncher.launch(Intent(this, LoginActivity::class.java))
    }

    fun onAccountClick() {
        if (!AppCore.cookies.hasCookie) { showLogin(); return }
        val options = arrayOf("刷新账号信息", "重新登录 / 切换账号", "退出登录")
        androidx.appcompat.app.AlertDialog.Builder(this)
            .setTitle(AppCore.api.currentUser.name.ifBlank { "B 站账号" })
            .setItems(options) { _, which ->
                when (which) {
                    0 -> lifecycleScope.launch { refreshAccount() }
                    1 -> showLogin()
                    2 -> {
                        AppCore.cookies.clear()
                        updateAccountChip()
                        notifyAuthChanged()
                        toast("已退出登录")
                    }
                }
            }.show()
    }

    private fun notifyAuthChanged() {
        downloadPage.onAuthChanged()
        tasksPage.onAuthChanged()
        libraryPage.onAuthChanged()
        settingsPage.onAuthChanged()
        aboutPage.onAuthChanged()
    }

    private suspend fun refreshAccount() {
        runCatching {
            val profile = AppCore.api.refreshNav()
            updateAccountChip(profile.name, profile.isLogin)
        }.onFailure { updateAccountChip() }
    }

    fun updateAccountChip(name: String? = null, loggedIn: Boolean = AppCore.cookies.hasCookie && AppCore.api.currentUser.isLogin) {
        val label = if (loggedIn) (name ?: AppCore.api.currentUser.name).ifBlank { "已登录" } else "登录"
        accountButton.text = label
        accountButton.backgroundTintList = colorState(if (loggedIn) R.color.weilian_primary_container else R.color.weilian_surface)
        accountButton.setTextColor(color(if (loggedIn) R.color.weilian_on_primary_container else R.color.weilian_on_surface))
        accountButton.strokeWidth = dp(1)
        accountButton.strokeColor = colorState(if (loggedIn) R.color.weilian_primary_container else R.color.weilian_outline_variant)
    }

    fun toast(message: String) {
        Toast.makeText(this, message, Toast.LENGTH_SHORT).show()
    }

    fun openPreview(media: MediaInfo, ep: Episode) {
        val i = Intent(this, PreviewActivity::class.java).apply {
            putExtra("bvid", ep.bvid.ifBlank { media.bvid })
            putExtra("aid", if (ep.aid > 0) ep.aid else media.aid)
            putExtra("cid", ep.cid)
            putExtra("epId", ep.epId)
            putExtra("page", ep.page)
            putExtra("title", media.title)
        }
        startActivity(i)
    }

    fun pickDownloadTree() {
        treeLauncher.launch(null)
    }

    fun pickCookieFile() {
        cookieLauncher.launch(arrayOf("text/*", "application/json"))
    }

    fun pickCacheTree() {
        cacheTreeLauncher.launch(null)
    }

    fun openSearch() {
        startActivity(Intent(this, SearchActivity::class.java))
    }

    fun openOutputFile(path: String) {
        if (path.isBlank()) { toast("还没有生成文件"); return }
        try {
            val uri: Uri = if (path.startsWith("content://")) Uri.parse(path)
            else FileProvider.getUriForFile(this, "$packageName.fileprovider", File(path))
            val mime = if (path.startsWith("content://")) {
                contentResolver.getType(uri) ?: AppCore.outputStore.mimeForName(path)
            } else AppCore.outputStore.mimeForName(path)
            startActivity(Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, mime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            })
        } catch (e: Exception) { toast("无法打开文件：${e.message}") }
    }

    fun openTask(task: DownloadTask) {
        if (task.outputPath.isBlank()) { toast("还没有生成文件"); return }
        openOutputFile(task.outputPath)
    }

    /** 用系统文件管理器快速打开下载文件夹（SAF 目录 / 公共 Movies/LianyinBiliDown / Android 7.1–9 应用目录）。 */
    fun openDownloadFolder() {
        try {
            val uri = AppCore.outputStore.defaultFolderDocumentUri()
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, DocumentsContract.Document.MIME_TYPE_DIR)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(intent)
        } catch (e: Exception) {
            toast("无法打开下载文件夹：${e.message}")
        }
    }

    fun openDownloadFolderHint() {
        openDownloadFolder()
    }

    override fun onBackPressed() {
        if (current != 0) showPage(0) else super.onBackPressed()
    }
}
