using System.Collections.Concurrent;
using System.Drawing;
using System.Net;

namespace LianyinBiliDown.Services;

public sealed class ImageLoader
{
    private HttpClient _http;
    private readonly ConcurrentDictionary<string, Lazy<Task<Image?>>> _cache = new(StringComparer.Ordinal);

    public ImageLoader(HttpClient http) { _http = http; }
    public void UpdateHttpClient(HttpClient http) => _http = http;

    public Task<Image?> LoadAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return Task.FromResult<Image?>(null);
        var lazy = _cache.GetOrAdd(url, u => new Lazy<Task<Image?>>(() => FetchAsync(u)));
        return lazy.Value;
    }

    /// <summary>只读取已完成的图片，不阻塞绘制；未开始时立即发起后台加载。</summary>
    public Image? TryGetOrRequest(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var lazy = _cache.GetOrAdd(url, u => new Lazy<Task<Image?>>(() => FetchAsync(u)));
        if (!lazy.IsValueCreated) { _ = lazy.Value; return null; }
        if (!lazy.Value.IsCompleted) return null;
        return lazy.Value.IsCompletedSuccessfully ? lazy.Value.Result : null;
    }

    private async Task<Image?> FetchAsync(string url)
    {
        try
        {
            var client = _http;
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
            req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/apng,image/*,*/*;q=0.8");
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0) return null;
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            return new Bitmap(img);
        }
        catch (Exception ex)
        {
            AppLog.Warn("image load failed: " + ex.Message);
            return null;
        }
    }

    public void Clear()
    {
        foreach (var kv in _cache)
        {
            if (kv.Value.IsValueCreated && kv.Value.Value.IsCompletedSuccessfully)
            {
                try { kv.Value.Value.Result?.Dispose(); } catch { }
            }
        }
        _cache.Clear();
    }
}
