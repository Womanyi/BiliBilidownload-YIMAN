using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public sealed class InfoTile : Control
{
    private bool _hover;
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Glyph { get; set; } = "\uE946";
    public Color AccentColor { get; set; } = Theme.AccentDeep;
    public Color AccentColor2 { get; set; } = Theme.Accent;

    public InfoTile()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 86;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } base.OnKeyDown(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var r = new RectangleF(1, 1, Width - 2, Height - 6);
        Theme.FillRound(g, Color.FromArgb(10, 42, 32, 84), new RectangleF(r.X + 1, r.Y + 3, r.Width - 2, r.Height), 18);
        Theme.FillRound(g, _hover ? Theme.SurfaceSoft : Color.White, r, 18);
        Theme.DrawRound(g, _hover ? Theme.Alpha(AccentColor, 140) : Theme.Border, r, 18, _hover ? 1.4f : 1f);
        var ic = new RectangleF(r.X + 20, r.Y + (r.Height - 46) / 2f, 46, 46);
        Theme.GradientRound(g, AccentColor2, AccentColor, ic, 15f, 35f);
        Theme.Icon(g, Glyph, Theme.IconFont, Color.White, ic);
        var tx = r.X + 82;
        Theme.Text(g, Title, Theme.H3, Theme.Ink, new Rectangle((int)tx, (int)r.Y + 16, Math.Max(40, (int)(r.Width - 136)), 26), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, Subtitle, Theme.Small, Theme.InkSecondary, new Rectangle((int)tx, (int)r.Y + 42, Math.Max(40, (int)(r.Width - 136)), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Icon(g, "\uE76C", Theme.IconSmallFont, _hover ? AccentColor : Theme.InkMuted, new RectangleF(r.Right - 40, r.Y, 28, r.Height));
        if (Focused) Theme.DrawRound(g, Theme.Alpha(AccentColor, 150), new RectangleF(2.5f, 2.5f, Width - 6, Height - 10), 16, 1.4f);
    }
}

public sealed class AboutPage : UserControl
{
    private readonly IAppHost _host;
    private readonly InfoTile[] _tiles;

    public AboutPage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _tiles = new[]
        {
            new InfoTile { Title = "用户协议与免责声明", Subtitle = "使用前请了解的权利、义务与内容版权说明", Glyph = "\uE72E", AccentColor = Theme.AccentDeep, AccentColor2 = Theme.Accent },
            new InfoTile { Title = "更新日志", Subtitle = "每一次更新，都收进记忆里（当前 v" + AppInfo.Version + "）", Glyph = "\uE81C", AccentColor = Theme.Accent, AccentColor2 = Color.FromArgb(255, 158, 168) },
            new InfoTile { Title = "第三方开源许可", Subtitle = "FFmpeg · WebView2 · .NET 等组件的版权声明", Glyph = "\uE943", AccentColor = Color.FromArgb(61, 141, 226), AccentColor2 = Color.FromArgb(109, 188, 255) },
            new InfoTile { Title = "联系作者", Subtitle = AppInfo.Email + "  ·  点击发送邮件", Glyph = "\uE715", AccentColor = Theme.Success, AccentColor2 = Color.FromArgb(74, 211, 180) }
        };
        _tiles[0].Click += (_, _) => ShowDocument("用户协议与免责声明", AppInfo.Agreement);
        _tiles[1].Click += (_, _) => ShowDocument("更新日志", AppInfo.Changelog);
        _tiles[2].Click += (_, _) => ShowDocument("第三方开源许可", AppInfo.ThirdParty);
        _tiles[3].Click += (_, _) => OpenEmail();
        Controls.AddRange(_tiles);
    }

    private void ShowDocument(string title, string content)
    {
        if (string.IsNullOrWhiteSpace(content)) content = "文档资源暂未加载，请查看安装目录 docs 文件夹中的文档。";
        using var dlg = new DocumentDialog(title, content);
        dlg.ShowDialog(FindForm());
    }

    private void OpenEmail()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"mailto:{AppInfo.Email}?subject={Uri.EscapeDataString("关于 涟音 BiliDown v" + AppInfo.Version)}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"邮件地址：{AppInfo.Email}\n未能启动邮件程序：{ex.Message}", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private RectangleF HeroRect => new(28, 82, Math.Max(300, Width - 56), 176);
    private int TilesTop => 82 + 176 + 16;

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var w = Math.Max(300, Width - 56);
        var gap = 14;
        var tileW = (w - gap) / 2;
        for (var i = 0; i < _tiles.Length; i++)
        {
            var col = i % 2; var row = i / 2;
            _tiles[i].SetBounds(28 + col * (tileW + gap), TilesTop + row * 98, tileW, 86);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "关于", Theme.H1, Theme.Ink, new Rectangle(28, 14, 220, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "关于涟音、关于作者，也关于每一份被认真收藏的喜欢", Theme.Small, Theme.InkSecondary,
            new Rectangle(29, 47, Math.Max(200, Width - 300), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        var hero = HeroRect;
        Theme.FillRound(g, Color.FromArgb(10, 42, 32, 84), new RectangleF(hero.X + 1, hero.Y + 4, hero.Width - 2, hero.Height - 4), 22);
        Theme.GradientRound(g, Color.White, Color.FromArgb(253, 249, 255), hero, 22, 20f);
        Theme.DrawRound(g, Color.FromArgb(38, Theme.AccentEnd), hero, 22, 1f);
        var st = g.Save();
        using (var path = Theme.Round(hero, 22)) g.SetClip(path);
        using (var glow = new SolidBrush(Color.FromArgb(24, Theme.AccentEnd)))
            g.FillEllipse(glow, hero.Right - 230, hero.Y - 80, 320, 260);
        using (var glow2 = new SolidBrush(Color.FromArgb(22, Theme.Accent)))
            g.FillEllipse(glow2, hero.Right - 110, hero.Y + 70, 180, 180);
        g.Restore(st);

        var logo = new RectangleF(hero.X + 26, hero.Y + 26, 88, 88);
        Theme.DrawBrandMark(g, logo);
        var tx = hero.X + 136f;
        var titleW = Theme.Measure(AppInfo.Name, Theme.H1).Width;
        Theme.Text(g, AppInfo.Name, Theme.H1, Theme.Ink, new Rectangle((int)tx, (int)hero.Y + 18, 360, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        var verPill = new RectangleF(tx + titleW + 12, hero.Y + 24, 70, 26);
        Theme.FillRound(g, Theme.AccentSoft, verPill, 13);
        Theme.Text(g, "v" + AppInfo.Version, Theme.SmallBold, Theme.AccentDeep, Rectangle.Round(verPill), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, AppInfo.Tagline, Theme.Body, Theme.AccentDeep, new Rectangle((int)tx, (int)hero.Y + 58, Math.Max(100, (int)(hero.Width - 160)), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, "一个轻盈的哔哩哔哩视频、番剧与电影下载器；最高支持 4K 超清与 Hi-Res 无损音轨。", Theme.Small, Theme.InkSecondary,
            new Rectangle((int)tx, (int)hero.Y + 84, Math.Max(100, (int)(hero.Width - 160)), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        Theme.Text(g, "内置分段断点续传、网页扫码登录与 FFmpeg 无损封装，把喜欢的内容温柔留在本地。", Theme.Small, Theme.InkSecondary,
            new Rectangle((int)tx, (int)hero.Y + 106, Math.Max(100, (int)(hero.Width - 160)), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        var authorY = hero.Y + 136;
        Theme.Icon(g, "\uE77B", Theme.IconSmallFont, Theme.AccentDeep, new RectangleF(tx, authorY, 22, 24));
        Theme.Text(g, "作者：ManYi（LuLu）", Theme.SmallBold, Theme.Ink, new Rectangle((int)tx + 26, (int)authorY, 210, 24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Icon(g, "\uE715", Theme.TinyIconFont, Theme.InkSecondary, new RectangleF(tx + 226, authorY, 20, 24));
        Theme.Text(g, AppInfo.Email, Theme.Small, Theme.InkSecondary, new Rectangle((int)tx + 248, (int)authorY, Math.Max(100, (int)(hero.Right - tx - 270)), 24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        var copy = AppInfo.Copyright;
        var copyW = Theme.Measure(copy, Theme.Tiny).Width;
        Theme.Text(g, copy, Theme.Tiny, Theme.InkMuted, new Rectangle((int)hero.Right - copyW - 22, (int)hero.Y + 16, copyW + 4, 20), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        // 底部平台信息
        var infoY = TilesTop + 2 * 98 + 14;
        if (infoY + 24 < Height)
        {
            using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, 28, infoY, Width - 28, infoY);
            Theme.Text(g, "支持 Windows 10 1809 ～ Windows 11 26H2（x64）  ·  .NET 8 自包含  ·  FFmpeg 6.1.1 无损封装  ·  WebView2 网页登录", Theme.Tiny, Theme.InkMuted,
                new Rectangle(28, infoY + 8, Math.Max(100, Width - 56), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            Theme.Text(g, "涟音 BiliDown 与哔哩哔哩（Bilibili）官方无隶属关系；Bilibili 名称与商标归其权利人所有。", Theme.Tiny, Theme.InkMuted,
                new Rectangle(28, infoY + 28, Math.Max(100, Width - 56), 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}

public sealed class DocumentDialog : Form
{
    public DocumentDialog(string title, string content)
    {
        Text = title + " · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = Theme.Bg; ForeColor = Theme.Ink;
        ClientSize = new Size(780, 640);
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var header = new TextBlock
        {
            Text = title, Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Bg, Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
        };
        header.SetBounds(24, 16, 700, 36);
        var sub = new Label { Text = "涟音 BiliDown v" + AppInfo.Version + "  ·  " + AppInfo.Author, Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg, AutoSize = false };
        sub.SetBounds(25, 50, 700, 22);

        var box = new Panel { BackColor = Theme.Surface, Padding = new Padding(0) };
        box.SetBounds(24, 80, 732, 494);
        var text = new RichTextBox
        {
            Text = content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
            ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Ink,
            Font = new Font(Theme.UiFamily, 9.8f, FontStyle.Regular, GraphicsUnit.Point),
            DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical, WordWrap = true, TabStop = false
        };
        text.SetBounds(22, 18, 688, 458);
        text.Select(0, 0);
        box.Controls.Add(text);
        box.Resize += (_, _) => text.SetBounds(22, 18, box.Width - 44, box.Height - 36);

        var close = new LiangButton { Text = "知道了 ♪", Style = LiangButtonStyle.Primary, Radius = 12 };
        close.SetBounds(636, 588, 120, 38);
        close.Click += (_, _) => Close();
        AcceptButton = null;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Controls.AddRange(new Control[] { header, sub, box, close });
    }
}
