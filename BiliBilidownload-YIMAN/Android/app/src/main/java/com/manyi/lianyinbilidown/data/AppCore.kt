package com.manyi.lianyinbilidown.data

import android.content.Context
import com.manyi.lianyinbilidown.net.BiliApi

object AppCore {
    lateinit var appContext: Context
        private set
    lateinit var settings: SettingsStore
        private set
    lateinit var cookies: CookieStore
        private set
    lateinit var api: BiliApi
        private set
    lateinit var outputStore: OutputStore
        private set
    lateinit var queue: DownloadRepository
        private set
    lateinit var images: ImageLoader
        private set

    fun init(context: Context) {
        if (::queue.isInitialized) return
        appContext = context.applicationContext
        settings = SettingsStore(appContext)
        cookies = CookieStore(appContext)
        api = BiliApi(settings, cookies)
        outputStore = OutputStore(appContext, settings)
        queue = DownloadRepository(appContext, api, settings, cookies, outputStore)
        images = ImageLoader()
    }
}
