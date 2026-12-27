package com.manyi.lianyinbilidown.net

import android.util.Log
import com.manyi.lianyinbilidown.data.SettingsStore
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.URL
import java.util.zip.GZIPInputStream
import java.util.zip.InflaterInputStream

class ApiException(message: String, val code: Int = 0) : IOException(message)

object Http {
    const val UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"

    fun open(
        url: String,
        settings: SettingsStore,
        cookie: String = "",
        referer: String = "https://www.bilibili.com/",
        accept: String = "application/json, text/plain, */*",
    ): HttpURLConnection {
        val proxy = when (settings.proxyMode) {
            "custom" -> {
                runCatching {
                    val u = URL(settings.proxyUrl)
                    Proxy(Proxy.Type.HTTP, InetSocketAddress(u.host, if (u.port > 0) u.port else 80))
                }.getOrNull()
            }
            "none" -> Proxy.NO_PROXY
            else -> null
        }
        val conn = if (proxy != null) URL(url).openConnection(proxy) as HttpURLConnection
        else URL(url).openConnection() as HttpURLConnection
        conn.instanceFollowRedirects = true
        conn.connectTimeout = 20000
        conn.readTimeout = 30000
        conn.setRequestProperty("User-Agent", UA)
        conn.setRequestProperty("Referer", referer)
        conn.setRequestProperty("Origin", "https://www.bilibili.com")
        conn.setRequestProperty("Accept", accept)
        conn.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.5")
        if (cookie.isNotBlank()) conn.setRequestProperty("Cookie", cookie)
        return conn
    }

    fun readStream(conn: HttpURLConnection): InputStream {
        val encoding = conn.contentEncoding?.lowercase().orEmpty()
        val raw = conn.inputStream
        return when {
            encoding.contains("gzip") -> GZIPInputStream(raw)
            encoding.contains("deflate") -> InflaterInputStream(raw)
            else -> raw
        }
    }

    suspend fun text(
        url: String,
        settings: SettingsStore,
        cookie: String = "",
        referer: String = "https://www.bilibili.com/",
    ): String = withContext(Dispatchers.IO) {
        var conn: HttpURLConnection? = null
        try {
            conn = open(url, settings, cookie, referer)
            val code = conn.responseCode
            val stream = if (code in 200..299) readStream(conn) else conn.errorStream
            val text = stream?.use { input ->
                val out = ByteArrayOutputStream()
                input.copyTo(out)
                out.toByteArray().toString(Charsets.UTF_8)
            }.orEmpty()
            if (code !in 200..299) {
                if (code == 412) throw ApiException("B 站接口触发了访问保护（HTTP 412），请稍后重试或更换网络。", 412)
                throw ApiException("B 站接口返回 HTTP $code", code)
            }
            text
        } finally {
            conn?.disconnect()
        }
    }

    suspend fun bytes(
        url: String,
        settings: SettingsStore,
        cookie: String = "",
        referer: String = "https://www.bilibili.com/",
        accept: String = "*/*",
    ): ByteArray = withContext(Dispatchers.IO) {
        var conn: HttpURLConnection? = null
        try {
            conn = open(url, settings, cookie, referer, accept)
            val code = conn.responseCode
            if (code !in 200..299) throw ApiException("下载失败（HTTP $code）", code)
            readStream(conn).use { it.readBytes() }
        } finally { conn?.disconnect() }
    }

    suspend fun redirectUrl(url: String, settings: SettingsStore): String = withContext(Dispatchers.IO) {
        var conn: HttpURLConnection? = null
        try {
            conn = open(url, settings)
            conn.requestMethod = "GET"
            conn.responseCode
            conn.url.toString()
        } catch (e: Exception) {
            Log.w("Http", "redirect: ${e.message}")
            url
        } finally { conn?.disconnect() }
    }
}