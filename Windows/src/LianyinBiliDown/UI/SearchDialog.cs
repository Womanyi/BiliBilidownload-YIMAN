using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>搜索 B 站视频 / 番剧，分页浏览结果并一键送回下载页解析。</summary>
public sealed class SearchDialog : Form
{
    private readonly IAppHost _host;
    private readonly PillTextBox _keywordBox;
    private readonly LiangComboBox _typeCombo;
    private readonly LiangButton _searchBtn;
    private readonly LiangButton _prevBtn;
    private readonly LiangButton _nextBtn;
    private readonly LiangButton _closeBtn;
    private readonly Label _status;
    private readonly Label _pageLabel;
    private readonly FlowLayoutPanel _list;
    private readonly List<SearchResultCard> _cards = new();
    private CancellationTokenSource? _cts;
    private bool _loading;
    private bool _suppressAutoSearch;
    private int _version;
    private int _page = 1;
    private int _numPages = 1;
    private int _total;
    private string _keyword = "";
    private string _type = "video";

    public SearchDialog(IAppHost host)
    {
        _host = host;
        Text = "搜索视频 / 番剧 · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(920, 720);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var title = new TextBlock
        {
            Text = "搜索 B 站视频 / 番剧", Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
        };
        title.SetBounds(24, 14, 600, 34);
        var hint = new TextBlock
        {
            Text = "输入关键词搜索视频或番剧，点击结果即可解析并回到下载页；支持上一页 / 下一页翻页。",
            Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
        };
        hint.SetBounds(24, 48, 860, 22);

        _keywordBox = new PillTextBox
        {
            LeftIconGlyph = "\uE721", LeftPadding = 16, RightPadding = 12, Radius = 14,
            BoxColor = Theme.SurfaceSoft, BorderColor = Theme.Border, ShowClear = true,
            Placeholder = "输入关键词，例如：凡人修仙传、崩坏星穹铁道"
        };
        _keywordBox.SetBounds(24, 84, 610, 46);
        _typeCombo = new LiangComboBox();
        _typeCombo.Items.AddRange(new object[] { "视频", "番剧" });
        _typeCombo.SelectedIndex = 0;
        _typeCombo.SetBounds(646, 90, 112, 34);
        _searchBtn = new LiangButton { Text = "搜索", IconGlyph = "\uE721", Style = LiangButtonStyle.Primary, Radius = 12 };
        _searchBtn.SetBounds(770, 84, 126, 46);
        _searchBtn.Click += async (_, _) => await SearchAsync(1);
        _keywordBox.Input.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SearchAsync(1); }
        };
        _typeCombo.SelectedIndexChanged += async (_, _) => { if (!_suppressAutoSearch && _keyword.Length > 0 && !_loading) await SearchAsync(1); };

        _status = new Label
        {
            Text = "输入关键词开始搜索。未登录也可搜索；若提示 412，请稍等几秒再试或先登录。",
            AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkMuted, Font = Theme.Tiny,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _status.SetBounds(24, 140, 872, 24);

        _list = new FlowLayoutPanel
        {
            AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Theme.Bg, Padding = new Padding(0)
        };
        _list.SetBounds(24, 168, 872, 480);
        _list.Resize += (_, _) => ResizeCards();

        _prevBtn = new LiangButton { Text = "上一页", Style = LiangButtonStyle.Outline, Radius = 11, Font = Theme.SmallBold };
        _prevBtn.SetBounds(24, 664, 92, 36);
        _prevBtn.Click += async (_, _) => { if (_page > 1 && !_loading) await SearchAsync(_page - 1); };
        _pageLabel = new Label
        {
            Text = "第 0 / 0 页", AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkSecondary, Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleCenter
        };
        _pageLabel.SetBounds(124, 664, 400, 36);
        _nextBtn = new LiangButton { Text = "下一页", Style = LiangButtonStyle.Outline, Radius = 11, Font = Theme.SmallBold };
        _nextBtn.SetBounds(532, 664, 92, 36);
        _nextBtn.Click += async (_, _) => { if (_page < _numPages && !_loading) await SearchAsync(_page + 1); };
        _closeBtn = new LiangButton { Text = "关闭", Style = LiangButtonStyle.Ghost, Radius = 11, Font = Theme.SmallBold };
        _closeBtn.SetBounds(804, 664, 92, 36);
        _closeBtn.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { title, hint, _keywordBox, _typeCombo, _searchBtn, _status, _list, _prevBtn, _pageLabel, _nextBtn, _closeBtn });
        UpdatePager();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _keywordBox.FocusInput();
    }

    public int ResultCount => _cards.Count;
    public string StatusText => _status.Text;
    public int CurrentPage => _page;
    public int NumPages => _numPages;
    public int TotalResults => _total;
    public string KeywordText => _keywordBox.Text;

    /// <summary>界面冒烟测试：设置关键词与类型并执行搜索，返回是否拿到结果。</summary>
    public async Task<bool> TestSearchAsync(string keyword, int typeIndex, int page = 1)
    {
        _suppressAutoSearch = true;
        _keywordBox.Text = keyword;
        _typeCombo.SelectedIndex = Math.Clamp(typeIndex, 0, _typeCombo.Items.Count - 1);
        _suppressAutoSearch = false;
        _keyword = "";
        await SearchAsync(page);
        return _cards.Count > 0;
    }

    public void TestClearKeyword() => _keywordBox.Input.Text = "";

    private void ResizeCards()
    {
        var w = Math.Max(320, _list.ClientSize.Width - (_list.VerticalScroll.Visible ? 20 : 6));
        foreach (var c in _cards) c.Width = w;
    }

    private void UpdatePager()
    {
        _prevBtn.Enabled = !_loading && _page > 1;
        _nextBtn.Enabled = !_loading && _page < _numPages;
        _pageLabel.Text = _numPages > 0 && _total > 0 ? $"第 {_page} / {_numPages} 页  ·  共 {_total} 条结果" : "还没有结果";
    }

    private async Task SearchAsync(int page)
    {
        var keyword = _keywordBox.Text.Trim();
        if (keyword.Length == 0)
        {
            _status.ForeColor = Theme.Warning;
            _status.Text = "请输入要搜索的关键词。";
            _keywordBox.FocusInput();
            return;
        }
        if (_loading) _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var version = ++_version;
        _loading = true;
        _keyword = keyword;
        _type = _typeCombo.SelectedIndex == 1 ? "bangumi" : "video";
        _searchBtn.Enabled = false;
        _status.ForeColor = Theme.AccentDeep;
        _status.Text = $"正在搜索「{keyword}」第 {page} 页…";
        UpdatePager();
        try
        {
            var result = await _host.Api.SearchAsync(keyword, _type, page, ct);
            if (version != _version || IsDisposed) return;
            _page = result.Page;
            _numPages = Math.Max(1, result.NumPages);
            _total = result.Total;
            BuildCards(result.Items);
            _status.ForeColor = result.Items.Count == 0 ? Theme.Warning : Theme.InkMuted;
            _status.Text = result.Items.Count == 0 ? "没有找到相关结果，换个关键词试试吧♪" : $"搜索「{keyword}」 · {_typeCombo.SelectedItem} · 第 {_page} / {_numPages} 页";
            _list.AutoScrollPosition = new Point(0, 0);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != _version || IsDisposed) return;
            _status.ForeColor = Theme.Danger;
            _status.Text = "搜索失败：" + ex.Message;
        }
        finally
        {
            if (version == _version && !IsDisposed)
            {
                _loading = false;
                _searchBtn.Enabled = true;
                UpdatePager();
            }
        }
    }

    private void BuildCards(List<SearchResult> items)
    {
        foreach (var c in _cards) c.Dispose();
        _cards.Clear();
        _list.Controls.Clear();
        foreach (var item in items)
        {
            var card = new SearchResultCard(_host.Images, item);
            card.Width = Math.Max(320, _list.ClientSize.Width - 6);
            card.Height = 98;
            card.Margin = new Padding(0, 0, 0, 10);
            card.OpenRequested += async _ => await OpenResultAsync(item);
            _list.Controls.Add(card);
            _cards.Add(card);
        }
        ResizeCards();
    }

    private async Task OpenResultAsync(SearchResult item)
    {
        if (!item.IsPlayable) return;
        Close();
        try { await _host.OpenDownloadLinkAsync(item.Link); }
        catch (Exception ex) { AppLog.Warn("search open failed: " + ex.Message); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try { _cts?.Cancel(); } catch { }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { try { _cts?.Cancel(); _cts?.Dispose(); } catch { } }
        base.Dispose(disposing);
    }
}

