package com.manyi.lianyinbilidown

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import android.os.Build
import androidx.appcompat.app.AppCompatDelegate
import com.manyi.lianyinbilidown.data.SettingsStore
import com.manyi.lianyinbilidown.data.AppCore
import java.io.File
import java.util.Date

class LianyinApp : Application() {
    override fun onCreate() {
        super.onCreate()
        AppCore.init(this)
        installCrashLogger()
        val s = SettingsStore(this)
        AppCompatDelegate.setDefaultNightMode(
            when (s.themeMode) {
                1 -> AppCompatDelegate.MODE_NIGHT_NO
                2 -> AppCompatDelegate.MODE_NIGHT_YES
                else -> AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
            }
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val nm = getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(
                NotificationChannel("download", "下载任务", NotificationManager.IMPORTANCE_LOW).apply {
                    description = "涟音 BiliDown 下载进度与完成通知"
                    setShowBadge(true)
                }
            )
        }
    }

    /** 记录最近一次未捕获异常到应用私有目录（关于页可查看、也可反馈给作者），不改变系统默认崩溃处理。 */
    private fun installCrashLogger() {
        val previous = Thread.getDefaultUncaughtExceptionHandler()
        Thread.setDefaultUncaughtExceptionHandler { thread, throwable ->
            runCatching {
                val body = buildString {
                    appendLine("time=${Date()}")
                    appendLine("thread=${thread.name}")
                    appendLine("device=${Build.MANUFACTURER} ${Build.MODEL} Android ${Build.VERSION.RELEASE} (API ${Build.VERSION.SDK_INT})")
                    appendLine("app=${BuildConfig.VERSION_NAME} (${BuildConfig.VERSION_CODE})")
                    appendLine(android.util.Log.getStackTraceString(throwable))
                }
                runCatching { File(filesDir, "crash-last.txt").writeText(body) }
                runCatching { getExternalFilesDir(null)?.let { File(it, "crash-last.txt").writeText(body) } }
            }
            previous?.uncaughtException(thread, throwable)
        }
    }
}
