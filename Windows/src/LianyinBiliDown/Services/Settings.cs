using System.Net;
using System.Text;
using System.Text.Json;

namespace LianyinBiliDown.Services;

public sealed class AppSettings
{
    public string DownloadDirectory { get; set; } = AppPaths.DefaultDownloadDir;
    public int MaxConcurrentTasks { get; set; } = 2;
    public int SegmentsPerTask { get; set; } = 16;
    public string CodecPreference { get; set; } = "自动";
    public string ProxyMode { get; set; } = "system"; // system / none / custom
    public string ProxyUrl { get; set; } = "";
    public string FileNameTemplate { get; set; } = "{title} [{quality}]";
    /// <summary>用户指定的 B 站本地缓存根目录（为空时自动扫描常见目录）。</summary>
    public string LocalCacheDirectory { get; set; } = "";

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(DownloadDirectory)) DownloadDirectory = AppPaths.DefaultDownloadDir;
        MaxConcurrentTasks = Math.Clamp(MaxConcurrentTasks, 1, 6);
        SegmentsPerTask = Math.Clamp(SegmentsPerTask, 4, 64);
        if (CodecPreference is not ("自动" or "HEVC" or "AVC" or "AV1")) CodecPreference = "自动";
        if (ProxyMode is not ("system" or "none" or "custom")) ProxyMode = "system";
        if (string.IsNullOrWhiteSpace(FileNameTemplate)) FileNameTemplate = "{title} [{quality}]";
        FileNameTemplate = FileNameTemplate.Trim();
        if (FileNameTemplate.Length > 180) FileNameTemplate = FileNameTemplate[..180];
    }

    public AppSettings Clone()
    {
        var c = (AppSettings)MemberwiseClone();
        c.Normalize();
        return c;
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8), JsonOpts);
                if (s is not null) { s.Normalize(); return s; }
            }
        }
        catch (Exception ex) { AppLog.Warn("settings load: " + ex.Message); }
        var fresh = new AppSettings();
        fresh.Normalize();
        return fresh;
    }

    public static bool Save(AppSettings settings)
    {
        try
        {
            settings.Normalize();
            Directory.CreateDirectory(AppPaths.DataDir);
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOpts), Encoding.UTF8);
            File.Move(tmp, AppPaths.SettingsFile, true);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("settings save: " + ex.Message);
            return false;
        }
    }
}

public static class HttpClientFactory
{
    private static IWebProxy? ResolveProxy(AppSettings settings, out bool useProxy)
    {
        useProxy = true;
        try
        {
            switch (settings.ProxyMode)
            {
                case "none":
                    useProxy = false;
                    return null;
                case "custom":
                    if (Uri.TryCreate(settings.ProxyUrl.Trim(), UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                    {
                        return new WebProxy(uri) { BypassProxyOnLocal = true };
                    }
                    useProxy = false;
                    return null;
                default:
                    var sys = WebRequest.GetSystemWebProxy();
                    if (sys is null) { useProxy = false; return null; }
                    return sys;
            }
        }
        catch { useProxy = false; return null; }
    }

    public static HttpClient Create(AppSettings settings, bool forDownload = false)
    {
        var proxy = ResolveProxy(settings, out var useProxy);
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = forDownload ? DecompressionMethods.None : DecompressionMethods.All,
            AllowAutoRedirect = true,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(20),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = forDownload ? 128 : 32,
            UseProxy = useProxy,
            Proxy = proxy
        };
        var client = new HttpClient(handler)
        {
            Timeout = forDownload ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.5");
        return client;
    }
}
