package com.manyi.lianyinbilidown.data

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import android.util.Log
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

class CookieStore(context: Context) {
    private val prefs = context.getSharedPreferences("lianyin_secure", Context.MODE_PRIVATE)

    @Volatile
    var cookieHeader: String = ""
        private set
    @Volatile
    var savedUserName: String = ""
        private set
    @Volatile
    var savedAt: Long = 0
        private set

    val hasCookie: Boolean get() = cookieHeader.isNotBlank()

    init { load() }

    fun load() {
        try {
            savedUserName = prefs.getString("user_name", "") ?: ""
            savedAt = prefs.getLong("saved_at", 0)
            val encoded = prefs.getString("cookie", "") ?: ""
            cookieHeader = if (encoded.isBlank()) "" else decrypt(encoded)
        } catch (e: Exception) {
            Log.w("CookieStore", "load failed: ${e.message}")
            cookieHeader = ""
        }
    }

    fun save(cookie: String, userName: String) {
        cookieHeader = cookie
        savedUserName = userName
        savedAt = System.currentTimeMillis()
        try {
            prefs.edit()
                .putString("cookie", encrypt(cookie))
                .putString("user_name", userName)
                .putLong("saved_at", savedAt)
                .apply()
        } catch (e: Exception) {
            Log.w("CookieStore", "save failed: ${e.message}")
            // 无法加密时不落盘，只在本次运行内存中保留
        }
    }

    fun clear() {
        cookieHeader = ""
        savedUserName = ""
        savedAt = 0
        try { prefs.edit().remove("cookie").remove("user_name").remove("saved_at").apply() } catch (_: Exception) {}
    }

    private fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getKey(ALIAS, null) as? SecretKey)?.let { return it }
        val generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        generator.init(
            KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .setRandomizedEncryptionRequired(true)
                .build()
        )
        return generator.generateKey()
    }

    private fun encrypt(text: String): String {
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key())
        val iv = cipher.iv
        val cipherText = cipher.doFinal(text.toByteArray(Charsets.UTF_8))
        val all = ByteArray(iv.size + cipherText.size)
        System.arraycopy(iv, 0, all, 0, iv.size)
        System.arraycopy(cipherText, 0, all, iv.size, cipherText.size)
        return Base64.encodeToString(all, Base64.NO_WRAP)
    }

    private fun decrypt(encoded: String): String {
        val all = Base64.decode(encoded, Base64.NO_WRAP)
        val iv = all.copyOfRange(0, 12)
        val data = all.copyOfRange(12, all.size)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, iv))
        return cipher.doFinal(data).toString(Charsets.UTF_8)
    }

    companion object {
        private const val ALIAS = "lianyin_cookie_key_2026"
    }
}

object CookieParser {
    private val pairRegex = Regex("([A-Za-z0-9_\\-]+)=([^;\\r\\n]*)")

    fun normalize(raw: String): String {
        if (raw.isBlank()) return ""
        val map = LinkedHashMap<String, String>()
        if (raw.contains("# Netscape", true) || raw.contains("#HttpOnly_", true)) {
            raw.split('\n', '\r').forEach { rawLine ->
                var line = rawLine.trim().removePrefix("\uFEFF")
                if (line.startsWith("#HttpOnly_", true)) line = line.substring("#HttpOnly_".length)
                if (line.startsWith("#") || line.isBlank()) return@forEach
                val parts = line.split('\t')
                if (parts.size >= 7) {
                    val name = parts[5].trim()
                    val value = parts[6].trim()
                    if (name.isNotEmpty() && value.isNotEmpty()) map.putIfAbsent(name, value)
                }
            }
        } else {
            var text = raw.trim()
            if (text.startsWith("Cookie:", true)) text = text.substring("Cookie:".length)
            pairRegex.findAll(text).forEach { m ->
                val name = m.groupValues[1].trim()
                val value = m.groupValues[2].trim()
                if (name.isNotEmpty() && value.isNotEmpty() && name != "Cookie") map.putIfAbsent(name, value)
            }
        }
        if (!map.containsKey("SESSDATA")) return ""
        return buildHeader(map)
    }

    fun buildHeader(map: Map<String, String>): String {
        if (!map.containsKey("SESSDATA")) return ""
        val order = listOf(
            "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5", "sid",
            "buvid3", "buvid4", "b_nut", "b_lsid", "_uuid", "buvid_fp", "CURRENT_FNVAL"
        )
        val sb = StringBuilder()
        order.forEach { key ->
            map[key]?.takeIf { it.isNotEmpty() }?.let {
                if (sb.isNotEmpty()) sb.append("; ")
                sb.append(key).append('=').append(it)
            }
        }
        map.forEach { (k, v) ->
            if (k !in order && v.isNotEmpty() && k !in sb) {
                if (sb.isNotEmpty()) sb.append("; ")
                sb.append(k).append('=').append(v)
            }
        }
        return sb.toString()
    }

    fun fromWebCookie(header: String): String {
        val map = LinkedHashMap<String, String>()
        pairRegex.findAll(header).forEach { m ->
            map.putIfAbsent(m.groupValues[1], m.groupValues[2])
        }
        return buildHeader(map)
    }
}