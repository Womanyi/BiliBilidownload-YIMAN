package com.manyi.lianyinbilidown.data

import android.app.Notification
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat
import com.manyi.lianyinbilidown.MainActivity
import com.manyi.lianyinbilidown.R
import com.manyi.lianyinbilidown.model.humanBytes
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.launch

class DownloadService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var collectJob: Job? = null
    private var started = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (!started) {
            started = true
            val notification = buildNotification("准备下载…", null)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                startForeground(NOTIFICATION_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
            } else {
                startForeground(NOTIFICATION_ID, notification)
            }
        }
        if (collectJob == null) {
            collectJob = scope.launch {
                AppCore.queue.tasks.collectLatest { tasks ->
                    val active = tasks.filter { it.status in setOf(TaskStatus.RESOLVING, TaskStatus.DOWNLOADING, TaskStatus.MERGING) }
                    val queued = tasks.count { it.status == TaskStatus.QUEUED }
                    val paused = tasks.count { it.status == TaskStatus.PAUSED }
                    if (active.isEmpty() && queued == 0) {
                        val done = tasks.count { it.status == TaskStatus.COMPLETED }
                        if (done > 0) notifyDone(tasks)
                        stopForeground(STOP_FOREGROUND_REMOVE)
                        stopSelf()
                        return@collectLatest
                    }
                    val current = active.firstOrNull()
                    val text = when {
                        current != null -> {
                            val p = (current.progress * 100).toInt()
                            "${current.displayTitle.take(24)} · $p% · ${humanBytes(current.downloaded)}"
                        }
                        paused > 0 -> "$paused 个任务已暂停"
                        else -> "$queued 个任务排队中"
                    }
                    val nm = getSystemService(android.app.NotificationManager::class.java)
                    nm.notify(NOTIFICATION_ID, buildNotification(text, current))
                }
            }
        }
        return START_NOT_STICKY
    }

    private fun notifyDone(tasks: List<DownloadTask>) {
        val last = tasks.filter { it.status == TaskStatus.COMPLETED }.maxByOrNull { it.createdAt } ?: return
        val nm = getSystemService(android.app.NotificationManager::class.java)
        val pending = PendingIntent.getActivity(
            this, 1, Intent(this, MainActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
                putExtra("open_tasks", true)
            },
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notification = NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_download)
            .setContentTitle("涟音 BiliDown · 下载完成")
            .setContentText(last.displayTitle)
            .setContentIntent(pending)
            .setAutoCancel(true)
            .build()
        nm.notify(DONE_ID, notification)
    }

    private fun buildNotification(text: String, task: DownloadTask?): Notification {
        val pending = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
                putExtra("open_tasks", true)
            },
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val builder = NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_download)
            .setContentTitle("涟音 BiliDown")
            .setContentText(text)
            .setContentIntent(pending)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setCategory(NotificationCompat.CATEGORY_PROGRESS)
            .setPriority(NotificationCompat.PRIORITY_LOW)
        if (task != null) {
            builder.setProgress(100, (task.progress * 100).toInt(), task.total <= 0)
        } else {
            builder.setProgress(0, 0, true)
        }
        return builder.build()
    }

    override fun onDestroy() {
        collectJob?.cancel()
        scope.cancel()
        super.onDestroy()
    }

    companion object {
        private const val CHANNEL = "download"
        private const val NOTIFICATION_ID = 1001
        private const val DONE_ID = 1002

        fun start(context: Context) {
            val intent = Intent(context, DownloadService::class.java)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                ContextCompat.startForegroundService(context, intent)
            } else {
                context.startService(intent)
            }
        }
    }
}