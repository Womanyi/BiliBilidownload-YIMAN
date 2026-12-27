package com.manyi.lianyinbilidown.net

import android.util.Log
import android.text.Html
import com.manyi.lianyinbilidown.data.CookieParser
import com.manyi.lianyinbilidown.data.CookieStore
import com.manyi.lianyinbilidown.data.SettingsStore
import com.manyi.lianyinbilidown.model.*
import org.json.JSONArray
import org.json.JSONObject
import kotlinx.coroutines.CancellationException
import java.net.URLEncoder

class BiliApi(private val settings: SettingsStore, private val cookieStore: CookieStore) {
    @Volatile var currentUser: UserProfile = UserProfile()
        private set
    private var mixinKey: String = ""
    private var mixinAt: Long = 0

    suspend fun refreshNav(cookieOverride: String? = null): UserProfile {
        val cookie = cookieOverride ?: cookieStore.cookieHeader
        val text = Http.text("https://api.bilibili.com/x/web-interface/nav", settings, cookie)
        val root = JSONObject(text)
        val code = root.optInt("code", 0)
        Log.i("BiliApi", "nav code=$code")
        captureWbi(root.optJSONObject("data"))
        val profile = if (code == 0) {
            val d = root.optJSONObject("data") ?: JSONObject()
            UserProfile(
                isLogin = d.optBoolean("isLogin", false),
                mid = d.optLong("mid", 0),
                name = d.optString("uname"),
                face = normalizeUrl(d.optString("face")),
                level = d.optJSONObject("level_info")?.optInt("current_level", 0) ?: 0,
                isVip = d.optInt("vipStatus", 0) == 1 || d.optInt("vipType", 0) > 0,
            )
        } else UserProfile()
        currentUser = profile
        return profile
    }

    suspend fun validateCookie(cookie: String): UserProfile = refreshNav(cookie)

    private fun captureWbi(data: JSONObject?) {
        val wbi = data?.optJSONObject("wbi_img") ?: return
        val img = fileNameStem(wbi.optString("img_url"))
        val sub = fileNameStem(wbi.optString("sub_url"))
        if (img.isNotEmpty() && sub.isNotEmpty()) {
            mixinKey = WbiSigner.mixinKey(img, sub)
            mixinAt = System.currentTimeMillis()
        }
    }

    private suspend fun ensureWbi(cookie: String): String {
        if (mixinKey.length == 32 && System.currentTimeMillis() - mixinAt < 3 * 3600_000L) return mixinKey
        refreshNav(cookie)
        return mixinKey
    }

    // ------------------------------------------------------------------ resolve

    suspend fun resolve(rawInput: String): MediaInfo {
        var input = rawInput.trim()
        if (input.isEmpty()) throw ApiException("请先粘贴视频、番剧或电影链接。")
        var url = Regex("https?://[^\\s<>\"']+").find(input)?.value
            ?.trimEnd('，', '。', '】', '）', ')', ']', '>') ?: input
        url = url.replace("&amp;", "&")

        Regex("bilibili://video/(\\d+)", RegexOption.IGNORE_CASE).find(input)?.let {
            return resolveVideo(url, "av" + it.groupValues[1])
        }
        Regex("bilibili://(?:bangumi|pgc)/play/(ep|ss)(\\d+)", RegexOption.IGNORE_CASE).find(input)?.let {
            return resolvePgc(url, it.groupValues[1].equals("ep", true), it.groupValues[2].toInt())
        }

        val host = runCatching { java.net.URI(url).host?.lowercase().orEmpty() }.getOrDefault("")
        if (host.endsWith("b23.tv") || host.endsWith("bili2233.cn") || host.endsWith("bili2233.com")) {
            val finalUrl = Http.redirectUrl(url, settings)
            input = finalUrl
            url = finalUrl
        }

        Regex("/video/(BV[0-9A-Za-z]{10}|av\\d+)", RegexOption.IGNORE_CASE).find(url)?.let {
            return resolveVideo(url, it.groupValues[1])
        }
        Regex("/(?:bangumi|cinema)/play/(ep|ss)(\\d+)", RegexOption.IGNORE_CASE).find(url)?.let {
            return resolvePgc(url, it.groupValues[1].equals("ep", true), it.groupValues[2].toInt())
        }
        Regex("(?<![0-9A-Za-z])[Bb][Vv]([0-9A-Za-z]{10})(?![0-9A-Za-z])").find(input)?.let {
            return resolveVideo(url, "BV" + it.groupValues[1])
        }
        Regex("(?<![0-9A-Za-z])av(\\d{1,18})(?![0-9A-Za-z])", RegexOption.IGNORE_CASE).find(input)?.let {
            return resolveVideo(url, "av" + it.groupValues[1])
        }
        Regex("(?<![0-9A-Za-z])ep(\\d{1,12})(?![0-9A-Za-z])", RegexOption.IGNORE_CASE).find(input)?.let {
            return resolvePgc(url, true, it.groupValues[1].toInt())
        }
        Regex("(?<![0-9A-Za-z])ss(\\d{1,12})(?![0-9A-Za-z])", RegexOption.IGNORE_CASE).find(input)?.let {
            return resolvePgc(url, false, it.groupValues[1].toInt())
        }
        throw ApiException("没有识别到视频 / 番剧 / 电影编号。支持 BV、av、ep、ss 与 b23.tv 短链。")
    }

