package com.manyi.lianyinbilidown.net

import java.net.URLEncoder
import java.security.MessageDigest

object WbiSigner {
    private val mixinTable = intArrayOf(
        46, 47, 18, 2, 53, 8, 23, 32, 15, 50, 10, 31, 58, 3, 45, 35,
        27, 43, 5, 49, 33, 9, 42, 19, 29, 28, 14, 39, 12, 38, 41, 13,
        37, 48, 7, 16, 24, 55, 40, 61, 26, 17, 0, 1, 60, 51, 30, 4,
        22, 25, 54, 21, 56, 59, 6, 63, 57, 62, 11, 36, 20, 34, 44, 52
    )

    fun mixinKey(imgKey: String, subKey: String): String {
        val original = imgKey + subKey
        val sb = StringBuilder(32)
        for (i in mixinTable) {
            if (i < original.length) sb.append(original[i])
            if (sb.length == 32) break
        }
        return sb.toString()
    }

    private fun encode(value: String): String =
        URLEncoder.encode(value, "UTF-8")
            .replace("+", "%20")
            .replace("!", "%21")
            .replace("'", "%27")
            .replace("(", "%28")
            .replace(")", "%29")
            .replace("*", "%2A")

    fun sign(url: String, parameters: Map<String, String>, mixinKey: String): String {
        val clean = parameters.mapValues { (_, v) ->
            v.replace("!", "").replace("'", "").replace("(", "").replace(")", "").replace("*", "")
        }.toMutableMap()
        clean["wts"] = (System.currentTimeMillis() / 1000).toString()
        val query = clean.toSortedMap().entries.joinToString("&") { "${encode(it.key)}=${encode(it.value)}" }
        val wRid = md5(query + mixinKey)
        return "$url?$query&w_rid=$wRid"
    }

    fun md5(text: String): String {
        val digest = MessageDigest.getInstance("MD5").digest(text.toByteArray(Charsets.UTF_8))
        return digest.joinToString("") { "%02x".format(it) }
    }
}