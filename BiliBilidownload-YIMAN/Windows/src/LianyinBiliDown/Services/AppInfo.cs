using System.Reflection;
using System.Text;

namespace LianyinBiliDown.Services;

/// <summary>应用与作者信息（所有界面、文档、安装包共用）。</summary>
public static class AppInfo
{
    public const string Name = "涟音 BiliDown";
    public const string EnglishName = "Lianyin BiliDown";
    public const string Version = "1.3.0";
    public const string Author = "ManYi（LuLu）";
    public const string Email = "womanyi2023@outlook.com";
    public const string Copyright = "© 2026 ManYi（LuLu）";
    public const string Tagline = "把喜欢的画面与声音，轻轻收进记忆里♪";
    public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    public const string EdgeUserAgentSuffix = " LianyinBiliDown/1.3.0";

    public static string ReadDoc(string resourceName)
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (s is null) return "";
            using var r = new StreamReader(s, Encoding.UTF8);
            return r.ReadToEnd();
        }
        catch { return ""; }
    }

    public static string Agreement => ReadDoc("LianyinBiliDown.Docs.Agreement.md");
    public static string Changelog => ReadDoc("LianyinBiliDown.Docs.Changelog.md");
    public static string ThirdParty => ReadDoc("LianyinBiliDown.Docs.ThirdParty.md");
    public static string Readme => ReadDoc("LianyinBiliDown.Docs.Readme.md");
}