    private suspend fun resolveVideo(url: String, id: String): MediaInfo {
        val query = if (id.startsWith("BV", true)) "bvid=" + enc("BV" + id.substring(2))
        else "aid=" + enc(id.substring(2))
        val root = getJson("https://api.bilibili.com/x/web-interface/view?$query")
        checkCode(root)
        val d = root.optJSONObject("data") ?: throw ApiException("作品信息为空。")
        val info = MediaInfo(
            kind = MediaKind.VIDEO,
            inputUrl = url,
            aid = d.optLong("aid"), bvid = d.optString("bvid"),
            cid = d.optLong("cid"),
            title = d.optString("title").ifBlank { "未命名视频" },
            coverUrl = normalizeUrl(d.optString("pic")),
            ownerName = d.optJSONObject("owner")?.optString("name").orEmpty(),
            category = d.optString("tname"),
            description = d.optString("desc").replace("\r", "").replace("\n", " "),
            durationMs = d.optInt("duration") * 1000,
        )
        val pages = d.optJSONArray("pages")
        if (pages != null && pages.length() > 0) {
            for (i in 0 until pages.length()) {
                val p = pages.optJSONObject(i) ?: continue
                val pageNo = p.optInt("page", i + 1).coerceAtLeast(1)
                info.episodes.add(Episode(
                    page = pageNo, aid = info.aid, bvid = info.bvid, cid = p.optLong("cid"),
                    title = if (pages.length() == 1) info.title else p.optString("part").ifBlank { "P$pageNo" },
                    durationMs = p.optInt("duration") * 1000,
                ))
            }
            val wanted = Regex("[?&]p=(\\d+)").find(url)?.groupValues?.get(1)?.toIntOrNull()
            val index = info.episodes.indexOfFirst { it.page == wanted }
            info.focusIndex = if (index >= 0) index else 0
        }
        if (info.episodes.isEmpty()) {
            info.episodes.add(Episode(page = 1, aid = info.aid, bvid = info.bvid, cid = info.cid, title = info.title, durationMs = info.durationMs))
            info.focusIndex = 0
        }
        return info
    }

