namespace LianyinBiliDown.Services;

/// <summary>所有可变文件都位于工作区（开发）或程序自身数据目录（安装 / 绿色版）。</summary>
public static class AppPaths
{
    public static string ExeDir { get; } = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static bool IsPortable { get; } = File.Exists(Path.Combine(ExeDir, "portable.flag"));
    public static string DataDir { get; } = IsPortable
        ? Path.Combine(ExeDir, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LianyinBiliDown");
    public static string WebViewDataDir => Path.Combine(DataDir, "WebView2");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string TempRoot => Path.Combine(DataDir, "temp");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string CredentialFile => Path.Combine(DataDir, "credentials.dat");
    public static string LogFile => Path.Combine(LogDir, "lianyin.log");
    public static string ToolsDir => Path.Combine(ExeDir, "tools", "ffmpeg");
    public static string WebView2RuntimeDir => Path.Combine(ExeDir, "webview2");

    public static string DefaultDownloadDir => IsPortable
        ? Path.Combine(ExeDir, "Downloads")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "LianyinBiliDown");

    public static string FfmpegPath
    {
        get
        {
            var local = Path.Combine(ToolsDir, "ffmpeg.exe");
            if (File.Exists(local)) return local;
            var env = Environment.GetEnvironmentVariable("LIANYIN_FFMPEG");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
            return local;
        }
    }

    public static string FfprobePath
    {
        get
        {
            var local = Path.Combine(ToolsDir, "ffprobe.exe");
            if (File.Exists(local)) return local;
            var env = Environment.GetEnvironmentVariable("LIANYIN_FFPROBE");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
            return local;
        }
    }

    public static bool HasBundledWebView2 => File.Exists(Path.Combine(WebView2RuntimeDir, "msedgewebview2.exe"));
    /// <summary>登录窗口使用的 WebView2 运行时目录；null 表示系统已安装的 Evergreen 运行时。
    /// 可用环境变量 LIANYIN_WEBVIEW_RUNTIME 覆盖（设为空字符串表示强制使用系统运行时）。</summary>
    public static string? WebViewRuntimeFolder
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("LIANYIN_WEBVIEW_RUNTIME");
            if (env is not null) return env.Trim().Length == 0 ? null : env.Trim();
            if (!HasBundledWebView2) return null;
            // 实测固定版 WebView2 在含中文的路径下会启动失败（CO_E_SERVER_EXEC_FAILURE），
            // 因此路径含非 ASCII 字符时优先使用系统 Evergreen 运行时，没有时再尝试内置版。
            if (IsAsciiPath(WebView2RuntimeDir)) return WebView2RuntimeDir;
            return IsSystemWebViewAvailable() ? null : WebView2RuntimeDir;
        }
    }

    public static bool IsAsciiPath(string path) => path.All(c => c <= 0x7F);

    public static bool IsSystemWebViewAvailable()
    {
        try
        {
            var v = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(null);
            return !string.IsNullOrWhiteSpace(v);
        }
        catch { return false; }
    }
    public static bool HasFfmpeg => File.Exists(Path.Combine(ToolsDir, "ffmpeg.exe"));

    public static void EnsureDirectories()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(LogDir);
            Directory.CreateDirectory(TempRoot);
        }
        catch { /* 由调用方在需要时报告具体错误 */ }
    }
}
