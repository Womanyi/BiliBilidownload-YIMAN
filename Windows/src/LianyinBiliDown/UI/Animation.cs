using System.Diagnostics;
using System.Windows.Forms;

namespace LianyinBiliDown.UI;

/// <summary>轻量界面动画工具：不引入额外依赖，用 WinForms 定时器做位置缓动。</summary>
public static class UiAnim
{
    public static void SlideIn(Control control, int targetTop, int distance = 14, int durationMs = 220)
    {
        if (control is null || control.IsDisposed || control.Parent is null) return;
        var startTop = targetTop + distance;
        control.Top = startTop;
        var sw = Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) =>
        {
            if (control.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
            var t = Math.Clamp(sw.ElapsedMilliseconds / (double)Math.Max(1, durationMs), 0, 1);
            var eased = 1 - Math.Pow(1 - t, 3);
            control.Top = targetTop + (int)Math.Round((startTop - targetTop) * (1 - eased));
            if (t >= 1)
            {
                control.Top = targetTop;
                timer.Stop();
                timer.Dispose();
            }
        };
        timer.Start();
    }

    public static void FadeColor(Control control, Action<float> apply, int durationMs = 180)
    {
        var sw = Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) =>
        {
            if (control.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
            var t = Math.Clamp(sw.ElapsedMilliseconds / (double)Math.Max(1, durationMs), 0, 1);
            apply((float)(1 - Math.Pow(1 - t, 3)));
            if (t >= 1) { timer.Stop(); timer.Dispose(); }
        };
        timer.Start();
    }
}