    private suspend fun resolvePgc(url: String, byEp: Boolean, number: Int): MediaInfo {
        val endpoint = "https://api.bilibili.com/pgc/view/web/season?" + (if (byEp) "ep_id=" else "season_id=") + number
        val root = getJson(endpoint)
        checkCode(root)
        val r = root.optJSONObject("result") ?: throw ApiException("番剧 / 电影信息为空，可能已下架。")
        val type = r.optInt("type", r.optInt("season_type", 0))
        val info = MediaInfo(
            kind = MediaKind.PGC, inputUrl = url,
            aid = r.optLong("aid"), seasonId = r.optInt("season_id"), pgcType = type,
            title = r.optString("title"),
            coverUrl = normalizeUrl(r.optString("cover")),
            ownerName = "哔哩哔哩",
            category = when (type) { 1 -> "番剧"; 2 -> "电影"; 3 -> "纪录片"; 4 -> "国创"; 5 -> "电视剧"; 6 -> "综艺"; 7 -> "纪录片"; else -> "番剧" },
            description = r.optString("evaluate").replace("\r", "").replace("\n", " "),
            durationMs = r.optInt("duration"),
            accessNote = r.optJSONObject("payment")?.let { p ->
                p.optString("tip").ifBlank { p.optString("promotion") }
            }.orEmpty(),
        )
        val seen = HashSet<Int>()
        r.optJSONArray("episodes")?.let { eps ->
            for (i in 0 until eps.length()) {
                val e = parsePgcEpisode(eps.optJSONObject(i) ?: continue, "正片", true) ?: continue
                if (seen.add(e.epId)) info.episodes.add(e)
            }
        }
        r.optJSONArray("section")?.let { sections ->
            for (i in 0 until sections.length()) {
                val sec = sections.optJSONObject(i) ?: continue
                val group = sec.optString("title").ifBlank { "预告花絮" }
                val eps = sec.optJSONArray("episodes") ?: continue
                for (j in 0 until eps.length()) {
                    val e = parsePgcEpisode(eps.optJSONObject(j) ?: continue, group, false) ?: continue
                    if (seen.add(e.epId)) info.episodes.add(e)
                }
            }
        }
        if (info.episodes.isEmpty()) throw ApiException("这部作品暂时没有可下载的剧集。")
        info.episodes.forEachIndexed { i, e -> if (e.aid == 0L) info.episodes[i] = e.copy(aid = info.aid) }
        var focus = -1
        if (byEp) focus = info.episodes.indexOfFirst { it.epId == number }
        if (focus < 0) focus = info.episodes.indexOfFirst { it.isMain && !it.badge.contains("预告") && it.durationMs > 60000 }
        if (focus < 0) focus = info.episodes.indexOfFirst { it.isMain }
        info.focusIndex = focus.coerceAtLeast(0)
        return info
    }

    private fun parsePgcEpisode(e: JSONObject, group: String, main: Boolean): Episode? {
        val epId = e.optInt("ep_id", e.optInt("id", 0))
        val cid = e.optLong("cid")
        if (epId <= 0 || cid <= 0) return null
        return Episode(
            epId = epId, aid = e.optLong("aid"), bvid = e.optString("bvid"), cid = cid,
            page = epId, group = group, isMain = main,
            title = e.optString("title"), longTitle = e.optString("long_title"),
            badge = e.optString("badge"), durationMs = e.optInt("duration"),
        )
    }

    // ------------------------------------------------------------------ playinfo

    suspend fun getPlayInfo(media: MediaInfo, ep: Episode): PlayInfo {
        val cookie = cookieStore.cookieHeader
        val mixin = ensureWbi(cookie)
        val endpoint = if (media.kind == MediaKind.PGC) "https://api.bilibili.com/pgc/player/web/playurl"
        else "https://api.bilibili.com/x/player/playurl"
        val referer = if (media.kind == MediaKind.PGC && ep.epId > 0) "https://www.bilibili.com/bangumi/play/ep${ep.epId}"
        else "https://www.bilibili.com/video/${ep.bvid.ifBlank { media.bvid }}"
        val variants = mutableListOf(Triple("127", "4048", endpoint))
        if (media.kind == MediaKind.PGC) {
            variants.add(Triple("80", "4048", endpoint))
            variants.add(Triple("80", "16", endpoint))
            variants.add(Triple("112", "4048", endpoint))
            variants.add(Triple("127", "4048", "https://api.bilibili.com/pgc/player/web/v2/playurl"))
        }
        var result: PlayInfo? = null
        var primaryError = ""
        for ((index, v) in variants.withIndex()) {
            try {
                val params = mutableMapOf(
                    "qn" to v.first, "fnval" to v.second, "fnver" to "0", "fourk" to "1"
                )
                if (media.kind == MediaKind.PGC) {
                    params["ep_id"] = ep.epId.toString()
                    params["cid"] = ep.cid.toString()
                    if (ep.epId <= 0 && ep.aid > 0) params["avid"] = ep.aid.toString()
                } else {
                    if (ep.bvid.isNotBlank()) params["bvid"] = ep.bvid
                    else if (ep.aid > 0) params["avid"] = ep.aid.toString()
                    else params["bvid"] = media.bvid
                    params["cid"] = ep.cid.toString()
                }
                val signed = WbiSigner.sign(v.third, params, mixin)
                val play = requestPlay(signed, media.kind, cookie, referer)
                if (result == null) result = play else mergePlay(result, play)
                if (media.kind != MediaKind.PGC) break
                if (result.has1080P || result.isPreview || (result.hasDirect && !result.hasDash)) break
            } catch (e: ApiException) {
                if (index == 0) primaryError = e.message ?: ""
                Log.w("BiliApi", "play variant ${v.first}/${v.second}: ${e.message}")
            }
        }
        if (result == null) throw ApiException(primaryError.ifBlank { "没有获取到播放信息，可能需要登录或开通会员。" })
        setNotice(result)
        return result
    }