/// <summary>搜索结果卡片：封面、标题、UP 主 / 时长 / 类型与“解析下载”提示。</summary>
public sealed class SearchResultCard : Control
{
    private readonly ImageLoader _images;
    private bool _hover;
    public SearchResult Item { get; }
    public event Action<SearchResultCard>? OpenRequested;

    public SearchResultCard(ImageLoader images, SearchResult item)
    {
        _images = images;
        Item = item;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Cursor = Cursors.Hand;
        Height = 98;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) OpenRequested?.Invoke(this);
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        var rect = new RectangleF(1, 1, Width - 2, Height - 8);
        Theme.FillRound(g, Color.FromArgb(10, 42, 32, 84), new RectangleF(rect.X + 1, rect.Y + 3, rect.Width - 2, rect.Height), 17);
        Theme.FillRound(g, _hover ? Theme.SurfaceSoft : Color.White, rect, 17);
        Theme.DrawRound(g, _hover ? Theme.Alpha(Theme.AccentDeep, 120) : Theme.Border, rect, 17, _hover ? 1.5f : 1f);

        var cover = new RectangleF(16, rect.Y + 12, 128, 72);
        var img = _images.TryGetOrRequest(Item.CoverUrl);
        var state = g.Save();
        using (var path = Theme.Round(cover, 11)) g.SetClip(path);
        if (img is not null)
        {
            var sr = img.Width / (double)img.Height;
            var dr = cover.Width / cover.Height;
            RectangleF src;
            if (sr > dr) { var w = (float)(img.Height * dr); src = new RectangleF((float)((img.Width - w) / 2), 0, w, img.Height); }
            else { var h = (float)(img.Width / dr); src = new RectangleF(0, (float)((img.Height - h) / 2), img.Width, h); }
            g.DrawImage(img, cover, src, GraphicsUnit.Pixel);
        }
        else
        {
            Theme.GradientRound(g, Color.FromArgb(236, 231, 255), Color.FromArgb(253, 232, 241), cover, 0, 35f);
            Theme.Icon(g, Item.IsBangumi ? "\uE7F4" : "\uE714", Theme.IconLargeFont, Theme.Alpha(Theme.AccentDeep, 150), cover);
        }
        g.Restore(state);

