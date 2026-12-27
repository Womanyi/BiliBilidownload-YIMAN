using System.Text;

namespace LianyinBiliDown.Services;

public static class AppLog
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                var fi = new FileInfo(AppPaths.LogFile);
                if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                {
                    var old = Path.Combine(AppPaths.LogDir, "lianyin.old.log");
                    File.Copy(AppPaths.LogFile, old, true);
                    File.WriteAllText(AppPaths.LogFile, "", Encoding.UTF8);
                }
                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(AppPaths.LogFile, line, Encoding.UTF8);
            }
        }
        catch { /* 日志失败不影响主流程 */ }
    }

    public static void Safe(string context, Action action)
    {
        try { action(); }
        catch (Exception ex) { Error($"{context}: {ex.GetType().Name}: {ex.Message}"); }
    }
}