    private suspend fun requestPlay(url: String, kind: MediaKind, cookie: String, referer: String): PlayInfo {
        val text = Http.text(url, settings, cookie, referer)
        val root = JSONObject(text)
        checkCode(root)
        val payload = if (kind == MediaKind.PGC) root.optJSONObject("result")
            ?: throw ApiException("没有获取到播放信息，可能需要登录或开通会员。")
        else root.optJSONObject("data") ?: throw ApiException("没有获取到播放信息，请稍后重试。")
        return parsePlayInfo(payload)
    }

    private fun parsePlayInfo(payload: JSONObject): PlayInfo {
        val info = PlayInfo(
            isPreview = payload.optInt("is_preview", 0) == 1 || payload.optBoolean("is_preview", false),
            formatKind = payload.optString("format"),
        )
        val advertised = sortedMapOf<Int, String>()
        val hdr = HashSet<Int>()
        val dv = HashSet<Int>()
        payload.optJSONArray("support_formats")?.let { arr ->
            for (i in 0 until arr.length()) {
                val f = arr.optJSONObject(i) ?: continue
                val q = f.optInt("quality")
                if (q <= 0) continue
                val label = f.optString("new_description").ifBlank { f.optString("display_desc").ifBlank { shortQuality(q) } }
                advertised[q] = label
                if (f.optBoolean("hdr") || f.optBoolean("hdr10plus")) hdr.add(q)
                if (f.optBoolean("dolbyVision") || f.optBoolean("dolby_vision")) dv.add(q)
            }
        }
        if (advertised.isEmpty()) {
            val aq = payload.optJSONArray("accept_quality")
            val ad = payload.optJSONArray("accept_description")
            if (aq != null) for (i in 0 until aq.length()) {
                val q = aq.optInt(i)
                if (q > 0) advertised[q] = ad?.optString(i).orEmpty().ifBlank { shortQuality(q) }
            }
        }
        info.advertisedQualities = advertised.entries.sortedByDescending { it.key }
            .map { QualityOption(it.key, it.value) }

        val videos = LinkedHashMap<String, VideoFormat>()
        val audios = LinkedHashMap<Int, AudioFormat>()
        payload.optJSONObject("dash")?.let { dash ->
            dash.optJSONArray("video")?.let { arr ->
                for (i in 0 until arr.length()) {
                    val v = arr.optJSONObject(i) ?: continue
                    val id = v.optInt("id")
                    val urls = readUrls(v)
                    if (id <= 0 || urls.isEmpty()) continue
                    val codecid = v.optInt("codecid")
                    val codecs = v.optString("codecs")
                    val family = when (codecid) {
                        7 -> "AVC"; 12 -> "HEVC"; 13 -> "AV1"
                        else -> when {
                            codecs.startsWith("avc", true) -> "AVC"
                            codecs.startsWith("hev", true) || codecs.startsWith("hvc", true) -> "HEVC"
                            codecs.startsWith("av01", true) -> "AV1"
                            else -> codecs
                        }
                    }
                    val vf = VideoFormat(
                        id = id, codecId = codecid, codecFamily = family, codecs = codecs,
                        width = v.optInt("width"), height = v.optInt("height"),
                        fps = v.optString("frameRate").toDoubleOrNull() ?: v.optString("frame_rate").toDoubleOrNull() ?: 0.0,
                        bandwidth = v.optLong("bandwidth"),
                        shortName = shortQuality(id), url = urls[0], backups = urls.drop(1),
                        isHdr = hdr.contains(id) || id == 125,
                        isDolbyVision = dv.contains(id) || id == 126,
                    )
                    val key = "$id|$codecid|${vf.width}|${vf.height}"
                    if (videos[key] == null || vf.bandwidth > videos[key]!!.bandwidth) videos[key] = vf
                }
            }
            fun addAudio(a: JSONObject?, forceFlac: Boolean, forceDolby: Boolean) {
                a ?: return
                val id = a.optInt("id")
                val urls = readUrls(a)
                if (id <= 0 || urls.isEmpty()) return
                val codecs = a.optString("codecs")
                val mime = a.optString("mimeType").ifBlank { a.optString("mime_type") }.ifBlank { "audio/mp4" }
                val af = AudioFormat(
                    id = id, codecs = codecs, mimeType = mime, bandwidth = a.optLong("bandwidth"),
                    samplingRate = a.optInt("audioSamplingRate", a.optInt("audio_sampling_rate", 0)),
                    url = urls[0], backups = urls.drop(1),
                    shortName = shortAudio(id, mime, codecs),
                    isHiRes = forceFlac || id == 30251 || mime.contains("flac", true) || codecs.contains("flac", true),
                    isDolby = forceDolby || id == 30250 || codecs.startsWith("ec-3", true) || codecs.startsWith("ac-3", true),
                )
                val old = audios[id]
                if (old == null || af.bandwidth > old.bandwidth) audios[id] = af
            }
            dash.optJSONArray("audio")?.let { arr -> for (i in 0 until arr.length()) addAudio(arr.optJSONObject(i), false, false) }
            dash.optJSONObject("dolby")?.let { dolby ->
                val arr = dolby.optJSONArray("audio")
                if (arr != null) for (i in 0 until arr.length()) addAudio(arr.optJSONObject(i), false, true)
            }
            dash.optJSONObject("flac")?.optJSONObject("audio")?.let { addAudio(it, true, false) }
            info.videos = PlayInfo.orderVideos(videos.values, "自动")
            info.audios = PlayInfo.orderAudios(audios.values)
        }
        payload.optJSONArray("durl")?.let { arr ->
            val list = mutableListOf<DurlPart>()
            for (i in 0 until arr.length()) {
                val d = arr.optJSONObject(i) ?: continue
                val urls = readUrls(d, "url")
                if (urls.isEmpty()) continue
                list.add(DurlPart(urls[0], urls.drop(1), d.optLong("size"), d.optLong("length"), d.optInt("order", i)))
            }
            info.directParts = list.sortedBy { it.order }
        }
        return info
    }

