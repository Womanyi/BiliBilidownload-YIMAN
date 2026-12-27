using System.Windows.Forms;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public sealed class SettingsPage : UserControl
{
    private readonly IAppHost _host;
    private readonly CardPanel _locCard, _proxyCard, _downloadCard, _nameCard;
    private readonly PillTextBox _dirBox, _proxyBox, _templateBox;
    private readonly LiangButton _browseBtn, _saveBtn, _resetBtn;
    private readonly LiangComboBox _proxyModeCombo, _concurrencyCombo, _codecCombo;
    private readonly TrackBar _segmentsTrack;
    private readonly TextBlock _segmentsValue, _templateHint, _status, _locDesc, _downloadDesc;
    private readonly Label _lblDir, _lblName, _lblProxy, _lblProxyUrl, _lblConcurrency, _lblSegments, _lblCodec, _lblCodecHint, _lblSegHint;
    private bool _loading;

    public SettingsPage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _locCard = MakeCard();
        _proxyCard = MakeCard();
        _downloadCard = MakeCard();
        _nameCard = MakeCard();

        Label Head(CardPanel parent, string text) => new() { Text = text, Font = Theme.H3, ForeColor = Theme.Ink, BackColor = Theme.Surface, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        Label Sub(CardPanel parent, string text) => new() { Text = text, Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Surface, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        Label Field(CardPanel parent, string text) => new() { Text = text, Font = Theme.SmallBold, ForeColor = Theme.InkSecondary, BackColor = Theme.Surface, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };

        // -------- 下载位置
        var headLoc = Head(_locCard, "下载位置");
        _locDesc = new TextBlock { Text = "视频与音频会保存在这里，目录不存在时会自动创建", Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Surface };
        _dirBox = new PillTextBox { LeftIconGlyph = "\uE8B7", LeftPadding = 14, BoxColor = Theme.SurfaceSoft, Radius = 11, Placeholder = "选择下载保存目录" };
        _browseBtn = new LiangButton { Text = "浏览", IconGlyph = "\uE8DA", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _locCard.Controls.AddRange(new Control[] { headLoc, _locDesc, _dirBox, _browseBtn });

        // -------- 网络代理
        var headProxy = Head(_proxyCard, "网络代理");
        _lblProxy = Field(_proxyCard, "连接方式");
        _proxyModeCombo = new LiangComboBox { DropDownWidth = 190 };
        _proxyModeCombo.Items.AddRange(new object[] { "跟随系统代理", "不使用代理", "自定义代理" });
        _lblProxyUrl = Field(_proxyCard, "代理地址");
        _proxyBox = new PillTextBox { LeftPadding = 12, BoxColor = Theme.SurfaceSoft, Radius = 11, Placeholder = "http://127.0.0.1:7890" };
        _proxyCard.Controls.AddRange(new Control[] { headProxy, _lblProxy, _proxyModeCombo, _lblProxyUrl, _proxyBox });

        // -------- 下载设置
        var headDl = Head(_downloadCard, "下载设置");
        _downloadDesc = new TextBlock { Text = "下载引擎会按文件大小自动细分 4–64 个分段并并发拉取，日志不会记录你的 Cookie", Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Surface };
        _lblConcurrency = Field(_downloadCard, "同时下载任务（1–6）");
        _concurrencyCombo = new LiangComboBox { DropDownWidth = 150 };
        for (var i = 1; i <= 6; i++) _concurrencyCombo.Items.Add(i == 1 ? "1 个任务" : $"{i} 个任务");
        _lblSegments = Field(_downloadCard, "分段下载线程（4–64）");
        _segmentsTrack = new TrackBar
        {
            Minimum = 4, Maximum = 64, TickStyle = TickStyle.None, SmallChange = 4, LargeChange = 8,
            BackColor = Theme.Surface, AutoSize = false
        };
        _segmentsValue = new TextBlock { Font = Theme.BodyBold, ForeColor = Theme.AccentDeep, BackColor = Theme.Surface, Flags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding };
        _lblCodec = Field(_downloadCard, "默认视频编码偏好");
        _codecCombo = new LiangComboBox { DropDownWidth = 210 };
        _codecCombo.Items.AddRange(new object[] { "自动（HEVC 优先）", "HEVC / H.265", "AVC / H.264", "AV1" });
        _lblSegHint = new Label { Text = "大文件自动细分；线程越多，对网络与磁盘的占用越高", Font = Theme.Tiny, ForeColor = Theme.InkMuted, BackColor = Theme.Surface, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        _lblCodecHint = new Label { Text = "实际可用编码取决于片源与账号权益", Font = Theme.Tiny, ForeColor = Theme.InkMuted, BackColor = Theme.Surface, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        _downloadCard.Controls.AddRange(new Control[] { headDl, _downloadDesc, _lblConcurrency, _concurrencyCombo, _lblSegments, _segmentsTrack, _segmentsValue, _lblCodec, _codecCombo, _lblSegHint, _lblCodecHint });

        // -------- 文件名模板
        var headName = Head(_nameCard, "文件名模板");
        _lblName = Field(_nameCard, "保存文件名");
        _templateBox = new PillTextBox { LeftPadding = 12, BoxColor = Theme.SurfaceSoft, Radius = 11, Placeholder = "{title} [{quality}]" };
        _templateHint = new TextBlock
        {
            Text = "可用变量：{title} 完整标题 · {videoTitle} 作品名 · {episode} 剧集/分P · {page} 序号 · {quality} 画质与音质 · {audio} 音轨 · {bvid} 编号 · {author} 作者。示例：{title} [{quality}] →「作品名 [4K 超清 + Hi-Res 无损]」",
            Font = Theme.Tiny, ForeColor = Theme.InkMuted, BackColor = Theme.Surface,
            Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis
        };
        _nameCard.Controls.AddRange(new Control[] { headName, _lblName, _templateBox, _templateHint });

        _saveBtn = new LiangButton { Text = "保存设置", IconGlyph = "\uE74E", Style = LiangButtonStyle.Primary, Radius = 12 };
        _resetBtn = new LiangButton { Text = "恢复默认", IconGlyph = "\uE777", Style = LiangButtonStyle.Ghost, Radius = 12 };
        _status = new TextBlock { Font = Theme.Small, ForeColor = Theme.Success, BackColor = Theme.Bg };
        Controls.AddRange(new Control[] { _locCard, _proxyCard, _downloadCard, _nameCard, _saveBtn, _resetBtn, _status });

        _browseBtn.Click += (_, _) => BrowseFolder();
        _proxyModeCombo.SelectedIndexChanged += (_, _) => UpdateProxyEnabled();
        _segmentsTrack.ValueChanged += (_, _) => { if (!_loading) { _segmentsValue.Text = _segmentsTrack.Value + " 线程"; Invalidate(); } };
        _saveBtn.Click += (_, _) => SaveFromUi();
        _resetBtn.Click += (_, _) =>
        {
            var def = new AppSettings(); def.Normalize(); def.DownloadDirectory = AppPaths.DefaultDownloadDir;
            FillFromSettings(def);
            _host.UpdateSettings(def, true);
            _status.ForeColor = Theme.Success;
            _status.Text = "已恢复默认设置并保存♪";
        };
        FillFromSettings(host.Settings);
    }

    private static CardPanel MakeCard() => new() { Radius = 18 };

    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutControls(); }

    private void FillFromSettings(AppSettings s)
    {
        _loading = true;
        try
        {
            _dirBox.Text = s.DownloadDirectory;
            _proxyModeCombo.SelectedIndex = s.ProxyMode switch { "none" => 1, "custom" => 2, _ => 0 };
            _proxyBox.Text = s.ProxyUrl;
            _concurrencyCombo.SelectedIndex = Math.Clamp(s.MaxConcurrentTasks, 1, 6) - 1;
            _segmentsTrack.Value = Math.Clamp(s.SegmentsPerTask, 4, 64);
            _segmentsValue.Text = _segmentsTrack.Value + " 线程";
            _codecCombo.SelectedIndex = s.CodecPreference switch { "HEVC" => 1, "AVC" => 2, "AV1" => 3, _ => 0 };
            _templateBox.Text = s.FileNameTemplate;
            UpdateProxyEnabled();
        }
        finally { _loading = false; }
        _status.Text = "";
    }

    private void UpdateProxyEnabled()
    {
        var custom = _proxyModeCombo.SelectedIndex == 2;
        _proxyBox.Enabled = custom;
    }

    private void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "选择默认下载保存目录",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(_dirBox.Text) ? _dirBox.Text : AppPaths.DefaultDownloadDir,
            ShowNewFolderButton = true
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
    }

    private void SaveFromUi()
    {
        var s = new AppSettings
        {
            DownloadDirectory = _dirBox.Text.Trim(),
            ProxyMode = _proxyModeCombo.SelectedIndex == 2 ? "custom" : _proxyModeCombo.SelectedIndex == 1 ? "none" : "system",
            ProxyUrl = _proxyBox.Text.Trim(),
            MaxConcurrentTasks = _concurrencyCombo.SelectedIndex + 1,
            SegmentsPerTask = _segmentsTrack.Value,
            CodecPreference = _codecCombo.SelectedIndex switch { 1 => "HEVC", 2 => "AVC", 3 => "AV1", _ => "自动" },
            FileNameTemplate = _templateBox.Text.Trim()
        };
        if (string.IsNullOrWhiteSpace(s.DownloadDirectory)) s.DownloadDirectory = AppPaths.DefaultDownloadDir;
        if (s.ProxyMode == "custom")
        {
            if (!Uri.TryCreate(s.ProxyUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                _status.ForeColor = Theme.Danger;
                _status.Text = "自定义代理地址需以 http:// 或 https:// 开头，例如 http://127.0.0.1:7890";
                return;
            }
        }
        try { Directory.CreateDirectory(s.DownloadDirectory); }
        catch (Exception ex)
        {
            _status.ForeColor = Theme.Danger;
            _status.Text = "无法使用该下载目录：" + ex.Message;
            return;
        }
        s.Normalize();
        _host.UpdateSettings(s, true);
        FillFromSettings(s);
        _status.ForeColor = Theme.Success;
        _status.Text = "设置已保存并生效，新加入的任务会使用这些选项♪";
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var padX = 28;
        var w = Math.Max(360, Width - padX * 2);
        var top = 82;
        var gap = 14;
        var locW = (int)((w - gap) * 0.53);
        var proxyW = w - gap - locW;
        _locCard.SetBounds(padX, top, locW, 132);
        _proxyCard.SetBounds(padX + locW + gap, top, proxyW, 132);
        _downloadCard.SetBounds(padX, top + 132 + gap, w, 162);
        _nameCard.SetBounds(padX, top + 132 + gap + 162 + gap, w, 116);
        var bottomY = Math.Max(_nameCard.Bottom + 12, Height - 54);

        // 下载位置卡片
        _locCard.Controls[0].SetBounds(22, 12, locW - 44, 28);
        _locDesc.SetBounds(22, 40, locW - 44, 20);
        _dirBox.SetBounds(22, 72, Math.Max(80, locW - 22 - 20 - 90 - 10), 38);
        _browseBtn.SetBounds(_dirBox.Right + 10, 72, 90, 38);

        // 代理卡片
        var pc = _proxyCard;
        pc.Controls[0].SetBounds(22, 12, proxyW - 44, 28);
        var half = (proxyW - 44 - 12) / 2;
        _lblProxy.SetBounds(22, 52, Math.Max(60, half), 20);
        _proxyModeCombo.SetBounds(22, 76, Math.Max(120, half), 32);
        _lblProxyUrl.SetBounds(22 + half + 12, 52, Math.Max(60, proxyW - 44 - half - 12), 20);
        _proxyBox.SetBounds(22 + half + 12, 76, Math.Max(80, proxyW - 22 - 22 - half - 12), 32);

        // 下载设置卡片
        var dc = _downloadCard;
        dc.Controls[0].SetBounds(22, 12, w - 44, 28);
        _downloadDesc.SetBounds(22, 38, w - 44, 20);
        var colW = (w - 44 - 48) / 3;
        var x1 = 22; var x2 = x1 + colW + 24; var x3 = x2 + colW + 24;
        _lblConcurrency.SetBounds(x1, 70, colW, 22);
        _concurrencyCombo.SetBounds(x1, 96, Math.Min(170, colW), 32);
        _lblSegments.SetBounds(x2, 70, colW, 22);
        _segmentsTrack.SetBounds(x2, 96, Math.Max(60, colW - 90), 34);
        _segmentsValue.SetBounds(x2 + Math.Max(60, colW - 90) + 4, 96, Math.Max(60, colW - Math.Max(60, colW - 90) - 4), 34);
        _lblSegHint.SetBounds(x2, 132, colW + 30, 18);
        _lblCodec.SetBounds(x3, 70, colW, 22);
        _codecCombo.SetBounds(x3, 96, Math.Min(220, colW), 32);
        _lblCodecHint.SetBounds(x3, 132, colW, 18);

        // 文件名模板
        var nc = _nameCard;
        nc.Controls[0].SetBounds(22, 10, w - 44, 26);
        _lblName.SetBounds(22, 42, 78, 32);
        _templateBox.SetBounds(104, 42, Math.Min(286, w - 140), 34);
        var hintX = 104 + Math.Min(286, w - 140) + 20;
        _templateHint.SetBounds(hintX, 38, Math.Max(100, w - hintX - 22), 68);

        _saveBtn.SetBounds(padX + w - 124, bottomY, 124, 40);
        _resetBtn.SetBounds(_saveBtn.Left - 108, bottomY, 100, 40);
        _status.SetBounds(28, bottomY + 6, Math.Max(100, _resetBtn.Left - 28 - 18), 28);
    }

    public void ReloadFromHost()
    {
        FillFromSettings(_host.Settings);
        LayoutControls();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "设置", Theme.H1, Theme.Ink, new Rectangle(28, 14, 220, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "把下载习惯调成你喜欢的样子；设置保存在本机，退出后依然记得", Theme.Small, Theme.InkSecondary,
            new Rectangle(29, 47, Math.Max(200, Width - 310), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
