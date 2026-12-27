using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>稍后再看 / 收藏夹快速访问页。</summary>
public sealed class LibraryPage : UserControl
{
    private readonly IAppHost _host;
    private readonly LiangButton _tabLater, _tabFavorite;
    private readonly LiangButton _refreshBtn, _selectAllBtn, _downloadBtn, _loginBtn;
    private readonly LiangButton _prevPageBtn, _nextPageBtn, _loadMoreBtn;
    private readonly Label _pageLabel;
    private readonly LiangComboBox _folderCombo;
    private readonly FlowLayoutPanel _list;
    private readonly Label _status;
    private readonly List<LibraryCard> _cards = new();
    private readonly List<FavoriteFolder> _folders = new();
    private CancellationTokenSource? _cts;
    private int _loadVersion;
    private bool _loading;
    private bool _favoriteMode;
    private readonly List<LibraryItem> _favoriteItems = new();
    private int _favoritePage = 1;
    private int _favoriteTotal;
    private int _favoriteNumPages = 1;
    private bool _favoriteHasMore;

    public LibraryPage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _tabLater = new LiangButton { Text = "稍后再看", IconGlyph = "\uE81C", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        _tabFavorite = new LiangButton { Text = "收藏夹", IconGlyph = "\uE734", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _refreshBtn = new LiangButton { Text = "刷新", IconGlyph = "\uE72C", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        _selectAllBtn = new LiangButton { Text = "全选", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        _downloadBtn = new LiangButton { Text = "下载选中", IconGlyph = "\uE896", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        _loginBtn = new LiangButton { Text = "登录 B 站", IconGlyph = "\uE77B", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 12 };
        _prevPageBtn = new LiangButton { Text = "上一页", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 10, Visible = false };
        _nextPageBtn = new LiangButton { Text = "下一页", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 10, Visible = false };
        _loadMoreBtn = new LiangButton { Text = "加载更多", IconGlyph = "\uE896", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 10, Visible = false };
        _pageLabel = new Label
        {
            AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkSecondary, Font = Theme.Tiny,
            TextAlign = ContentAlignment.MiddleLeft, Text = ""
        };
        _folderCombo = new LiangComboBox { Visible = false, DropDownWidth = 300 };
        _list = new FlowLayoutPanel
        {
            AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Theme.Bg, Padding = new Padding(0)
        };
        _status = new Label
        {
            AutoSize = false, BackColor = Theme.Bg, ForeColor = Theme.InkMuted, Font = Theme.Tiny,
            TextAlign = ContentAlignment.MiddleLeft, Text = "登录后可快速查看稍后再看与收藏夹。"
        };
        Controls.AddRange(new Control[] { _tabLater, _tabFavorite, _refreshBtn, _selectAllBtn, _downloadBtn, _folderCombo, _prevPageBtn, _nextPageBtn, _loadMoreBtn, _pageLabel, _list, _status, _loginBtn });

        _tabLater.Click += async (_, _) => await SwitchTabAsync(false);
        _tabFavorite.Click += async (_, _) => await SwitchTabAsync(true);
        _refreshBtn.Click += async (_, _) => await RefreshAsync();
        _selectAllBtn.Click += (_, _) => ToggleSelectAll();
        _downloadBtn.Click += async (_, _) => await DownloadSelectedAsync();
        _loginBtn.Click += (_, _) => _host.ShowLogin();
        _prevPageBtn.Click += async (_, _) => { if (!_loading && _favoritePage > 1) await LoadFavoritesAsync(page: _favoritePage - 1); };
        _nextPageBtn.Click += async (_, _) => { if (!_loading && _favoritePage < _favoriteNumPages) await LoadFavoritesAsync(page: _favoritePage + 1); };
        _loadMoreBtn.Click += async (_, _) => { if (!_loading && _favoriteHasMore) await LoadFavoritesAsync(page: _favoritePage + 1, append: true); };
        _folderCombo.SelectedIndexChanged += async (_, _) => { if (!_loading && _folderCombo.SelectedIndex >= 0) await LoadFavoritesAsync(); };
        _list.Resize += (_, _) => ResizeCards();
    }

    public void OnAccountChanged()
    {
        if (IsLoggedIn) _ = RefreshAsync();
        else ClearState("登录后可快速查看稍后再看与收藏夹。");
    }

    private bool IsLoggedIn => _host.Credentials.HasCookie && _host.Api.CurrentUser.IsLogin;
    public string DebugSummary => $"loggedIn={IsLoggedIn} loading={_loading} favoriteMode={_favoriteMode} cards={_cards.Count} folders={_folders.Count} status=[{_status.Text}]";
    public Task SwitchToFavoritesForTestAsync() => SwitchTabAsync(true);
    public Task SwitchToWatchLaterForTestAsync() => SwitchTabAsync(false);
    public async Task SelectFolderForTestAsync(int index)
    {
        if (index >= 0 && index < _folderCombo.Items.Count)
        {
            _folderCombo.SelectedIndex = index;
            await Task.Delay(900);
        }
    }
    public int CardCount => _cards.Count;
    public int CurrentFavoritePage => _favoritePage;
    public int FavoriteTotal => _favoriteTotal;
    public Task NextFavoritePageForTestAsync() => LoadFavoritesAsync(page: _favoritePage + 1, append: false);
    public Task LoadMoreForTestAsync() => LoadFavoritesAsync(page: _favoritePage + 1, append: true);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var padX = 28;
        var w = Math.Max(360, Width - padX * 2);
        _tabLater.SetBounds(padX, 82, 104, 36);
        _tabFavorite.SetBounds(_tabLater.Right + 8, 82, 92, 36);
        _folderCombo.SetBounds(_tabFavorite.Right + 14, 84, 220, 32);
        _refreshBtn.SetBounds(padX + w - 74, 82, 74, 36);
        _downloadBtn.SetBounds(_refreshBtn.Left - 8 - 112, 82, 112, 36);
        _selectAllBtn.SetBounds(_downloadBtn.Left - 8 - 64, 82, 64, 36);
        var bottomReserve = _favoriteMode ? 92 : 34;
        _list.SetBounds(padX, 132, w, Math.Max(80, Height - 132 - bottomReserve));
        var pageY = Height - 74;
        _prevPageBtn.SetBounds(padX, pageY, 78, 34);
        _nextPageBtn.SetBounds(padX + 86, pageY, 78, 34);
        _loadMoreBtn.SetBounds(padX + 172, pageY, 108, 34);
        _pageLabel.SetBounds(padX + 290, pageY, Math.Max(100, w - 292), 34);
        _status.SetBounds(padX, Height - 30, w, 22);
        _loginBtn.SetBounds(Width / 2 - 72, Math.Max(240, Height / 2 - 20), 144, 42);
        ResizeCards();
        _folderCombo.Visible = _favoriteMode;
        _prevPageBtn.Visible = _favoriteMode;
        _nextPageBtn.Visible = _favoriteMode;
        _loadMoreBtn.Visible = _favoriteMode;
        _pageLabel.Visible = _favoriteMode;
    }

    private void ResizeCards()
    {
        var width = Math.Max(300, _list.ClientSize.Width - (_list.VerticalScroll.Visible ? 20 : 6));
        foreach (var c in _cards) c.Width = width;
    }

    private async Task SwitchTabAsync(bool favorite)
    {
        if (_favoriteMode == favorite && !_loading) return;
        _favoriteMode = favorite;
        _tabLater.Style = favorite ? LiangButtonStyle.Ghost : LiangButtonStyle.Primary;
        _tabFavorite.Style = favorite ? LiangButtonStyle.Primary : LiangButtonStyle.Ghost;
        _tabLater.Invalidate(); _tabFavorite.Invalidate();
        _folderCombo.Visible = favorite;
        await RefreshAsync();
    }

    private void ClearState(string status)
    {
        _loadVersion++;
        _cts?.Cancel();
        _loading = false;
        foreach (var c in _cards) c.Dispose();
        _cards.Clear();
        _favoriteItems.Clear();
        _favoritePage = 1; _favoriteTotal = 0; _favoriteNumPages = 1; _favoriteHasMore = false;
        _pageLabel.Text = "";
        _prevPageBtn.Enabled = false; _nextPageBtn.Enabled = false; _loadMoreBtn.Enabled = false;
        _list.Controls.Clear();
        _downloadBtn.Enabled = false;
        _selectAllBtn.Enabled = false;
        _prevPageBtn.Enabled = false; _nextPageBtn.Enabled = false; _loadMoreBtn.Enabled = false;
        _loginBtn.Visible = !IsLoggedIn;
        _status.Text = status;
        _status.ForeColor = Theme.InkMuted;
        ResizeCards();
        Invalidate();
    }

    private async Task RefreshAsync()
    {
        if (!IsLoggedIn)
        {
            ClearState("还没有登录 B 站，登录后即可快速访问稍后再看与收藏夹。");
            return;
        }
        _cts?.Cancel(); _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var version = ++_loadVersion;
        _loading = true;
        _loginBtn.Visible = false;
        _status.Text = _favoriteMode ? "正在读取收藏夹…" : "正在读取稍后再看…";
        _status.ForeColor = Theme.AccentDeep;
        _downloadBtn.Enabled = false;
        _selectAllBtn.Enabled = false;
        try
        {
            if (!_favoriteMode)
            {
                _folderCombo.Visible = false;
                var items = await _host.Api.GetWatchLaterAsync(ct);
                if (version != _loadVersion) return;
                BuildCards(items);
            }
            else
            {
                if (_folders.Count == 0)
                {
                    _folders.AddRange(await _host.Api.GetFavoriteFoldersAsync(ct));
                    if (version != _loadVersion) return;
                    _folderCombo.Items.Clear();
                    foreach (var f in _folders) _folderCombo.Items.Add(f);
                    if (_folderCombo.Items.Count > 0) _folderCombo.SelectedIndex = 0;
                    _folderCombo.Visible = true;
                }
                if (_folderCombo.SelectedIndex < 0 && _folderCombo.Items.Count > 0) _folderCombo.SelectedIndex = 0;
                _favoritePage = 1;
                await LoadFavoritesAsync(version, 1, false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != _loadVersion) return;
            AppLog.Warn("library load: " + ex.Message);
            ClearState("读取失败：" + ex.Message);
            _loginBtn.Visible = !IsLoggedIn;
        }
        finally
        {
            if (version == _loadVersion)
            {
                _loading = false;
                _refreshBtn.Enabled = true;
                _downloadBtn.Enabled = _cards.Any(c => c.Checked);
                _selectAllBtn.Enabled = _cards.Count > 0;
            }
        }
    }

    private async Task LoadFavoritesAsync(int? expectedVersion = null, int page = 1, bool append = false)
    {
        var version = expectedVersion ?? _loadVersion;
        if (_folderCombo.SelectedItem is not FavoriteFolder folder) { BuildCards(new List<LibraryItem>()); return; }
        _loading = true;
        _prevPageBtn.Enabled = false; _nextPageBtn.Enabled = false; _loadMoreBtn.Enabled = false;
        _status.Text = $"正在读取收藏夹「{folder.Title}」第 {page} 页…";
        _status.ForeColor = Theme.AccentDeep;
        try
        {
            var result = await _host.Api.GetFavoritePageAsync(folder.Id, page, 40, _cts?.Token ?? CancellationToken.None);
            if (version != _loadVersion) return;
            _favoritePage = result.Page;
            _favoriteTotal = result.Total;
            _favoriteNumPages = Math.Max(1, result.NumPages);
            _favoriteHasMore = result.HasMore && result.Items.Count > 0;
            if (append)
            {
                var existing = new HashSet<string>(_favoriteItems.Select(i => i.LinkOrVideo), StringComparer.Ordinal);
                foreach (var item in result.Items) if (existing.Add(item.LinkOrVideo)) _favoriteItems.Add(item);
                BuildCards(_favoriteItems, preserveSelection: true);
            }
            else
            {
                _favoriteItems.Clear();
                _favoriteItems.AddRange(result.Items);
                BuildCards(_favoriteItems);
            }
            UpdateFavoriteStatus(folder);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != _loadVersion) return;
            AppLog.Warn("favorite load: " + ex.Message);
            ClearState("读取收藏夹失败：" + ex.Message);
            _folderCombo.Visible = true;
        }
        finally
        {
            if (version == _loadVersion)
            {
                _loading = false;
                UpdatePager();
                _downloadBtn.Enabled = _cards.Any(c => c.Checked);
                _selectAllBtn.Enabled = _cards.Count > 0;
            }
        }
    }

    private void UpdateFavoriteStatus(FavoriteFolder folder)
    {
        var total = _favoriteTotal > 0 ? _favoriteTotal : _favoriteItems.Count;
        _status.Text = $"收藏夹「{folder.Title}」  ·  第 {_favoritePage} / {_favoriteNumPages} 页  ·  已加载 {_favoriteItems.Count} / 共 {total} 条  ·  单击选择，双击标题解析";
        _status.ForeColor = Theme.InkMuted;
    }

    private void UpdatePager()
    {
        _prevPageBtn.Enabled = !_loading && _favoriteMode && _favoritePage > 1;
        _nextPageBtn.Enabled = !_loading && _favoriteMode && _favoritePage < _favoriteNumPages;
        _loadMoreBtn.Enabled = !_loading && _favoriteMode && _favoriteHasMore && _favoritePage < _favoriteNumPages;
        var total = _favoriteTotal > 0 ? _favoriteTotal : _favoriteItems.Count;
        _pageLabel.Text = _favoriteMode && _favoriteItems.Count > 0
            ? $"第 {_favoritePage} / {_favoriteNumPages} 页  ·  已加载 {_favoriteItems.Count} 条  ·  共 {total} 条"
            : "";
    }

    private void BuildCards(List<LibraryItem> items, bool preserveSelection = false)
    {
        var checkedKeys = preserveSelection ? _cards.Where(c => c.Checked).Select(c => c.Item.LinkOrVideo).ToHashSet(StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in _cards) c.Dispose();
        _cards.Clear();
        _list.Controls.Clear();
        foreach (var item in items)
        {
            var card = new LibraryCard(_host.Images, item);
            card.Width = Math.Max(300, _list.ClientSize.Width - 8);
            card.Height = 92;
            card.Margin = new Padding(0, 0, 0, 10);
            if (checkedKeys.Contains(item.LinkOrVideo)) card.SetChecked(true);
            card.CheckedChanged += _ => UpdateSelection();
            card.OpenRequested += async _ => await OpenDownloadAsync(item);
            _list.Controls.Add(card);
            _cards.Add(card);
        }
        _loginBtn.Visible = false;
        _selectAllBtn.Enabled = _cards.Count > 0;
        _status.Text = _cards.Count == 0
            ? (_favoriteMode ? "这个收藏夹还没有可下载的视频。" : "稍后再看还是空的，去 B 站收藏一些喜欢的内容吧♪")
            : (_favoriteMode ? _status.Text : $"共 {_cards.Count} 条  ·  单击卡片选择，双击标题可在下载页解析");
        _status.ForeColor = Theme.InkMuted;
        UpdateSelection();
        UpdatePager();
        ResizeCards();
    }

    private void UpdateSelection()
    {
        var selected = _cards.Count(c => c.Checked);
        _downloadBtn.Enabled = !_loading && selected > 0;
        _selectAllBtn.Text = _cards.Count > 0 && selected == _cards.Count ? "清空" : "全选";
        if (selected > 0 && !_loading) _status.Text = $"已选择 {selected} 条  ·  点击“下载选中”按最佳可用档位加入队列";
    }

    private void ToggleSelectAll()
    {
        var all = _cards.Count > 0 && _cards.All(c => c.Checked);
        foreach (var c in _cards) c.SetChecked(!all);
        UpdateSelection();
    }

    private async Task DownloadSelectedAsync()
    {
        var selected = _cards.Where(c => c.Checked).Select(c => c.Item).ToList();
        if (selected.Count == 0) return;
        _downloadBtn.Enabled = false;
        _selectAllBtn.Enabled = false;
        _status.ForeColor = Theme.AccentDeep;
        var added = 0;
        var failed = 0;
        var unsupported = 0;
        try
        {
            for (var i = 0; i < selected.Count; i++)
            {
                _status.Text = $"正在创建下载任务 {i + 1} / {selected.Count}…";
                try
                {
                    if (!selected[i].IsPlayable)
                    {
                        unsupported++;
                        continue;
                    }
                    var tasks = await QueuePlanner.FromLinkAsync(_host.Api, selected[i].LinkOrVideo, false, false,
                        _host.Settings.CodecPreference, CancellationToken.None);
                    if (tasks.Count > 0) { _host.Tasks.AddTasks(tasks); added += tasks.Count; }
                }
                catch (Exception ex)
                {
                    failed++;
                    AppLog.Warn("library download: " + selected[i].Title + " | " + ex.Message);
                }
            }
            _status.Text = $"已加入 {added} 个任务"
                + (unsupported > 0 ? $"，跳过 {unsupported} 条非视频 / 已失效收藏" : "")
                + (failed > 0 ? $"，{failed} 条失败（可查看日志或重新登录）" : "♪");
            _status.ForeColor = Theme.Success;
            if (added > 0) _host.Navigate("queue");
        }
        finally
        {
            _downloadBtn.Enabled = _cards.Any(c => c.Checked);
            _selectAllBtn.Enabled = _cards.Count > 0;
        }
    }

    private async Task OpenDownloadAsync(LibraryItem item)
    {
        if (!item.IsPlayable)
        {
            _status.Text = "这条收藏不是可解析的视频 / 番剧（可能是专栏、动态或已失效内容）。";
            _status.ForeColor = Theme.Warning;
            return;
        }
        try
        {
            await _host.OpenDownloadLinkAsync(item.LinkOrVideo);
        }
        catch (Exception ex)
        {
            _status.Text = "解析失败：" + ex.Message;
            _status.ForeColor = Theme.Danger;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "稍后再看 · 收藏夹", Theme.H1, Theme.Ink, new Rectangle(28, 14, 420, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "快速访问 B 站稍后再看与收藏夹，选中后直接交给下载队列", Theme.Small, Theme.InkSecondary,
            new Rectangle(29, 47, Math.Max(200, Width - 300), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>稍后再看 / 收藏夹中的单条卡片。</summary>
public sealed class LibraryCard : Control
{
    private readonly ImageLoader _images;
    private bool _checked;
    private bool _hover;
    public LibraryItem Item { get; }
    public event Action<LibraryCard>? CheckedChanged;
    public event Action<LibraryCard>? OpenRequested;

    public LibraryCard(ImageLoader images, LibraryItem item)
    {
        _images = images;
        Item = item;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Cursor = Cursors.Hand;
        Height = 92;
    }

    public bool Checked => _checked;
    public void SetChecked(bool value) { _checked = value; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Clicks == 2)
        {
            OpenRequested?.Invoke(this);
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            _checked = !_checked;
            Invalidate();
            CheckedChanged?.Invoke(this);
        }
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
        Theme.DrawRound(g, _checked ? Theme.Alpha(Theme.AccentDeep, 120) : Theme.Border, rect, 17, _checked ? 1.5f : 1f);
        var check = new RectangleF(16, rect.Y + (rect.Height - 20) / 2, 20, 20);
        if (_checked)
        {
            Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, check, 6, 20f);
            using var pen = new Pen(Color.White, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[]
            {
                new PointF(check.X + 5, check.Y + 10.4f), new PointF(check.X + 8.5f, check.Y + 13.8f), new PointF(check.X + 15.2f, check.Y + 6.4f)
            });
        }
        else
        {
            Theme.FillRound(g, Color.White, check, 6);
            Theme.DrawRound(g, Theme.BorderStrong, check, 6, 1.3f);
        }
        var cover = new RectangleF(50, rect.Y + 12, 112, 63);
        var img = _images.TryGetOrRequest(Item.CoverUrl);
        var state = g.Save();
        using (var path = Theme.Round(cover, 10)) g.SetClip(path);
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
            Theme.Icon(g, "\uE714", Theme.IconLargeFont, Theme.Alpha(Theme.AccentDeep, 150), cover);
        }
        g.Restore(state);
        var titleX = cover.Right + 16;
        Theme.Text(g, Item.Title, Theme.BodyBold, Item.IsPlayable ? Theme.Ink : Theme.InkMuted, new Rectangle((int)titleX, (int)rect.Y + 12, Math.Max(100, Width - (int)titleX - 24), 24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(Item.OwnerName)) meta.Add(Item.OwnerName);
        if (!string.IsNullOrWhiteSpace(Item.DurationText)) meta.Add(Item.DurationText);
        if (!string.IsNullOrWhiteSpace(Item.Badge)) meta.Add(Item.Badge);
        if (!Item.IsPlayable) meta.Add("非视频 / 不可下载");
        Theme.Text(g, string.Join("  ·  ", meta), Theme.Small, Theme.InkSecondary, new Rectangle((int)titleX, (int)rect.Y + 39, Math.Max(100, Width - (int)titleX - 24), 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        if (Item.ProgressMs > 0 && Item.DurationMs > 0)
        {
            var bar = new RectangleF(titleX, rect.Y + 64, Math.Max(60, Width - titleX - 32), 4);
            Theme.FillRound(g, Color.FromArgb(239, 235, 248), bar, 2);
            var p = Math.Clamp(Item.ProgressMs / (double)Item.DurationMs, 0, 1);
            Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, new RectangleF(bar.X, bar.Y, Math.Max(3f, (float)(bar.Width * p)), bar.Height), 2, 0f);
        }
        var hint = "双击解析";
        var hw = Theme.Measure(hint, Theme.Tiny).Width;
        Theme.Text(g, hint, Theme.Tiny, Theme.InkMuted, new Rectangle((int)rect.Right - hw - 18, (int)rect.Y + 12, hw + 4, 22), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