    private fun mergePlay(target: PlayInfo, extra: PlayInfo) {
        val v = target.videos.associateBy { "${it.id}|${it.codecFamily}|${it.width}|${it.height}" }.toMutableMap()
        extra.videos.forEach {
            val k = "${it.id}|${it.codecFamily}|${it.width}|${it.height}"
            if (v[k] == null || it.bandwidth > v[k]!!.bandwidth) v[k] = it
        }
        target.videos = PlayInfo.orderVideos(v.values, "自动")
        val a = target.audios.associateBy { it.id }.toMutableMap()
        extra.audios.forEach { if (a[it.id] == null || it.bandwidth > a[it.id]!!.bandwidth) a[it.id] = it }
        target.audios = PlayInfo.orderAudios(a.values)
        if (target.directParts.isEmpty()) target.directParts = extra.directParts
        val adv = (target.advertisedQualities + extra.advertisedQualities).distinctBy { it.id }.sortedByDescending { it.id }
        target.advertisedQualities = adv
        if (extra.isPreview) target.isPreview = true
    }

    private fun setNotice(info: PlayInfo) {
        info.notice = when {
            info.isPreview -> "当前仅能获取试看片段，完整正片需登录或开通大会员（以账号权益为准）。"
            !info.hasDash && info.hasDirect -> "该内容以 MP4 单文件提供，画质以接口实际返回为准。"
            info.videos.isEmpty() && info.audios.isEmpty() -> "没有解析到可用的视频流，请稍后重试。"
            !info.has1080P && info.highestAdvertisedId >= 80 ->
                "接口标称支持最高 ${info.advertisedSummary}，但当前账号未返回 1080P 及以上媒体流。请登录有对应权益的账号后重新解析；会员 / 免费集权限会影响实际档位。"
            info.has4K && info.hasHiRes -> ""
            info.has4K && !info.hasHiRes -> "已发现 4K 视频轨；当前未返回 Hi-Res 音轨（该音轨仅部分片源提供，需大会员权益）。"
            !info.has4K && info.hasHiRes -> "已发现 Hi-Res 音轨；当前未返回 4K 视频轨（可能受片源或账号权益限制）。"
            info.videos.all { it.id <= 32 } && info.audios.all { it.id < 30251 } -> "当前仅返回基础画质。登录后可选更高档位；4K / Hi-Res 实际可用性取决于账号会员权益与片源。"
            else -> "当前账号未返回 4K / Hi-Res 档位；实际清晰度以账号权益与片源为准。"
        }
    }

