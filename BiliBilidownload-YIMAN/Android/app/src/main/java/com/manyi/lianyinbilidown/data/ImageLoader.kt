package com.manyi.lianyinbilidown.data

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import android.widget.ImageView
import com.manyi.lianyinbilidown.net.Http
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class ImageLoader {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val cache = object : LruCache<String, Bitmap>(32 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }

    fun load(url: String, view: ImageView, placeholder: Int? = null) {
        if (url.isBlank()) { placeholder?.let(view::setImageResource); return }
        cache.get(url)?.let { view.setImageBitmap(it); return }
        view.setImageDrawable(null)
        scope.launch {
            try {
                val bytes = Http.bytes(url, AppCore.settings)
                val bmp = BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                if (bmp != null) {
                    cache.put(url, bmp)
                    withContext(Dispatchers.Main) { view.setImageBitmap(bmp) }
                }
            } catch (_: Exception) { }
        }
    }
}