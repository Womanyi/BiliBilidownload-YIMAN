using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public sealed class DownloadPage : UserControl
{
    private readonly IAppHost _host;
    private readonly CardPanel _searchCard;
    private readonly PillTextBox _input;
    private readonly LiangButton _parseBtn;
    private readonly LiangButton _pasteBtn;
    private readonly LiangButton _batchBtn;
    private readonly LiangButton _searchOnlineBtn;
    private readonly LiangButton _localBtn;
    private readonly LocalFilesPanel _localPanel;
    private readonly CollapsibleBar _filesBar;
    private readonly DownloadedFilesView _filesQuick;
    private readonly CardPanel _resultCard;
    private readonly CoverView _cover;
    private readonly PillTag _kindTag;
    private readonly PillTag _accessTag;
    private readonly TextBlock _titleLabel;
    private readonly TextBlock _metaLabel;
    private readonly TextBlock _descLabel;
    private readonly Label _lblVideo;
    private readonly Label _lblAudio;
    private readonly LiangComboBox _videoCombo;
    private readonly LiangComboBox _audioCombo;
    private readonly CheckBox _audioOnly;
    private readonly LiangButton _addBtn;
    private readonly LiangButton _previewBtn;
    private readonly LiangButton _moreBtn;
    private readonly NoticeBanner _banner;
    private readonly CardPanel _episodeCard;
    private readonly TextBlock _episodeHeader;
    private readonly TextBlock _episodeHint;
    private readonly LiangButton _selectMainBtn;
    private readonly LiangButton _clearBtn;
    private readonly EpisodeListView _episodeList;

    private MediaInfo? _media;
    private PlayInfo? _play;
    private EpisodeItem? _focusEp;
    private readonly List<VideoFormat> _videoOptions = new();
    private readonly List<AudioFormat> _audioOptions = new();
    private readonly HashSet<string> _initialChecked = new(StringComparer.Ordinal);
    private CancellationTokenSource? _parseCts;
    private CancellationTokenSource? _focusCts;
    private int _version;
    private bool _parsing;
    private bool _filling;
    private int _selectedQualityId;
    private int _selectedAudioId;
    private string _selectedCodec = "";
    private bool _audioOnlySelected;
    private bool _bannerShown;
    private bool _episodesShown;
    private readonly System.Windows.Forms.Timer _heroTimer;
    private int _heroPhase;

    public bool IsParsing => _parsing;
    public bool HasPlayInfo => _play is not null;
    public bool HasMedia => _media is not null;
    public string BannerText => _banner.Text;
    public string[] VideoOptionLabels => _videoOptions.Select(v => v.Label).ToArray();
    public string[] AudioOptionLabels => _audioOptions.Select(a => a.Label).ToArray();
    public string SelectedVideoLabel => _videoCombo.SelectedItem?.ToString() ?? "";
    public string SelectedAudioLabel => _audioCombo.SelectedItem?.ToString() ?? "";
    public bool AudioOnlyChecked { get => _audioOnly.Checked; set => _audioOnly.Checked = value; }
    public int EpisodeCardHeight => _episodeCard.Height;
    public int EpisodeListHeight => _episodeList.Height;
    public MediaInfo? CurrentMedia => _media;
    public EpisodeItem? CurrentEpisode => _focusEp;
    public PlayInfo? CurrentPlay => _play;
    public VideoFormat? CurrentVideoFormat => CurrentVideo;
    public AudioFormat? CurrentAudioFormat => CurrentAudio;

    public Task TestParseAsync(string input)
    {
        _input.Text = input;
        return ParseAsync();
    }

    public Task LoadLinkAsync(string link)
    {
        _input.Text = link;
        return ParseAsync();
    }

    public void TestAdd() => AddDownloads();
    public void TestCheckMain() => _episodeList.CheckMain(true);
    public void TestSelectVideo(int index) { if (index >= 0 && index < _videoCombo.Items.Count) _videoCombo.SelectedIndex = index; }
    public void TestSelectAudio(int index) { if (index >= 0 && index < _audioCombo.Items.Count) _audioCombo.SelectedIndex = index; }

    public DownloadPage(IAppHost host)
    {
        _host = host;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;

        _searchCard = new CardPanel { Radius = 20, Padding = new Padding(0) };
        _input = new PillTextBox
        {
            LeftIconGlyph = "\uE71B", LeftPadding = 16, RightPadding = 12, Radius = 14,
            BoxColor = Theme.SurfaceSoft, BorderColor = Theme.Border,
            ShowClear = true,
            Placeholder = "粘贴视频 / 番剧 / 电影链接，或输入 BV / av / ep / ss 号"
        };
        _pasteBtn = new LiangButton { Text = "粘贴", Style = LiangButtonStyle.Ghost, IconGlyph = "", Radius = 12 };
        _batchBtn = new LiangButton { Text = "批量导入", Style = LiangButtonStyle.Ghost, IconGlyph = "\uE8B5", Radius = 12, Font = Theme.SmallBold };
        _searchOnlineBtn = new LiangButton { Text = "搜索", Style = LiangButtonStyle.Ghost, IconGlyph = "\uE721", Radius = 12, Font = Theme.SmallBold };
        _localBtn = new LiangButton { Text = "本地文件", Style = LiangButtonStyle.Ghost, IconGlyph = "\uE8B7", Radius = 12, Font = Theme.SmallBold };
        _parseBtn = new LiangButton { Text = "解析", Style = LiangButtonStyle.Primary, IconGlyph = "\uE721", Radius = 14 };
        _searchCard.Controls.AddRange(new Control[] { _input, _pasteBtn, _batchBtn, _searchOnlineBtn, _localBtn, _parseBtn });
        _localPanel = new LocalFilesPanel(_host) { Visible = false };
        _filesBar = new CollapsibleBar { Title = "已下载文件", Summary = "默认折叠 · 点击展开", Dock = DockStyle.None };
        _filesQuick = new DownloadedFilesView(_host) { Visible = false };

        _resultCard = new CardPanel { Radius = 20, Visible = false };
        _cover = new CoverView { PlaceholderGlyph = "\uE714" };
        _kindTag = new PillTag { BackColor = Theme.Surface, Text = "视频" };
        _accessTag = new PillTag { BackColor = Theme.Surface, BackFill = Theme.AccentSoft, ForeColor2 = Theme.AccentDeep, Visible = false };
        _titleLabel = new TextBlock
        {
            Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Surface,
            Flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis
        };
        _metaLabel = new TextBlock { Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Surface };
        _descLabel = new TextBlock
        {
            Font = Theme.Small, ForeColor = Theme.InkMuted, BackColor = Theme.Surface,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
        };
        _lblVideo = new Label { Text = "画质", AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _lblAudio = new Label { Text = "音轨", AutoSize = false, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _videoCombo = new LiangComboBox();
        _audioCombo = new LiangComboBox();
        _audioOnly = new CheckBox
        {
            Text = "仅下载音频", AutoSize = false, FlatStyle = FlatStyle.Flat, BackColor = Theme.Surface, ForeColor = Theme.InkSecondary,
            Font = Theme.Small, CheckAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.Hand
        };
        _addBtn = new LiangButton { Text = "开始下载", IconGlyph = "\uE896", Style = LiangButtonStyle.Primary, Radius = 12 };
        _previewBtn = new LiangButton { Text = "预览", IconGlyph = "\uE768", Style = LiangButtonStyle.Ghost, Radius = 11, Font = Theme.SmallBold };
        _moreBtn = new LiangButton { Text = "", IconGlyph = "\uE712", Style = LiangButtonStyle.Ghost, Radius = 11 };
        _resultCard.Controls.AddRange(new Control[]
        {
            _cover, _kindTag, _accessTag, _titleLabel, _metaLabel, _descLabel, _lblVideo, _lblAudio,
            _videoCombo, _audioCombo, _audioOnly, _addBtn, _previewBtn, _moreBtn
        });

        _banner = new NoticeBanner { Visible = false };

        _episodeCard = new CardPanel { Radius = 20, Visible = false };
        _episodeHeader = new TextBlock { Font = Theme.H3, ForeColor = Theme.Ink, BackColor = Theme.Surface };
        _episodeHint = new TextBlock { Font = Theme.Tiny, ForeColor = Theme.InkMuted, BackColor = Theme.Surface };
        _selectMainBtn = new LiangButton { Text = "全选正片", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 9 };
        _clearBtn = new LiangButton { Text = "清空", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 9 };
        _episodeList = new EpisodeListView();
        _episodeCard.Controls.AddRange(new Control[] { _episodeHeader, _episodeHint, _selectMainBtn, _clearBtn, _episodeList });

        Controls.AddRange(new Control[] { _searchCard, _resultCard, _banner, _episodeCard, _localPanel, _filesQuick, _filesBar });

        _parseBtn.Click += async (_, _) => await ParseAsync();
        _batchBtn.Click += (_, _) => OpenBatchImport();
        _searchOnlineBtn.Click += (_, _) => OpenSearchDialog();
        _localBtn.Click += (_, _) => ToggleLocalPanel();
        _localPanel.CloseRequested += () =>
        {
            _localPanel.Visible = false;
            _filesBar.Visible = true;
            if (_media is not null) { _resultCard.Visible = true; _episodeCard.Visible = _episodesShown; }
            LayoutControls();
            Invalidate();
        };
        _filesBar.Toggled += () => SetFilesExpanded(_filesBar.Expanded);
        _filesQuick.FilesChanged += () => RefreshFilesSummary();
        _previewBtn.Click += (_, _) => OpenPreview();
        _moreBtn.Click += (_, _) => ShowMoreMenu();
        _pasteBtn.Click += (_, _) =>
        {
            try
            {
                if (!Clipboard.ContainsText()) { ShowBanner("剪贴板里没有文字，先复制一个 B 站链接吧♪", BannerKind.Warning); return; }
                _input.Text = Clipboard.GetText().Trim();
                _input.FocusInput();
                if (_input.Text.Length > 0) _ = ParseAsync();
            }
            catch (Exception ex) { ShowBanner("读取剪贴板失败：" + ex.Message, BannerKind.Warning); }
        };
        _input.Input.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ParseAsync(); }
        };
        _input.Input.TextChanged += (_, _) => { if (_media is not null && _input.Text.Trim() != _media.InputUrl) { /* 保留当前解析结果直到再次解析 */ } };
        _videoCombo.SelectedIndexChanged += (_, _) => OnVideoSelected();
        _audioCombo.SelectedIndexChanged += (_, _) => OnAudioSelected();
        _audioOnly.CheckedChanged += (_, _) =>
        {
            _audioOnlySelected = _audioOnly.Checked;
            _videoCombo.Enabled = !_audioOnlySelected && _play?.HasDash == true && _videoOptions.Count > 0;
            _audioCombo.Enabled = _play?.HasDash == true && _audioOptions.Count > 0;
        };
        _addBtn.Click += (_, _) => AddDownloads();
        _episodeList.CheckChanged += () => { UpdateEpisodeHint(); Invalidate(); };
        _episodeList.FocusChanged += OnEpisodeFocusChanged;
        _selectMainBtn.Click += (_, _) =>
        {
            if (_media is null) return;
            _episodeList.CheckMain(true);
            UpdateEpisodeHint();
        };
        _clearBtn.Click += (_, _) =>
        {
            _episodeList.CheckAll(false);
            UpdateEpisodeHint();
        };
        _focusTimer = new System.Windows.Forms.Timer { Interval = 80 };
        _focusTimer.Tick += (_, _) =>
        {
            if (_pendingFocusEp is not null && _media is not null)
            {
                var ep = _pendingFocusEp; _pendingFocusEp = null; _focusEp = ep;
                var idx = _media.Episodes.IndexOf(ep); if (idx >= 0) _media.FocusIndex = idx;
                _episodeList.SetFocusKey(ep.Key);
                UpdateEpisodeHint();
                _ = RefreshFormatsAsync(true);
            }
        };
        _focusTimer.Start();
        _heroTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _heroTimer.Tick += (_, _) =>
        {
            if (!Visible || _media is not null) return;
            _heroPhase = (_heroPhase + 1) % 360;
            Invalidate(new Rectangle(0, 180, Width, Math.Max(0, Height - 180)));
        };
        _heroTimer.Start();
    }

    private readonly System.Windows.Forms.Timer _focusTimer;
    private EpisodeItem? _pendingFocusEp;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _focusTimer.Stop(); _focusTimer.Dispose();
            _heroTimer.Stop(); _heroTimer.Dispose();
            try { _parseCts?.Cancel(); _focusCts?.Cancel(); } catch { }
            _parseCts?.Dispose(); _focusCts?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ShowBanner(string text, BannerKind kind = BannerKind.Info)
    {
        _bannerShown = !string.IsNullOrWhiteSpace(text);
        _banner.Show(text, kind);
        LayoutControls();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
        Invalidate();
    }

    private void LayoutControls()
    {
        if (Width < 100 || Height < 100) return;
        var padX = 28;
        var w = Math.Max(360, Width - padX * 2);
        _searchCard.SetBounds(padX, 82, w, 76);
        var parseW = 104; var localW = 88; var searchW = 78; var pasteW = 64; var batchW = 84;
        _parseBtn.SetBounds(_searchCard.Width - 16 - parseW, 14, parseW, 48);
        _localBtn.SetBounds(_parseBtn.Left - 8 - localW, 14, localW, 48);
        _searchOnlineBtn.SetBounds(_localBtn.Left - 8 - searchW, 14, searchW, 48);
        _batchBtn.SetBounds(_searchOnlineBtn.Left - 8 - batchW, 14, batchW, 48);
        _pasteBtn.SetBounds(_batchBtn.Left - 8 - pasteW, 14, pasteW, 48);
        _input.SetBounds(16, 14, Math.Max(80, _pasteBtn.Left - 8 - 16), 48);
        _localPanel.SetBounds(padX, 170, w, Math.Max(160, Height - 170 - 16));
        _filesBar.Visible = !_localPanel.Visible;
        _filesBar.SetBounds(padX, Height - 54, w, 42);
        _filesQuick.SetBounds(padX, 170, w, Math.Max(140, Height - 170 - 62));

        _resultCard.SetBounds(padX, 170, w, 214);
        var rw = _resultCard.Width;
        _cover.SetBounds(20, 18, 232, 128);
        var tx = 274; var tw = Math.Max(120, rw - tx - 22);
        _titleLabel.SetBounds(tx, 48, tw, 46);
        _metaLabel.SetBounds(tx, 98, tw, 21);
        _descLabel.SetBounds(tx, 121, tw, 21);

        var addW = 126; var previewW = 66; var moreW = 36;
        _moreBtn.SetBounds(rw - 20 - moreW, 167, moreW, 36);
        _previewBtn.SetBounds(_moreBtn.Left - 8 - previewW, 167, previewW, 36);
        _addBtn.SetBounds(_previewBtn.Left - 8 - addW, 167, addW, 36);
        var leftW = _addBtn.Left - 12 - 20;
        var comboW = Math.Max(120, (leftW - 220) / 2);
        var x = 20;
        _lblVideo.SetBounds(x, 172, 32, 26); x += 38;
        _videoCombo.SetBounds(x, 169, comboW, 32); x += comboW + 8;
        _lblAudio.SetBounds(x, 172, 32, 26); x += 38;
        _audioCombo.SetBounds(x, 169, comboW, 32); x += comboW + 8;
        _audioOnly.SetBounds(x, 171, Math.Max(96, 20 + leftW - x), 28);

        _banner.SetBounds(padX, 392, w, 34);
        var epTop = _bannerShown ? 434 : 398;
        var epHeight = Math.Max(150, Height - epTop - 16 - 52);
        _episodeCard.SetBounds(padX, epTop, w, epHeight);
        var ew = _episodeCard.Width;
        _episodeHeader.SetBounds(22, 11, Math.Max(100, ew - 190), 28);
        _clearBtn.SetBounds(ew - 20 - 62, 9, 62, 30);
        _selectMainBtn.SetBounds(_clearBtn.Left - 6 - 86, 9, 86, 30);
        _episodeHint.SetBounds(23, 37, Math.Max(100, ew - 46), 18);
        _episodeList.SetBounds(8, 60, ew - 16, Math.Max(40, epHeight - 70));
    }

    private async Task ParseAsync()
    {
        if (_localPanel.Visible)
        {
            _localPanel.Visible = false;
            Invalidate();
        }
        if (_filesQuick.Visible) SetFilesExpanded(false);
        var input = _input.Text.Trim();
        if (input.Length == 0)
        {
            ShowBanner("先粘贴一个视频、番剧或电影链接吧♪", BannerKind.Warning);
            _input.FocusInput();
            return;
        }
        _version++;
        var version = _version;
        _parsing = true;
        _focusCts?.Cancel();
        _parseCts?.Cancel(); _parseCts?.Dispose();
        _parseCts = new CancellationTokenSource();
        var ct = _parseCts.Token;
        _parseBtn.Enabled = false; _parseBtn.Text = "解析中";
        ShowBanner("正在解析链接，寻找画面与声音的轨迹…", BannerKind.Info);
        _media = null; _play = null; _focusEp = null;
        _resultCard.Visible = false; _episodeCard.Visible = false;
        _episodesShown = false;
        _initialChecked.Clear();
        try
        {
            var media = await _host.Api.ResolveAsync(input, ct);
            if (version != _version || IsDisposed) return;
            _media = media;
            _focusEp = media.FocusEpisode ?? media.Episodes.FirstOrDefault();
            if (_focusEp is null) throw new BiliApiException("没有找到可下载的内容。");
            _initialChecked.Clear();
            _initialChecked.Add(_focusEp.Key);
            _audioOnly.Checked = false; _audioOnlySelected = false;
            _selectedQualityId = 0; _selectedAudioId = 0; _selectedCodec = "";
            PopulateMediaStatic(media);
            PopulateEpisodes(media);
            _resultCard.Visible = true;
            _cover.Image = null;
            _cover.PlaceholderGlyph = media.KindGlyph;
            _ = LoadCoverAsync(media.CoverUrl, version);
            LayoutControls();
            Invalidate();
            _parseBtn.Text = "解析";
            _parseBtn.Enabled = true;
            _parsing = false;
            await RefreshFormatsAsync(false);
            if (_resultCard.Visible) UiAnim.SlideIn(_resultCard, _resultCard.Top, 14, 220);
            if (_episodesShown) UiAnim.SlideIn(_episodeCard, _episodeCard.Top, 20, 260);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != _version || IsDisposed) return;
            AppLog.Warn("parse failed: " + ex.Message);
            ShowBanner(ex.Message, BannerKind.Error);
            if (_media is null) { _resultCard.Visible = false; _episodeCard.Visible = false; Invalidate(); }
        }
        finally
        {
            if (version == _version && !IsDisposed)
            {
                _parsing = false;
                _parseBtn.Enabled = true;
                _parseBtn.Text = "解析";
            }
        }
    }

    private async Task LoadCoverAsync(string url, int version)
    {
        try
        {
            var img = await _host.Images.LoadAsync(url);
            if (version != _version || IsDisposed) return;
            if (img is not null) _cover.Image = img;
        }
        catch { }
    }

    private void PopulateMediaStatic(MediaInfo media)
    {
        _kindTag.Text = media.TypeLabel;
        var kw = Math.Max(58, Theme.Measure(media.TypeLabel, Theme.SmallBold).Width + 22);
        _kindTag.SetBounds(274, 16, kw, 24);
        if (media.Kind == MediaKind.Pgc) { _kindTag.BackFill = Theme.AccentSoft; _kindTag.ForeColor2 = Theme.AccentDeep; }
        else { _kindTag.BackFill = Theme.PurpleSoft; _kindTag.ForeColor2 = Theme.AccentDeep; }
        var access = media.AccessNote.Trim();
        if (access.Length > 0)
        {
            if (access.Length > 16) access = access[..16] + "…";
            _accessTag.Text = access;
            _accessTag.Visible = true;
            var aw = Math.Min(180, Theme.Measure(access, Theme.SmallBold).Width + 22);
            _accessTag.SetBounds(_kindTag.Right + 8, 16, Math.Max(48, aw), 24);
        }
        else _accessTag.Visible = false;
        _titleLabel.Text = media.Title;
        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(media.OwnerName)) meta.Add(media.OwnerName);
        if (!string.IsNullOrWhiteSpace(media.Category)) meta.Add(media.Category);
        if (media.Kind == MediaKind.Pgc)
        {
            var mainCount = media.Episodes.Count(e => e.IsMain);
            var extra = media.Episodes.Count - mainCount;
            meta.Add(mainCount > 1 ? $"共 {mainCount} 集" : mainCount == 1 ? "正片" : "剧集");
            if (extra > 0) meta.Add($"另有 {extra} 个预告 / 花絮");
        }
        else
        {
            if (media.DurationMs > 0) meta.Add(Humanize.Duration(media.DurationMs));
            if (media.Episodes.Count > 1) meta.Add($"共 {media.Episodes.Count} 个分 P");
        }
        _metaLabel.Text = string.Join("  ·  ", meta);
        _descLabel.Text = string.IsNullOrWhiteSpace(media.Description)
            ? (media.IsMovie ? "电影 · 支持正片与预告花絮，清晰度以账号实际权益为准" : "选择清晰度与音轨后，点击“开始下载”即可收藏")
            : media.Description;
    }

    private void PopulateEpisodes(MediaInfo media)
    {
        var show = media.Episodes.Count > 1;
        _episodesShown = show;
        _episodeCard.Visible = show;
        if (show)
        {
            _episodeHeader.Text = media.Kind == MediaKind.Video ? "分 P 选择" : (media.IsMovie ? "正片与预告花絮" : "剧集选择");
            _selectMainBtn.Text = media.Kind == MediaKind.Video ? "全选分 P" : "全选正片";
            _episodeList.SetEpisodes(media.Episodes, _initialChecked, _focusEp?.Key);
        }
        UpdateEpisodeHint();
    }

    private void UpdateEpisodeHint()
    {
        if (_media is null) { _episodeHint.Text = ""; return; }
        if (!_episodesShown)
        {
            _episodeHint.Text = "";
            return;
        }
        var checkedCount = _episodeList.CheckedCount;
        var focusTitle = _focusEp?.EpisodeTitle ?? "";
        _episodeHint.Text = $"共 {_media.Episodes.Count} 项  ·  已选 {checkedCount} 项  ·  点击文字行预览该集档位：{focusTitle}";
    }

    private async Task RefreshFormatsAsync(bool preserveSelection)
    {
        if (_media is null || _focusEp is null) return;
        _focusCts?.Cancel(); _focusCts?.Dispose();
        _focusCts = new CancellationTokenSource();
        var ct = _focusCts.Token;
        var version = _version;
        _videoCombo.Enabled = false; _audioCombo.Enabled = false;
        try
        {
            var play = await _host.Api.GetPlayInfoAsync(_media, _focusEp, ct);
            if (version != _version || IsDisposed) return;
            _play = play;
            FillFormats(play, preserveSelection);
            UpdateResultNotice(play);
            if (_episodesShown) UpdateEpisodeHint();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != _version || IsDisposed) return;
            _play = null;
            AppLog.Warn("playinfo failed: " + ex.Message);
            ShowBanner(ex.Message, BannerKind.Error);
        }
    }

    private void FillFormats(PlayInfo play, bool preserveSelection)
    {
        _filling = true;
        try
        {
            _videoCombo.Items.Clear(); _audioCombo.Items.Clear();
            _videoOptions.Clear(); _audioOptions.Clear();
            if (play.HasDash)
            {
                var ordered = PlayInfo.OrderVideos(play.Videos, _host.Settings.CodecPreference);
                _videoOptions.AddRange(ordered);
                foreach (var v in _videoOptions) _videoCombo.Items.Add(v.Label);
                var q = 0;
                if (preserveSelection)
                {
                    var idx = _videoOptions.FindIndex(v => v.Id == _selectedQualityId && (string.IsNullOrEmpty(_selectedCodec) || v.CodecFamily == _selectedCodec));
                    if (idx < 0) idx = _videoOptions.FindIndex(v => v.Id == _selectedQualityId);
                    if (idx >= 0) q = idx;
                }
                _videoCombo.SelectedIndex = q;
                _selectedQualityId = _videoOptions[q].Id;
                _selectedCodec = _videoOptions[q].CodecFamily;
                _videoCombo.Enabled = !_audioOnlySelected;
                _videoCombo.DropDownWidth = Math.Max(300, _videoOptions.Max(v => Theme.Measure(v.Label, Theme.Body).Width) + 44);

                _audioOptions.AddRange(play.Audios);
                if (_audioOptions.Count > 0)
                {
                    foreach (var a in _audioOptions) _audioCombo.Items.Add(a.Label);
                    var ai = 0;
                    if (preserveSelection && _selectedAudioId > 0)
                    {
                        var idx = _audioOptions.FindIndex(a => a.Id == _selectedAudioId);
                        if (idx >= 0) ai = idx;
                    }
                    _audioCombo.SelectedIndex = ai;
                    _selectedAudioId = _audioOptions[ai].Id;
                    _audioCombo.Enabled = true;
                    _audioCombo.DropDownWidth = Math.Max(300, _audioOptions.Max(a => Theme.Measure(a.Label, Theme.Body).Width) + 44);
                }
                else
                {
                    _audioCombo.Items.Add("无独立音轨"); _audioCombo.SelectedIndex = 0; _audioCombo.Enabled = false; _selectedAudioId = 0;
                }
                _audioOnly.Enabled = _audioOptions.Count > 0;
                if (_audioOptions.Count == 0) _audioOnly.Checked = false;
            }
            else if (play.HasDirect)
            {
                _videoCombo.Items.Add(play.FormatKind == "flv" ? "FLV 源文件（以实际返回为准）" : "MP4 源文件（以实际返回为准）");
                _videoCombo.SelectedIndex = 0; _videoCombo.Enabled = false;
                _audioCombo.Items.Add("音轨包含在视频中"); _audioCombo.SelectedIndex = 0; _audioCombo.Enabled = false;
                _audioOnly.Enabled = true;
                _selectedQualityId = 0; _selectedAudioId = 0; _selectedCodec = "";
            }
            else
            {
                _videoCombo.Items.Add("暂无可用档位"); _videoCombo.SelectedIndex = 0; _videoCombo.Enabled = false;
                _audioCombo.Items.Add("暂无可用档位"); _audioCombo.SelectedIndex = 0; _audioCombo.Enabled = false;
                _audioOnly.Enabled = false;
                _selectedQualityId = 0; _selectedAudioId = 0; _selectedCodec = "";
            }
        }
        finally { _filling = false; }
    }

    private void OnVideoSelected()
    {
        if (_filling || _play is null) return;
        if (!_play.HasDash) return;
        var i = _videoCombo.SelectedIndex;
        if (i >= 0 && i < _videoOptions.Count)
        {
            _selectedQualityId = _videoOptions[i].Id;
            _selectedCodec = _videoOptions[i].CodecFamily;
        }
    }

    private void OnAudioSelected()
    {
        if (_filling || _play is null) return;
        if (!_play.HasDash) return;
        var i = _audioCombo.SelectedIndex;
        if (i >= 0 && i < _audioOptions.Count) _selectedAudioId = _audioOptions[i].Id;
    }

    private void UpdateResultNotice(PlayInfo play)
    {
        if (!string.IsNullOrWhiteSpace(play.Notice))
        {
            ShowBanner(play.Notice, play.IsPreview ? BannerKind.Warning : BannerKind.Info);
        }
        else
        {
            var hiRes = play.HasHiRes ? "已发现 Hi-Res 无损音轨" : "";
            var k4 = play.Has4K ? "4K 视频轨" : "";
            var extras = string.Join(" 与 ", new[] { k4, hiRes }.Where(s => s.Length > 0));
            ShowBanner(extras.Length > 0 ? $"太棒了，{extras} 均已就绪♪ 已优先为你选择最佳档位。" : "已获取可用档位，选择后即可加入下载。", BannerKind.Success);
        }
    }

    private void OnEpisodeFocusChanged(EpisodeItem ep)
    {
        _pendingFocusEp = ep;
    }

    private void AddDownloads()
    {
        if (_media is null || _focusEp is null) { ShowBanner("先解析一个 B 站链接吧♪", BannerKind.Warning); return; }
        if (_play is null) { ShowBanner("画质与音轨还在路上，稍等片刻再点开始下载哦。", BannerKind.Info); return; }
        if (!_play.HasDash && !_play.HasDirect) { ShowBanner("当前没有可用档位，请登录后重新解析。", BannerKind.Warning); return; }
        List<EpisodeItem> selected;
        if (_episodesShown) selected = _episodeList.GetCheckedEpisodes();
        else selected = new List<EpisodeItem> { _focusEp };
        if (selected.Count == 0)
        {
            ShowBanner("请先在剧集 / 分 P 列表左侧勾选至少一项（可点“全选正片”）。", BannerKind.Warning);
            return;
        }
        if (_audioOnlySelected && _play.HasDash && _audioOptions.Count == 0)
        {
            ShowBanner("当前内容没有独立音轨，取消“仅下载音频”即可下载完整视频。", BannerKind.Warning);
            return;
        }
        var codec = _play.HasDash && !string.IsNullOrEmpty(_selectedCodec) ? _selectedCodec : _host.Settings.CodecPreference;
        var kind = _play.HasDirect ? PlanKind.Direct : PlanKind.Dash;
        var tasks = new List<DownloadTask>();
        foreach (var ep in selected)
        {
            tasks.Add(new DownloadTask
            {
                Media = _media,
                Episode = ep,
                DisplayTitle = FileRules.FullDisplayTitle(_media, ep),
                QualityId = _selectedQualityId,
                CodecPreference = codec,
                AudioId = _selectedAudioId,
                AudioOnly = _audioOnlySelected,
                CoverUrl = _media.CoverUrl,
                IsMovie = _media.IsMovie,
                Kind = kind
            });
        }
        _host.Tasks.AddTasks(tasks);
        AppLog.Info($"queued {tasks.Count} task(s): {_media.Title}");
        ShowBanner($"已将 {tasks.Count} 个任务加入队列，正在为你下载…♪", BannerKind.Success);
        _host.Navigate("queue");
    }

    private VideoFormat? CurrentVideo => _play?.HasDash == true
        ? _videoOptions.ElementAtOrDefault(_videoCombo.SelectedIndex)
        : null;

    private AudioFormat? CurrentAudio => _play?.HasDash == true
        ? _audioOptions.ElementAtOrDefault(_audioCombo.SelectedIndex)
        : null;

    private void OpenBatchImport()
    {
        using var dlg = new BatchImportDialog(_host);
        dlg.ShowDialog(FindForm());
        if (dlg.ImportedTasks > 0)
        {
            ShowBanner($"批量导入完成，已加入 {dlg.ImportedTasks} 个下载任务♪", BannerKind.Success);
            _host.Navigate("queue");
        }
    }

    private void OpenSearchDialog()
    {
        using var dlg = new SearchDialog(_host);
        dlg.ShowDialog(FindForm());
    }

    private void ToggleLocalPanel(bool autoScan = true)
    {
        if (_localPanel.Visible)
        {
            _localPanel.Visible = false;
            _filesBar.Visible = true;
            if (_media is not null)
            {
                _resultCard.Visible = true;
                _episodeCard.Visible = _episodesShown;
            }
            LayoutControls();
            Invalidate();
            return;
        }
        _filesQuick.Visible = false;
        _filesBar.Expanded = false;
        _filesBar.Visible = false;
        _resultCard.Visible = false;
        _episodeCard.Visible = false;
        _banner.Visible = false;
        _localPanel.Visible = true;
        _localPanel.BringToFront();
        LayoutControls();
        if (autoScan) _localPanel.OnShown();
        Invalidate();
    }

    /// <summary>首页“已下载文件”区展开 / 收起；默认折叠，展开后在内容区显示文件管理列表。</summary>
    private void SetFilesExpanded(bool expanded)
    {
        if (expanded)
        {
            if (_localPanel.Visible)
            {
                _localPanel.Visible = false;
                _filesBar.Visible = true;
            }
            _resultCard.Visible = false;
            _episodeCard.Visible = false;
            _banner.Visible = false;
            _filesBar.Expanded = true;
            _filesQuick.Visible = true;
            _filesQuick.BringToFront();
            _filesBar.BringToFront();
            _filesQuick.RefreshFiles();
        }
        else
        {
            _filesBar.Expanded = false;
            _filesQuick.Visible = false;
            if (_media is not null)
            {
                _resultCard.Visible = true;
                _episodeCard.Visible = _episodesShown;
                _banner.Visible = _bannerShown;
            }
        }
        LayoutControls();
        RefreshFilesSummary();
        Invalidate();
    }

    /// <summary>刷新首页折叠条上的已下载数量（新任务完成后由主窗体调用）。</summary>
    public void RefreshFilesSummary()
    {
        var count = 0;
        try
        {
            var dir = _host.Settings.DownloadDirectory;
            if (Directory.Exists(dir)) count = Directory.EnumerateFiles(dir).Count();
        }
        catch { }
        _filesBar.Summary = count > 0
            ? $"共 {count} 个文件 · 点击{(_filesBar.Expanded ? "收起" : "展开")}"
            : $"点击{(_filesBar.Expanded ? "收起" : "展开")}";
        _filesBar.Invalidate();
    }

    public bool FilesExpanded => _filesBar.Expanded;
    public bool FilesBarVisible => _filesBar.Visible;
    public string FilesBarSummary => _filesBar.Summary;
    public string FilesBarTitle => _filesBar.Title;
    public bool QuickFilesVisible => _filesQuick.Visible;
    public int QuickFileCount => _filesQuick.FileCount;
    public DownloadedFilesView QuickFiles => _filesQuick;
    public void TestToggleFiles() => SetFilesExpanded(!_filesBar.Expanded);

    public bool LocalPanelVisible => _localPanel.Visible;
    public bool ClearInputShown => _input.ShowClear;
    public string TestInputText { get => _input.Text; set => _input.Text = value; }
    public void TestClearInput() => _input.TestClearClick();

    public async Task<int> TestShowLocalPanelAsync(string cacheRoot)
    {
        if (!_localPanel.Visible) ToggleLocalPanel(false);
        return await _localPanel.TestScanDirectoryAsync(cacheRoot);
    }

    public int TestLocalCacheCount => _localPanel.CacheCount;
    public void TestShowLocalFiles() => _localPanel.TestShowFiles();
    public int TestLocalFileCount => _localPanel.FileCount;
    public void TestCloseLocalPanel()
    {
        if (!_localPanel.Visible) return;
        _localPanel.Visible = false;
        _filesBar.Visible = true;
        if (_media is not null) { _resultCard.Visible = true; _episodeCard.Visible = _episodesShown; }
        LayoutControls();
        Invalidate();
    }

    private void OpenPreview()
    {
        if (_media is null || _focusEp is null)
        {
            ShowBanner("先解析一个视频 / 番剧 / 电影，才能预览哦。", BannerKind.Warning);
            return;
        }
        try
        {
            var form = new PreviewForm(_media, _focusEp);
            form.Show(FindForm());
        }
        catch (Exception ex) { ShowBanner("预览窗口打开失败：" + ex.Message, BannerKind.Error); }
    }

    private void ShowMoreMenu()
    {
        if (_media is null) { ShowBanner("先解析一个 B 站链接吧♪", BannerKind.Warning); return; }
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false, Font = Theme.Body, BackColor = Theme.Surface,
            Padding = new Padding(4, 6, 4, 6)
        };
        var direct = new ToolStripMenuItem("导出直链 / 复制链接");
        direct.Click += (_, _) => ExportDirectLinks();
        var preview = new ToolStripMenuItem("预览播放");
        preview.Click += (_, _) => OpenPreview();
        var cover = new ToolStripMenuItem("下载封面图片");
        cover.Click += async (_, _) => await DownloadCoverAsync();
        var danmaku = new ToolStripMenuItem("下载弹幕 XML");
        danmaku.Click += async (_, _) => await DownloadDanmakuAsync();
        menu.Items.AddRange(new ToolStripItem[]
        {
            preview, direct, new ToolStripSeparator(), cover, danmaku
        });
        menu.Show(_moreBtn, new Point(-150, _moreBtn.Height + 2));
    }

    private void ExportDirectLinks()
    {
        if (_media is null) return;
        using var dlg = new DirectLinkDialog(_media, _focusEp, _play, CurrentVideo, CurrentAudio);
        dlg.ShowDialog(FindForm());
    }

    private async Task DownloadCoverAsync()
    {
        if (_media is null) return;
        if (string.IsNullOrWhiteSpace(_media.CoverUrl))
        {
            ShowBanner("当前内容没有封面地址。", BannerKind.Warning);
            return;
        }
        try
        {
            ShowBanner("正在保存封面图片…", BannerKind.Info);
            var bytes = await _host.Api.GetBytesAsync(_media.CoverUrl);
            var ext = GuessImageExtension(_media.CoverUrl);
            var dir = _host.Settings.DownloadDirectory;
            Directory.CreateDirectory(dir);
            var stem = FileRules.Sanitize(FileRules.FullDisplayTitle(_media, _focusEp ?? _media.Episodes[0]) + " 封面");
            var path = FileRules.ReserveUniquePath(dir, stem, ext);
            await File.WriteAllBytesAsync(path, bytes);
            ShowBanner("封面已保存：" + Path.GetFileName(path), BannerKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Warn("cover download: " + ex.Message);
            ShowBanner("封面保存失败：" + ex.Message, BannerKind.Error);
        }
    }

    private async Task DownloadDanmakuAsync()
    {
        if (_media is null || _focusEp is null) return;
        if (_focusEp.Cid <= 0)
        {
            ShowBanner("当前剧集没有可用的弹幕 CID。", BannerKind.Warning);
            return;
        }
        try
        {
            ShowBanner("正在保存弹幕 XML…", BannerKind.Info);
            var bytes = await _host.Api.GetDanmakuXmlAsync(_focusEp.Cid);
            var dir = _host.Settings.DownloadDirectory;
            Directory.CreateDirectory(dir);
            var stem = FileRules.Sanitize(FileRules.FullDisplayTitle(_media, _focusEp) + " 弹幕");
            var path = FileRules.ReserveUniquePath(dir, stem, ".xml");
            await File.WriteAllBytesAsync(path, bytes);
            ShowBanner($"弹幕已保存：{Path.GetFileName(path)}（{Humanize.Bytes(bytes.Length)}）", BannerKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Warn("danmaku download: " + ex.Message);
            ShowBanner("弹幕保存失败：" + ex.Message, BannerKind.Error);
        }
    }

    private static string GuessImageExtension(string url)
    {
        try
        {
            var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
            return ext is ".jpg" or ".jpeg" or ".png" or ".webp" ? ext : ".jpg";
        }
        catch { return ".jpg"; }
    }

    public async void OnAccountChanged()
    {
        if (_media is null || _focusEp is null) return;
        _audioOnlySelected = _audioOnly.Checked;
        await RefreshFormatsAsync(true);
    }

    // ------------------------------------------------------------------ 绘制

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Theme.Setup(g);
        Theme.Text(g, "下载", Theme.H1, Theme.Ink, new Rectangle(28, 14, 220, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        Theme.Text(g, "粘贴 B 站链接，把喜欢的视频、番剧与电影收进本地", Theme.Small, Theme.InkSecondary,
            new Rectangle(29, 47, Math.Max(200, Width - 310), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        if (_media is null) DrawHero(g);
    }

    private void DrawHero(Graphics g)
    {
        var padX = 28;
        var top = 186;
        var bottom = Height - 18 - 52;
        if (bottom - top < 200 || Width < 500) return;
        var hero = new RectangleF(padX, top, Width - padX * 2, bottom - top);
        var clipState = g.Save();
        using var heroPath = Theme.Round(hero, 24);
        g.SetClip(heroPath);
        using (var bg = new LinearGradientBrush(new RectangleF(hero.X - 1, hero.Y - 1, hero.Width + 2, hero.Height + 2),
                   Theme.Mix(Theme.PurpleSoft, Color.White, 0.25f), Theme.Mix(Theme.AccentSoft, Color.White, 0.12f), 18f))
            g.FillPath(bg, heroPath);
        // 柔和光晕
        using (var halo = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
        {
            g.FillEllipse(halo, hero.Right - 330, hero.Y - 90, 420, 420);
            g.FillEllipse(halo, hero.Right - 270, hero.Y + 125, 280, 280);
        }
        using (var wpen = new Pen(Color.FromArgb(80, Theme.AccentEnd), 1.5f))
        {
            for (var i = 0; i < 4; i++) g.DrawArc(wpen, hero.Right - 286 - i * 28, hero.Bottom - 190 + i * 10, 420 + i * 50, 300 + i * 34, 196, 82);
        }
        DrawHeroArt(g, hero, _heroPhase);

        var x = hero.X + 34f;
        var y = hero.Y + 24f;
        // 小标签
        var tagRect = new RectangleF(x, y, 236, 28);
        Theme.FillRound(g, Color.FromArgb(208, 255, 255, 255), tagRect, 14);
        Theme.DrawRound(g, Color.FromArgb(50, Theme.AccentEnd), tagRect, 14, 1f);
        using (var dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, tagRect.X + 12, tagRect.Y + 10, 8, 8);
        Theme.Text(g, "4K  ·  Hi-Res  ·  番剧 / 电影", Theme.SmallBold, Theme.AccentDeep, new Rectangle((int)tagRect.X + 27, (int)tagRect.Y, (int)tagRect.Width - 36, (int)tagRect.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var maxTextW = Math.Max(260, (int)hero.Width - 330);
        y += 44;
        Theme.Text(g, "把喜欢的画面与声音，", Theme.H1, Theme.Ink, new Rectangle((int)x, (int)y, maxTextW, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        y += 40;
        Theme.Text(g, "轻轻收进记忆里♪", Theme.H1, Theme.AccentDeep, new Rectangle((int)x, (int)y, maxTextW, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        y += 50;
        Theme.Text(g, "支持 B 站普通视频、多 P、番剧与电影。登录后同步账号可用档位，", Theme.Small, Theme.InkSecondary, new Rectangle((int)x, (int)y, Math.Max(300, (int)hero.Width - 72), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        y += 23;
        Theme.Text(g, "4K 超清与 Hi-Res 无损音轨，一起温柔收藏。", Theme.Small, Theme.InkSecondary, new Rectangle((int)x, (int)y, Math.Max(300, (int)hero.Width - 72), 22), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // 功能胶囊
        var chips = new[]
        {
            ("4K 超清", "\uE7F8"), ("Hi-Res 无损", "\uE8D6"), ("番剧 / 电影", "\uE7F4"), ("断点续传", "\uE895")
        };
        var cy = hero.Y + Math.Min(hero.Height - 74, 246);
        var gap = 10f;
        var chipW = Math.Min(154f, (hero.Width - 68 - gap * 3) / 4f);
        for (var i = 0; i < chips.Length; i++)
        {
            var r = new RectangleF(hero.X + 34 + i * (chipW + gap), cy, chipW, 46);
            Theme.FillRound(g, Color.FromArgb(224, 255, 255, 255), r, 14);
            Theme.DrawRound(g, Color.FromArgb(34, 255, 255, 255), r, 14, 1f);
            var ic = new RectangleF(r.X + 10, r.Y + 10, 26, 26);
            Theme.GradientRound(g, Theme.Accent, Theme.AccentEnd, ic, 13f, 35f);
            Theme.Icon(g, chips[i].Item2, Theme.IconSmallFont, Color.White, ic);
            Theme.Text(g, chips[i].Item1, Theme.SmallBold, Theme.Ink, new Rectangle((int)r.X + 42, (int)r.Y, (int)r.Width - 46, (int)r.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        // 底部提示
        var tipY = hero.Bottom - 38;
        Theme.Icon(g, "\uE946", Theme.TinyIconFont, Theme.InkMuted, new RectangleF(hero.X + 34, tipY, 16, 20));
        Theme.Text(g, "4K / Hi-Res 的实际可用性取决于账号会员权益与片源；未登录时可先预览基础画质。", Theme.Tiny, Theme.InkMuted, new Rectangle((int)hero.X + 54, (int)tipY, Math.Max(100, (int)hero.Width - 84), 20), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        g.Restore(clipState);
        Theme.DrawRound(g, Color.FromArgb(46, Theme.AccentEnd), hero, 24, 1f);
    }

    private static void DrawHeroArt(Graphics g, RectangleF hero, int phaseDegrees)
    {
        var cx = hero.Right - 150f;
        var cy = hero.Y + Math.Min(hero.Height - 150f, 168f);
        // 后层卡片
        var st = g.Save();
        g.TranslateTransform(cx - 60, cy - 8);
        g.RotateTransform(-11f);
        var back = new RectangleF(-78, -88, 154, 192);
        Theme.GradientRound(g, Color.FromArgb(216, 214, 255), Color.FromArgb(252, 219, 238), back, 19, 30f);
        using (var wb = new SolidBrush(Color.FromArgb(195, 255, 255, 255))) g.FillEllipse(wb, back.X + 24, back.Y + 22, 28, 28);
        using (var pen = new Pen(Color.FromArgb(170, Color.White), 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(pen, back.X + 24, back.Y + 92, back.X + 24, back.Y + 132);
            g.DrawLine(pen, back.X + 42, back.Y + 78, back.X + 42, back.Y + 132);
            g.DrawLine(pen, back.X + 60, back.Y + 104, back.X + 60, back.Y + 132);
        }
        g.Restore(st);

        // 前层主卡片
        st = g.Save();
        g.TranslateTransform(cx - 6, cy + 10);
        g.RotateTransform(7f);
        var front = new RectangleF(-74, -92, 158, 204);
        using (var sh = new SolidBrush(Color.FromArgb(42, 75, 50, 170))) g.FillPath(sh, Theme.Round(new RectangleF(front.X + 6, front.Y + 12, front.Width, front.Height), 21));
        Theme.GradientRound(g, Color.FromArgb(129, 108, 247), Color.FromArgb(249, 111, 163), front, 21, 30f);
        using (var wb = new SolidBrush(Color.FromArgb(44, 255, 255, 255))) g.FillEllipse(wb, front.X + 6, front.Y + 6, 56, 56);
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var white = new SolidBrush(Color.White))
        using (var tagFont = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point))
        {
            g.DrawString("4K", tagFont, white, new RectangleF(front.X + 18, front.Y + 13, 64, 34), sf);
            using var titleFont = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
            g.DrawString("Hi-Res", titleFont, white, new RectangleF(front.X + 10, front.Bottom - 64, front.Width - 20, 24), sf);
            using var subFont = new Font("Segoe UI", 6.8f, FontStyle.Regular, GraphicsUnit.Point);
            using var soft = new SolidBrush(Color.FromArgb(205, 255, 255, 255));
            g.DrawString("LOSSLESS AUDIO", subFont, soft, new RectangleF(front.X + 10, front.Bottom - 44, front.Width - 20, 18), sf);
        }
        var disc = new RectangleF(front.X + 45, front.Y + 76, 66, 66);
        using (var wb = new SolidBrush(Color.FromArgb(240, 255, 255, 255))) g.FillEllipse(wb, disc);
        using (var playBrush = new SolidBrush(Theme.AccentDeep)) g.FillPolygon(playBrush, new[]
        {
            new PointF(disc.X + 26, disc.Y + 19), new PointF(disc.X + 26, disc.Y + 47), new PointF(disc.X + 49, disc.Y + 33)
        });
        using (var barPen = new Pen(Color.FromArgb(215, 255, 255, 255), 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(barPen, front.X + 18, front.Y + 52, front.X + 18, front.Y + 70);
            g.DrawLine(barPen, front.X + 30, front.Y + 56, front.X + 30, front.Y + 66);
        }
        g.Restore(st);

        // 星芒
        void Sparkle(float sx, float sy, float r, Color c)
        {
            using var b = new SolidBrush(c);
            g.FillPolygon(b, new[]
            {
                new PointF(sx, sy - r), new PointF(sx + r * 0.25f, sy - r * 0.25f), new PointF(sx + r, sy), new PointF(sx + r * 0.25f, sy + r * 0.25f),
                new PointF(sx, sy + r), new PointF(sx - r * 0.25f, sy + r * 0.25f), new PointF(sx - r, sy), new PointF(sx - r * 0.25f, sy - r * 0.25f)
            });
        }
        Sparkle(cx + 82, cy - 88, 14, Color.FromArgb(240, 255, 255, 255));
        Sparkle(cx - 118, cy + 34, 9, Color.FromArgb(180, 255, 255, 255));
        Sparkle(cx + 108, cy + 58, 8, Color.FromArgb(210, 255, 255, 255));
        using (var b = new SolidBrush(Color.FromArgb(210, Theme.AccentEnd)))
            g.FillEllipse(b, cx - 124, cy - 54, 7, 7);
        using (var b = new SolidBrush(Color.FromArgb(195, Theme.Accent)))
            g.FillEllipse(b, cx + 92, cy + 12, 6, 6);

        // 缓慢漂浮的星光，让首页有呼吸感
        var phase = phaseDegrees * Math.PI / 180.0;
        for (var i = 0; i < 5; i++)
        {
            var sx = cx - 150 + i * 64 + (float)Math.Sin(phase * 0.8 + i * 1.4) * 12;
            var sy = cy - 118 + (i % 3) * 52 + (float)Math.Cos(phase * 0.55 + i) * 9;
            var alpha = 120 + (int)(80 * (0.5 + 0.5 * Math.Sin(phase * 1.2 + i * 2.1)));
            Sparkle(sx, sy, 3.5f + (i % 2) * 2.5f, Color.FromArgb(Math.Clamp(alpha, 80, 230), 255, 255, 255));
        }
    }
}