    // ------------------------------------------------------------------ library, cover, danmaku

    suspend fun getWatchLater(): List<LibraryItem> {
        ensureLogin()
        val root = getJson("https://api.bilibili.com/x/v2/history/toview?jsonp=jsonp")
        checkCode(root)
        val list = root.optJSONObject("data")?.optJSONArray("list") ?: return emptyList()
        return (0 until list.length()).mapNotNull { parseLibraryItem(list.optJSONObject(it), "watchlater") }
            .filter { it.title.isNotBlank() }
    }

    suspend fun getFavoriteFolders(): List<FavoriteFolder> {
        ensureLogin()
        if (currentUser.mid <= 0) refreshNav()
        if (currentUser.mid <= 0) throw ApiException("还没有获取到账号信息，请重新登录。", -101)
        val root = getJson("https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid=${currentUser.mid}&web_location=333.1387")
        checkCode(root)
        val list = root.optJSONObject("data")?.optJSONArray("list") ?: return emptyList()
        return (0 until list.length()).mapNotNull {
            val o = list.optJSONObject(it) ?: return@mapNotNull null
            val id = o.optLong("id", o.optLong("fid", o.optLong("media_id", 0)))
            if (id <= 0) null else FavoriteFolder(id, o.optString("title"), o.optInt("media_count", o.optInt("count", 0)))
        }
    }

    suspend fun getFavoriteItems(folderId: Long): List<LibraryItem> {
        return getFavoritePage(folderId, 1, 40).items
    }

    suspend fun getFavoritePage(folderId: Long, page: Int = 1, pageSize: Int = 40): FavoritePage {
        ensureLogin()
        val pn = page.coerceAtLeast(1)
        val ps = pageSize.coerceIn(1, 40)
        val root = getJson("https://api.bilibili.com/x/v3/fav/resource/list?media_id=$folderId&pn=$pn&ps=$ps&order=mtime&type=0&tid=0&platform=web&web_location=333.1387")
        checkCode(root)
        val data = root.optJSONObject("data") ?: return FavoritePage(page = pn, pageSize = ps)
        val arr = data.optJSONArray("medias")
        val items = if (arr == null) emptyList() else (0 until arr.length()).mapNotNull { parseLibraryItem(arr.optJSONObject(it), "favorite") }
        val total = data.optJSONObject("info")?.optInt("media_count", 0) ?: 0
        var hasMore = data.optBoolean("has_more", false)
        if (!hasMore && total > 0) hasMore = pn * ps < total
        if (total == 0 && items.size >= ps) hasMore = true
        return FavoritePage(items = items, page = pn, pageSize = ps, total = total, hasMore = hasMore)
    }

    // ------------------------------------------------------------------ search

