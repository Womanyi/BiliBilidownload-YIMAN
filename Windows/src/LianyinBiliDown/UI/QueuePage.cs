using System.Diagnostics;
using System.Windows.Forms;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public sealed class QueuePage : UserControl
{
    private readonly IAppHost _host;
    private readonly TaskListView _list;
    private readonly LiangButton _pauseAllBtn, _resumeAllBtn, _clearBtn, _openDirBtn;
    private List<DownloadTask> _tasks = new();

    public QueuePage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _list = new TaskListView(host.Images);
        _pauseAllBtn = new LiangButton { Text = "全部暂停", Style = LiangButtonStyle.Outline, IconGlyph = "\uE769", Font = Theme.SmallBold, Radius = 11 };
        _resumeAllBtn = new LiangButton { Text = "全部继续", Style = LiangButtonStyle.Outline, IconGlyph = "\uE768", Font = Theme.SmallBold, Radius = 11 };
        _clearBtn = new LiangButton { Text = "清除已完成", Style = LiangButtonStyle.Ghost, IconGlyph = "\uE894", Font = Theme.SmallBold, Radius = 11 };
        _openDirBtn = new LiangButton { Text = "打开下载目录", Style = LiangButtonStyle.Primary, IconGlyph = "\uE8B7", Font = Theme.SmallBold, Radius = 11 };
        Controls.AddRange(new Control[] { _list, _pauseAllBtn, _resumeAllBtn, _clearBtn, _openDirBtn });

        _pauseAllBtn.Click += (_, _) => { _host.Tasks.PauseAll(); RefreshFromManager(); };
        _resumeAllBtn.Click += (_, _) => { _host.Tasks.ResumeAll(); RefreshFromManager(); };
        _clearBtn.Click += (_, _) => { _host.Tasks.ClearFinished(); RefreshFromManager(); };
        _openDirBtn.Click += (_, _) => OpenDownloadDirectory();

        _list.PauseRequested += id => WithTask(id, t => _host.Tasks.Pause(t));
        _list.ResumeRequested += id => WithTask(id, t => _host.Tasks.Resume(t));
        _list.RetryRequested += id => WithTask(id, t => _host.Tasks.Retry(t));
        _list.CancelRequested += id => WithTask(id, t => _host.Tasks.Cancel(t));
        _list.RemoveRequested += id => WithTask(id, t => { _host.Tasks.Remove(t); RefreshFromManager(); });
        _list.OpenRequested += id => WithTask(id, OpenFile);
        _list.OpenFolderRequested += id => WithTask(id, OpenFolder);
    }

    private void WithTask(Guid id, Action<DownloadTask> action)
    {
        var t = _host.Tasks.Snapshot().FirstOrDefault(x => x.Id == id);
        if (t is null) return;
        action(t);
        RefreshFromManager();
    }

    private void OpenFile(DownloadTask t)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(t.OutputPath) || !File.Exists(t.OutputPath))
            {
                MessageBox.Show(this, "还没有生成好的文件，任务可能尚未完成。", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Process.Start(new ProcessStartInfo(t.OutputPath) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, "无法打开文件：" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void OpenFolder(DownloadTask t)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(t.OutputPath) && File.Exists(t.OutputPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{t.OutputPath}\"") { UseShellExecute = true });
            }
            else if (!string.IsNullOrWhiteSpace(t.OutputPath) && Directory.Exists(Path.GetDirectoryName(t.OutputPath)))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.GetDirectoryName(t.OutputPath)}\"") { UseShellExecute = true });
            }
            else OpenDownloadDirectory();
        }
        catch (Exception ex) { MessageBox.Show(this, "无法打开文件夹：" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void OpenDownloadDirectory()
    {
        try
        {
            var dir = _host.Settings.DownloadDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, "无法打开下载目录：" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var padX = 28;
        var w = Math.Max(300, Width - padX * 2);
        var barY = 82;
        var right = padX + w;
        _openDirBtn.SetBounds(right - 142, barY, 142, 38);
        _pauseAllBtn.SetBounds(padX, barY, 106, 38);
        _resumeAllBtn.SetBounds(padX + 114, barY, 106, 38);
        _clearBtn.SetBounds(padX + 228, barY, 116, 38);
        _list.SetBounds(padX - 4, 132, w + 8, Math.Max(120, Height - 132 - 38));
    }

    public void RefreshFromManager()
    {
        _tasks = _host.Tasks.Snapshot();
        _list.SetTasks(_tasks);
        _pauseAllBtn.Enabled = _tasks.Any(t => t.Status is DownloadStatus.Queued or DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging);
        _resumeAllBtn.Enabled = _tasks.Any(t => t.Status == DownloadStatus.Paused);
        _clearBtn.Enabled = _tasks.Any(t => t.Status is DownloadStatus.Completed or DownloadStatus.Canceled);
        LayoutControls();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "任务队列", Theme.H1, Theme.Ink, new Rectangle(28, 14, 300, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        var active = _tasks.Count(t => t.Status is DownloadStatus.Resolving or DownloadStatus.Downloading or DownloadStatus.Merging);
        var queued = _tasks.Count(t => t.Status == DownloadStatus.Queued);
        var done = _tasks.Count(t => t.Status == DownloadStatus.Completed);
        var failed = _tasks.Count(t => t.Status == DownloadStatus.Failed);
        var paused = _tasks.Count(t => t.Status == DownloadStatus.Paused);
        var sub = _tasks.Count == 0 ? "下载任务会整齐地排在这里，每一段进度都会被记住" :
            $"共 {_tasks.Count} 个任务  ·  进行中 {active}  ·  排队 {queued}  ·  已完成 {done}" + (paused > 0 ? $"  ·  已暂停 {paused}" : "") + (failed > 0 ? $"  ·  失败 {failed}" : "");
        Theme.Text(g, sub, Theme.Small, Theme.InkSecondary, new Rectangle(29, 48, Math.Max(200, Width - 300), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // 底部状态汇总
        var speed = _tasks.Where(t => t.Status == DownloadStatus.Downloading).Sum(t => t.SpeedBps);
        var bottomText = _tasks.Count == 0 ? "" : $"同时下载 {active} / {_host.Tasks.MaxConcurrent}  ·  总速度 {(speed > 0 ? Humanize.Speed(speed) : "—")}  ·  分段数 {_host.Settings.SegmentsPerTask}  ·  完成后可点击“播放 / 目录”";
        Theme.Text(g, bottomText, Theme.Tiny, Theme.InkMuted, new Rectangle(28, Height - 30, Math.Max(100, Width - 56), 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
