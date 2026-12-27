package com.manyi.lianyinbilidown.data

import android.content.Context
import android.net.Uri

class SettingsStore(context: Context) {
    private val sp = context.getSharedPreferences("lianyin_settings", Context.MODE_PRIVATE)

    var themeMode: Int
        get() = sp.getInt("theme_mode", 0)
        set(value) { sp.edit().putInt("theme_mode", value).apply() }

    var maxConcurrent: Int
        get() = sp.getInt("max_concurrent", 2).coerceIn(1, 4)
        set(value) { sp.edit().putInt("max_concurrent", value.coerceIn(1, 4)).apply() }

    var segments: Int
        get() = sp.getInt("segments", 16).coerceIn(4, 64)
        set(value) { sp.edit().putInt("segments", value.coerceIn(4, 64)).apply() }

    var codecPreference: String
        get() = sp.getString("codec", "自动") ?: "自动"
        set(value) { sp.edit().putString("codec", value).apply() }

    var fileNameTemplate: String
        get() = sp.getString("filename", "{title} [{quality}]") ?: "{title} [{quality}]"
        set(value) { sp.edit().putString("filename", value.ifBlank { "{title} [{quality}]" }).apply() }

    var proxyMode: String
        get() = sp.getString("proxy_mode", "system") ?: "system"
        set(value) { sp.edit().putString("proxy_mode", value).apply() }

    var proxyUrl: String
        get() = sp.getString("proxy_url", "") ?: ""
        set(value) { sp.edit().putString("proxy_url", value.trim()).apply() }

    var downloadTreeUri: String?
        get() = sp.getString("download_tree", null)
        set(value) { sp.edit().putString("download_tree", value).apply() }

    var customDownloadLabel: String?
        get() = sp.getString("download_tree_label", null)
        set(value) { sp.edit().putString("download_tree_label", value).apply() }

    fun downloadTree(): Uri? = downloadTreeUri?.let(Uri::parse)

    /** 用户通过 SAF 选择的 B 站缓存目录（用于读取本地缓存并合成）。 */
    var cacheTreeUri: String?
        get() = sp.getString("cache_tree_uri", null)
        set(value) { sp.edit().putString("cache_tree_uri", value).apply() }

    var cacheTreeLabel: String?
        get() = sp.getString("cache_tree_label", null)
        set(value) { sp.edit().putString("cache_tree_label", value).apply() }

    fun cacheTree(): Uri? = cacheTreeUri?.let(Uri::parse)
}
