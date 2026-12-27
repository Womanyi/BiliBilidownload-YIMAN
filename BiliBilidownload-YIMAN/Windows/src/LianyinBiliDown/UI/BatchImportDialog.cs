using System.Text;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>批量导入：一行一个链接 / 分享文本，自动解析并加入下载队列。</summary>
public sealed class BatchImportDialog : Form
{
    private readonly IAppHost _host;
    private readonly TextBox _input;
    private readonly RichTextBox _log;
    private readonly CheckBox _allMain;
    private readonly CheckBox _audioOnly;
    private readonly LiangButton _startBtn;
    private readonly LiangButton _closeBtn;
    private readonly Label _status;
    private CancellationTokenSource? _cts;
    private bool _running;

    public int ImportedTasks { get; private set; }

    public BatchImportDialog(IAppHost host)
    {
        _host = host;
        Text = "批量导入 · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(680, 650);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var title = new TextBlock
        {
            Text = "批量导入链接", Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
        };
        title.SetBounds(24, 14, 620, 34);
        var hint = new TextBlock
        {
            Text = "一行一个视频 / 番剧 / 电影链接或分享文本，最多 100 条。默认每个链接只导入当前正片；可勾选“导入全部正片”。",
            Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak
        };
        hint.SetBounds(24, 50, 630, 42);

        var inputCard = new CardPanel { Radius = 16 };
        inputCard.SetBounds(24, 96, 632, 150);
        _input = new TextBox
        {
            Multiline = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Ink,
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, AcceptsTab = false,
            PlaceholderText = "https://www.bilibili.com/video/BV...\nhttps://www.bilibili.com/bangumi/play/ep...\nhttps://b23.tv/..."
        };
        _input.SetBounds(16, 14, 600, 122);
        inputCard.Controls.Add(_input);
        inputCard.Resize += (_, _) => _input.SetBounds(16, 14, inputCard.Width - 32, inputCard.Height - 28);

        _allMain = new CheckBox
        {
            Text = "番剧 / 电影导入全部正片", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Theme.Bg,
            ForeColor = Theme.InkSecondary, Font = Theme.Small, Cursor = Cursors.Hand
        };
        _allMain.SetBounds(24, 262, 230, 26);
        _audioOnly = new CheckBox
        {
            Text = "仅下载音频", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Theme.Bg,
            ForeColor = Theme.InkSecondary, Font = Theme.Small, Cursor = Cursors.Hand
        };
        _audioOnly.SetBounds(268, 262, 140, 26);
        _status = new Label
        {
            Text = "等待开始…", AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkMuted,
            Font = Theme.Tiny, TextAlign = ContentAlignment.MiddleRight
        };
        _status.SetBounds(420, 262, 236, 26);

        var logCard = new CardPanel { Radius = 16 };
        logCard.SetBounds(24, 300, 632, 244);
        _log = new RichTextBox
        {
            BorderStyle = BorderStyle.None, ReadOnly = true, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary,
            Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, WordWrap = true
        };
        _log.SetBounds(16, 12, 600, 220);
        logCard.Controls.Add(_log);
        logCard.Resize += (_, _) => _log.SetBounds(16, 12, logCard.Width - 32, logCard.Height - 24);

        _startBtn = new LiangButton { Text = "开始导入", IconGlyph = "\uE8B5", Style = LiangButtonStyle.Primary, Radius = 12 };
        _closeBtn = new LiangButton { Text = "关闭", Style = LiangButtonStyle.Outline, Radius = 12 };
        _startBtn.SetBounds(ClientSize.Width - 24 - 132, 566, 132, 38);
        _closeBtn.SetBounds(_startBtn.Left - 92, 566, 84, 38);
        _startBtn.Click += async (_, _) => await StartImportAsync();
        _closeBtn.Click += (_, _) => { if (_running) _cts?.Cancel(); else Close(); };

        Controls.AddRange(new Control[] { title, hint, inputCard, _allMain, _audioOnly, _status, logCard, _closeBtn, _startBtn });
        FormClosing += (_, e) =>
        {
            if (!_running) return;
            _cts?.Cancel();
        };
    }

    private async Task StartImportAsync()
    {
        if (_running) return;
        var lines = _input.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToList();
        if (lines.Count == 0) { _status.Text = "请先粘贴至少一个链接。"; _status.ForeColor = Theme.Warning; return; }

        ImportedTasks = 0;
        _log.Clear();
        _running = true;
        _startBtn.Enabled = false;
        _closeBtn.Text = "取消";
        _cts = new CancellationTokenSource();
        _status.ForeColor = Theme.AccentDeep;
        try
        {
            for (var i = 0; i < lines.Count; i++)
            {
                _cts.Token.ThrowIfCancellationRequested();
                _status.Text = $"正在解析 {i + 1} / {lines.Count}…";
                try
                {
                    var tasks = await QueuePlanner.FromLinkAsync(_host.Api, lines[i], _allMain.Checked, _audioOnly.Checked,
                        _host.Settings.CodecPreference, _cts.Token);
                    if (tasks.Count > 0)
                    {
                        _host.Tasks.AddTasks(tasks);
                        ImportedTasks += tasks.Count;
                        AppendLog($"✓ {tasks.Count} 个任务  ·  {tasks[0].DisplayTitle}");
                    }
                    else AppendLog("… 未找到可下载内容：" + lines[i]);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    AppendLog("✗ " + ex.Message + "  ·  " + lines[i]);
                }
            }
            _status.ForeColor = Theme.Success;
            _status.Text = ImportedTasks > 0 ? $"完成，共加入 {ImportedTasks} 个任务♪" : "没有成功导入任何任务。";
            if (ImportedTasks > 0) AppendLog("—— 已加入任务队列，点击“关闭”后可在任务队列查看 ——");
        }
        catch (OperationCanceledException)
        {
            _status.ForeColor = Theme.InkSecondary;
            _status.Text = ImportedTasks > 0 ? $"已取消，已加入 {ImportedTasks} 个任务。" : "已取消。";
        }
        finally
        {
            _running = false;
            _startBtn.Enabled = true;
            _closeBtn.Text = "关闭";
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void AppendLog(string line)
    {
        _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }
}