        var badgeText = Item.IsBangumi ? (string.IsNullOrWhiteSpace(Item.Badge) ? "番剧" : Item.Badge) : "视频";
        var badgeW = Math.Max(44, badgeText.Length * 14 + 18);
        var badge = new RectangleF(cover.Right + 14, rect.Y + 12, badgeW, 22);
        Theme.FillRound(g, Item.IsBangumi ? Theme.PurpleSoft : Theme.AccentSoft, badge, 8);
        Theme.Text(g, badgeText, Theme.Tiny, Theme.AccentDeep, Rectangle.Round(badge), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var btnW = 92f;
        var btnRect = new RectangleF(rect.Right - 14 - btnW, rect.Y + 12, btnW, 26);
        Theme.FillRound(g, _hover ? Theme.Accent : Theme.AccentSoft, btnRect, 9);
        Theme.Text(g, "解析下载", Theme.SmallBold, _hover ? Color.White : Theme.AccentDeep, Rectangle.Round(btnRect), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var titleX = cover.Right + 14;
        var titleW = Math.Max(100, Width - (int)titleX - 24);
        Theme.Text(g, Item.Title, Theme.BodyBold, Theme.Ink, new Rectangle((int)titleX, (int)rect.Y + 36, titleW, 24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(Item.Meta)) meta.Add(Item.Meta);
        if (!Item.IsBangumi && Item.PlayCount > 0) meta.Add("播放 " + FormatCount(Item.PlayCount));
        Theme.Text(g, string.Join("  ·  ", meta), Theme.Small, Theme.InkSecondary, new Rectangle((int)titleX, (int)rect.Y + 61, titleW, 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    private static string FormatCount(long value)
    {
        if (value >= 100_000_000) return $"{value / 100_000_000.0:0.#} 亿";
        if (value >= 10_000) return $"{value / 10_000.0:0.#} 万";
        return value.ToString();
    }
}