    suspend fun search(keyword: String, type: String = "video", page: Int = 1): SearchPage {
        val kw = keyword.trim()
        if (kw.isEmpty()) throw ApiException("请输入要搜索的关键词。")
        val searchType = if (type == "bangumi" || type == "media_bangumi") "media_bangumi" else "video"
        val pn = page.coerceAtLeast(1)
        val params = mapOf(
            "search_type" to searchType, "keyword" to kw, "page" to pn.toString(),
            "page_size" to "20", "order" to "totalrank",
        )
        var root: JSONObject? = null
        var lastError: Exception? = null
        try {
            val mixin = ensureWbi(cookieStore.cookieHeader)
            val signed = WbiSigner.sign("https://api.bilibili.com/x/web-interface/wbi/search/type", params, mixin)
            val text = Http.text(signed, settings, cookieStore.cookieHeader, "https://search.bilibili.com/")
            val candidate = JSONObject(text)
            if (candidate.optInt("code", 0) == 0) root = candidate
            else lastError = ApiException(friendlyCode(candidate.optInt("code", 0), candidate.optString("message")), candidate.optInt("code", 0))
        } catch (e: CancellationException) { throw e } catch (e: Exception) { lastError = e }
        if (root == null) {
            try {
                val query = params.entries.joinToString("&") { "${enc(it.key)}=${enc(it.value)}" }
                val text = Http.text("https://api.bilibili.com/x/web-interface/search/type?$query", settings, cookieStore.cookieHeader, "https://search.bilibili.com/")
                root = JSONObject(text)
            } catch (e: CancellationException) { throw e } catch (e: Exception) { lastError = e }
        }
        val json = root ?: throw ApiException(lastError?.message ?: "搜索失败，请稍后重试。")
        val code = json.optInt("code", 0)
        if (code != 0) {
            if (code == -412) throw ApiException("搜索触发了 B 站访问保护（412），请稍等几秒再试，或登录后搜索。", 412)
            checkCode(json)
        }
        val data = json.optJSONObject("data") ?: return SearchPage(page = pn, keyword = kw, type = searchType)
        val total = data.optInt("numResults", 0)
        val numPages = data.optInt("numPages", 1).coerceAtLeast(1)
        val arr = data.optJSONArray("result")
        val items = mutableListOf<SearchResult>()
        if (arr != null) {
            for (i in 0 until arr.length()) {
                val o = arr.optJSONObject(i) ?: continue
                val item = if (searchType == "video") parseVideoSearch(o) else parseBangumiSearch(o)
                if (item != null) items.add(item)
            }
        }
        return SearchPage(items = items, page = pn, numPages = numPages, total = total, keyword = kw, type = searchType)
    }

    private fun parseVideoSearch(o: JSONObject): SearchResult? {
        val title = cleanSearchTitle(o.optString("title"))
        if (title.isBlank()) return null
        val bvid = o.optString("bvid")
        val aid = o.optLong("aid")
        if (bvid.isBlank() && aid <= 0) return null
        val owner = o.optString("author")
        val duration = o.optString("duration")
        val badge = o.optString("typename")
        val link = if (bvid.isNotBlank()) "https://www.bilibili.com/video/$bvid" else "https://www.bilibili.com/video/av$aid"
        return SearchResult(
            type = "video", title = title, aid = aid, bvid = bvid,
            coverUrl = normalizeUrl(o.optString("pic")), ownerName = owner,
            durationText = duration, badge = badge, playCount = o.optLong("play"),
            meta = listOf(owner, duration, badge).filter { it.isNotBlank() }.joinToString("  ·  "),
            link = link,
        )
    }

    private fun parseBangumiSearch(o: JSONObject): SearchResult? {
        val title = cleanSearchTitle(o.optString("title"))
        if (title.isBlank()) return null
        val seasonId = o.optInt("season_id", 0)
        if (seasonId <= 0) return null
        val typeName = o.optString("season_type_name")
        val styles = o.optString("styles")
        val epSize = o.optInt("ep_size", 0)
        val durationText = if (epSize > 0) "全 $epSize 话" else ""
        return SearchResult(
            type = "bangumi", title = title, seasonId = seasonId, epSize = epSize,
            coverUrl = normalizeUrl(o.optString("cover").ifBlank { o.optString("pic") }),
            ownerName = typeName, styles = styles, badge = typeName, durationText = durationText,
            meta = listOf(typeName, durationText, styles).filter { it.isNotBlank() }.joinToString("  ·  "),
            link = "https://www.bilibili.com/bangumi/play/ss$seasonId",
        )
    }

    private fun cleanSearchTitle(raw: String): String {
        if (raw.isBlank()) return ""
        val stripped = raw.replace(Regex("<[^>]+>"), "")
        return runCatching { Html.fromHtml(stripped, Html.FROM_HTML_MODE_LEGACY).toString() }.getOrDefault(stripped).trim()
    }

    private fun parseLibraryItem(o: JSONObject?, kind: String): LibraryItem? {
        o ?: return null
        var link = o.optString("link")
        if (link.startsWith("//")) link = "https:$link"
        val item = LibraryItem(
            kind = kind, aid = o.optLong("aid", o.optLong("id", 0)),
            bvid = o.optString("bvid", o.optString("bv_id")),
            cid = o.optLong("cid"), title = o.optString("title", o.optString("name")),
            coverUrl = normalizeUrl(o.optString("pic", o.optString("cover"))),
            ownerName = o.optJSONObject("owner")?.optString("name").orEmpty()
                .ifBlank { o.optJSONObject("upper")?.optString("name").orEmpty() },
            durationMs = o.optInt("duration") * 1000,
            progressMs = o.optLong("progress") * 1000,
            badge = if (o.optBoolean("is_charge") || o.optInt("type") == 12) "会员 / 番剧" else "",
            link = link, sourceType = o.optInt("type"),
        )
        return if (item.title.isBlank()) null else item
    }

