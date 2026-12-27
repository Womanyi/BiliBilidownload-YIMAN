using LianyinBiliDown.Services;
using LianyinBiliDown.UI;

namespace LianyinBiliDown;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try { Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string? selfTestOut = args.Length > 1 && args[0].Equals("--selftest", StringComparison.OrdinalIgnoreCase) ? args[1] : null;
        // 便于从桌面直接启动自动化验收：在程序旁放 selftest.request（内容为输出目录）即可触发自测。
        var requestFile = Path.Combine(AppPaths.ExeDir, "selftest.request");
        if (selfTestOut is null && File.Exists(requestFile))
        {
            try
            {
                selfTestOut = File.ReadAllText(requestFile).Trim().Trim('"');
                File.Delete(requestFile);
            }
            catch { }
        }
        if (selfTestOut is not null)
            return SelfTest.RunAsync(Path.GetFullPath(selfTestOut)).GetAwaiter().GetResult();

        if (args.Length > 1 && args[0].Equals("--featuretest", StringComparison.OrdinalIgnoreCase))
            return FeatureTest.RunAsync(Path.GetFullPath(args[1])).GetAwaiter().GetResult();

        string? uiTestOut = args.Length > 1 && args[0].Equals("--uitest", StringComparison.OrdinalIgnoreCase) ? args[1] : null;
        if (uiTestOut is not null)
            return UiSmoke.Run(uiTestOut);

        if (args.Length > 1 && args[0].Equals("--authtest", StringComparison.OrdinalIgnoreCase))
            return AuthTest.RunAsync(Path.GetFullPath(args[1]), args.Any(a => a.Equals("--download", StringComparison.OrdinalIgnoreCase)))
                .GetAwaiter().GetResult();

        using var single = new Mutex(true, "LianyinBiliDown_Mutex_2026", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("涟音 BiliDown 已经在运行啦♪\n请切换到已有的窗口，或从任务栏恢复。", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        Application.ThreadException += (_, e) =>
        {
            AppLog.Error("ui exception: " + e.Exception);
            MessageBox.Show("哎呀，界面遇到了一个小问题：\n" + e.Exception.Message + "\n\n可以重试一次，或到日志中查看详情。", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppLog.Error("unhandled: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { AppLog.Warn("unobserved task: " + e.Exception.GetBaseException().Message); e.SetObserved(); };

        try
        {
            using var main = new MainForm();
            Application.Run(main);
            try { single.ReleaseMutex(); } catch { }
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("fatal: " + ex);
            MessageBox.Show("涟音 BiliDown 启动失败：\n" + ex.Message + "\n\n请查看日志或重新安装。", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