    private fun ensureLogin() {
        if (!currentUser.isLogin && cookieStore.cookieHeader.isBlank())
            throw ApiException("请先登录 B 站账号，才能访问稍后再看和收藏夹。", -101)
    }

    suspend fun danmaku(cid: Long): ByteArray {
        if (cid <= 0) throw ApiException("当前剧集没有可下载的弹幕 CID。", -404)
        return try {
            Http.bytes("https://api.bilibili.com/x/v1/dm/list.so?oid=$cid", settings, cookieStore.cookieHeader)
        } catch (e: Exception) {
            Http.bytes("https://comment.bilibili.com/$cid.xml", settings, cookieStore.cookieHeader)
        }
    }

    suspend fun cover(url: String): ByteArray = Http.bytes(url, settings, cookieStore.cookieHeader)

    fun danmakuUrl(cid: Long): String = "https://api.bilibili.com/x/v1/dm/list.so?oid=$cid"

    // ------------------------------------------------------------------ helpers

    private suspend fun getJson(url: String): JSONObject {
        val text = Http.text(url, settings, cookieStore.cookieHeader)
        return JSONObject(text)
    }

    private fun checkCode(root: JSONObject) {
        val code = root.optInt("code", 0)
        if (code != 0) throw ApiException(friendlyCode(code, root.optString("message", root.optString("msg"))), code)
    }

    private fun friendlyCode(code: Int, message: String): String {
        val m = when (code) {
            -101 -> "还没有登录 B 站，请先登录账号"
            -400 -> "请求参数有误"
            -404 -> "内容不存在或已被删除"
            -412 -> "触发了 B 站访问保护，请稍后重试"
            62002 -> "稿件不可见（可能已被删除或设为私密）"
            87008 -> "该内容受版权或地区限制，暂时无法获取"
            else -> ""
        }
        return when {
            m.isNotEmpty() && message.isNotBlank() -> "B 站提示：$m（$message）"
            m.isNotEmpty() -> "B 站提示：$m"
            message.isNotBlank() -> "B 站返回错误 $code：$message"
            else -> "B 站返回错误 $code"
        }
    }

    private fun readUrls(o: JSONObject, primary: String = "baseUrl"): List<String> {
        val out = mutableListOf<String>()
        val p = o.optString(primary).ifBlank { o.optString("base_url").ifBlank { o.optString("url") } }
        if (p.isNotBlank()) out.add(p)
        for (name in listOf("backupUrl", "backup_url")) {
            val arr = o.optJSONArray(name) ?: continue
            for (i in 0 until arr.length()) {
                val s = arr.optString(i)
                if (s.isNotBlank() && s !in out) out.add(s)
            }
        }
        return out
    }

    private fun normalizeUrl(url: String): String {
        val u = url.trim()
        return when {
            u.startsWith("//") -> "https:$u"
            u.startsWith("http://") -> "https://" + u.removePrefix("http://")
            else -> u
        }
    }

    private fun fileNameStem(url: String): String {
        if (url.isBlank()) return ""
        val n = url.substringAfterLast('/')
        return n.substringBeforeLast('.', n)
    }

    private fun enc(s: String): String = URLEncoder.encode(s, "UTF-8")

    companion object {
        fun shortQuality(id: Int): String = when (id) {
            127 -> "8K 超高清"; 126 -> "杜比视界"; 125 -> "HDR 真彩"; 120 -> "4K 超清"
            116 -> "1080P 60帧"; 112 -> "1080P 高码率"; 80 -> "1080P 高清"
            74 -> "720P 60帧"; 64 -> "720P 高清"; 32 -> "480P 清晰"; 16 -> "360P 流畅"; else -> "原画"
        }
        private fun shortAudio(id: Int, mime: String, codecs: String): String = when (id) {
            30251 -> "Hi-Res 无损"; 30250 -> "杜比全景声"; 30280 -> "高码率音频"
            30232 -> "标准音频"; 30216 -> "流畅音频"
            else -> if (mime.contains("flac", true) || codecs.contains("flac", true)) "Hi-Res 无损" else "音频 $id"
        }
    }
}
