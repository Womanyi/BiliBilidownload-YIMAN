using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>界面冒烟验收：驱动真实 MainForm / LoginForm 并输出截图与文字结果（--uitest 模式）。</summary>
public static class UiSmoke
{
    private static string _dir = "";
    private static StringBuilder _report = new();

    private static void Say(string s) => _report.AppendLine($"{DateTime.Now:HH:mm:ss} {s}");

    private static async Task CaptureAsync(Control control, string name)
    {
        await Task.Delay(250);
        control.Refresh();
        Application.DoEvents();
        if (CaptureHwnd(control, Path.Combine(_dir, name + ".png")))
        {
            Say($"saved {name}.png (PrintWindow {control.Width}x{control.Height})");
            return;
        }
        using var bmp = new Bitmap(control.Width, control.Height, PixelFormat.Format32bppArgb);
        control.DrawToBitmap(bmp, new Rectangle(0, 0, control.Width, control.Height));
        bmp.Save(Path.Combine(_dir, name + ".png"), ImageFormat.Png);
        Say($"saved {name}.png (DrawToBitmap {control.Width}x{control.Height})");
    }

    private static async Task<bool> WaitFor(Func<bool> cond, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (!cond() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(120);
        return cond();
    }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    private static bool CaptureHwnd(Control control, string path)
    {
        try
        {
            using var bmp = new Bitmap(control.Width, control.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            var hdc = g.GetHdc();
            bool ok;
            try { ok = PrintWindow(control.Handle, hdc, 2); }
            finally { g.ReleaseHdc(hdc); }
            if (!ok) return false;
            bmp.Save(path, ImageFormat.Png);
            return true;
        }
        catch { return false; }
    }

    public static async Task<int> RunAsync(string outputDir)
    {
        _dir = Path.GetFullPath(outputDir);
        Directory.CreateDirectory(_dir);
        _report = new StringBuilder();
        var ok = true;
        MainForm? form = null;
        LoginForm? login = null;
        try
        {
            form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(40, 30) };
            form.Show();
            Application.DoEvents();
            Say("MainForm shown");
            await form.WaitAccountReadyAsync();
            await Task.Delay(400);
            Application.DoEvents();
            await CaptureAsync(form, "01-download-empty");
            Say("accountChip: " + form.AccountChipDebug);
            Say($"files bar initial: visible={form.PageDownload.FilesBarVisible} expanded={form.PageDownload.FilesExpanded} title=[{form.PageDownload.FilesBarTitle}] summary=[{form.PageDownload.FilesBarSummary}]");
            ok &= form.PageDownload.FilesBarVisible && !form.PageDownload.FilesExpanded && !form.PageDownload.QuickFilesVisible;
            using (var dbg = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(dbg, new Rectangle(0, 0, form.Width, form.Height));
                // 调试：单独确认账号芯片能否自行绘制
                var chip = new AccountChip();
                chip.SetBounds(0, 0, 210, 48);
                using var cb = new Bitmap(210, 48);
                chip.DrawToBitmap(cb, new Rectangle(0, 0, 210, 48));
                Say($"standalone chip pixel(100,25)={cb.GetPixel(100, 25)}");
                chip.Dispose();
            }

            // ---- 设置页
            form.Navigate("settings");
            Application.DoEvents();
            await CaptureAsync(form, "02-settings");

            // ---- 关于页
            form.Navigate("about");
            Application.DoEvents();
            await CaptureAsync(form, "03-about");

            // ---- 队列空状态
            form.Navigate("queue");
            Application.DoEvents();
            await CaptureAsync(form, "04-queue-empty");

            // ---- 稍后再看 / 收藏夹（未登录提示）
            form.Navigate("library");
            Application.DoEvents();
            await Task.Delay(700);
            await CaptureAsync(form, "05-library");
            Say("library-watchlater: " + form.PageLibrary.DebugSummary);
            try
            {
                await form.PageLibrary.SwitchToFavoritesForTestAsync();
                await Task.Delay(1000);
                Say("library-favorites: " + form.PageLibrary.DebugSummary);
                await CaptureAsync(form, "05b-library-favorites");
                await form.PageLibrary.SelectFolderForTestAsync(0);
                Say("library-folder0: " + form.PageLibrary.DebugSummary);
                if (form.PageLibrary.FavoriteTotal > 40)
                {
                    await form.PageLibrary.NextFavoritePageForTestAsync();
                    await Task.Delay(500);
                    Application.DoEvents();
                    var page2Ok = form.PageLibrary.CurrentFavoritePage == 2 && form.PageLibrary.CardCount > 0;
                    ok &= page2Ok;
                    Say($"library-page2 ok={page2Ok} page={form.PageLibrary.CurrentFavoritePage} cards={form.PageLibrary.CardCount} total={form.PageLibrary.FavoriteTotal}");
                    await CaptureAsync(form, "05c-library-favorites-page2");
                    await form.PageLibrary.LoadMoreForTestAsync();
                    await Task.Delay(500);
                    Application.DoEvents();
                    var moreOk = form.PageLibrary.CurrentFavoritePage == 3 && form.PageLibrary.CardCount > 40;
                    ok &= moreOk;
                    Say($"library-loadmore ok={moreOk} page={form.PageLibrary.CurrentFavoritePage} cards={form.PageLibrary.CardCount} total={form.PageLibrary.FavoriteTotal}");
                    await CaptureAsync(form, "05d-library-favorites-loadmore");
                }
            }
            catch (Exception ex) { Say("library smoke error: " + ex.Message); }

            // ---- 下载页：解析普通视频
            form.Navigate("download");
            Application.DoEvents();
            var page = form.PageDownload;
            var parseTask = page.TestParseAsync("https://www.bilibili.com/video/BV1zYU7zWELX");
            var parsed = await WaitFor(() => !page.IsParsing && page.HasMedia, 25000);
            try { await parseTask; } catch { }
            ok &= parsed;
            Say($"parse video ok={parsed} banner=[{page.BannerText}]");
            if (parsed)
            {
                var ready = await WaitFor(() => page.HasPlayInfo, 15000);
                ok &= ready;
                Say($"playinfo ok={ready} videos=[{string.Join(" || ", page.VideoOptionLabels)}] audios=[{string.Join(" || ", page.AudioOptionLabels)}]");
                Say($"selected video=[{page.SelectedVideoLabel}] audio=[{page.SelectedAudioLabel}]");
                await Task.Delay(900); // 等封面加载
                Application.DoEvents();
                await CaptureAsync(form, "05-download-video");

                if (page.CurrentMedia is not null)
                {
                    DirectLinkDialog? links = null;
                    BatchImportDialog? batch = null;
                    try
                    {
                        links = new DirectLinkDialog(page.CurrentMedia, page.CurrentEpisode, page.CurrentPlay, page.CurrentVideoFormat, page.CurrentAudioFormat);
                        links.Show(form);
                        await Task.Delay(500);
                        if (links.IsHandleCreated) CaptureHwnd(links, Path.Combine(_dir, "12-direct-links.png"));
                        links.Close();
                        batch = new BatchImportDialog(form);
                        batch.Show(form);
                        await Task.Delay(400);
                        if (batch.IsHandleCreated) CaptureHwnd(batch, Path.Combine(_dir, "13-batch-import.png"));
                        batch.Close();
                    }
                    catch (Exception ex) { Say("dialog smoke error: " + ex.Message); }
                    finally { try { links?.Close(); batch?.Close(); } catch { } }
                }

                if (page.CurrentMedia is not null && page.CurrentEpisode is not null)
                {
                    PreviewForm? preview = null;
                    try
                    {
                        preview = new PreviewForm(page.CurrentMedia, page.CurrentEpisode);
                        preview.Show(form);
                        var previewReady = await WaitFor(() => preview.IsReady, 12000);
                        Say($"preview ready={previewReady}");
                        await Task.Delay(1200);
                        if (preview.IsHandleCreated) CaptureHwnd(preview, Path.Combine(_dir, "11-preview.png"));
                    }
                    catch (Exception ex) { Say("preview error: " + ex.Message); }
                    finally { try { preview?.Close(); } catch { } }
                }

                // 加入队列 -> 自动跳转任务队列
                page.TestAdd();
                Application.DoEvents();
                await Task.Delay(250);
                await CaptureAsync(form, "06-queue-running");
                var tasks = form.Tasks;
                var done = await WaitFor(() => tasks.Snapshot().Count > 0 && tasks.Snapshot().All(t => t.Status is DownloadStatus.Completed or DownloadStatus.Failed or DownloadStatus.Canceled), 30000);
                var t0 = tasks.Snapshot().FirstOrDefault();
                ok &= done && t0?.Status == DownloadStatus.Completed;
                Say($"video task done={done} status={t0?.Status} output=[{t0?.OutputPath}] size={t0?.TotalBytes} err=[{t0?.Error}]");
                await Task.Delay(700);
                Application.DoEvents();
                await CaptureAsync(form, "07-queue-done");
            }

            // ---- 番剧（凡修 ep733316 = 默认首集）
            form.Navigate("download");
            Application.DoEvents();
            parseTask = page.TestParseAsync("https://www.bilibili.com/bangumi/play/ep733316");
            parsed = await WaitFor(() => !page.IsParsing && page.HasMedia, 25000);
            try { await parseTask; } catch { }
            ok &= parsed;
            Say($"parse pgc ok={parsed} banner=[{page.BannerText}]");
            if (parsed)
            {
                var ready = await WaitFor(() => page.HasPlayInfo, 15000);
                ok &= ready;
                Say($"pgc playinfo ok={ready} videos={page.VideoOptionLabels.Length} audios={page.AudioOptionLabels.Length} epCardH={page.EpisodeCardHeight} epListH={page.EpisodeListHeight}");
                Say($"pgc selected video=[{page.SelectedVideoLabel}] audio=[{page.SelectedAudioLabel}]");
                await Task.Delay(1200);
                Application.DoEvents();
                await CaptureAsync(form, "08-download-bangumi");
            }

            // ---- 电影（欢迎来龙餐馆 ss317366，会员试看）
            form.Navigate("download");
            Application.DoEvents();
            parseTask = page.TestParseAsync("https://www.bilibili.com/bangumi/play/ss317366");
            parsed = await WaitFor(() => !page.IsParsing && page.HasMedia, 25000);
            try { await parseTask; } catch { }
            ok &= parsed;
            Say($"parse movie ok={parsed} banner=[{page.BannerText}]");
            if (parsed)
            {
                var ready = await WaitFor(() => page.HasPlayInfo, 15000);
                ok &= ready;
                Say($"movie playinfo ok={ready} video=[{page.SelectedVideoLabel}] audio=[{page.SelectedAudioLabel}] epCardH={page.EpisodeCardHeight} epListH={page.EpisodeListHeight}");
                await Task.Delay(1200);
                Application.DoEvents();
                await CaptureAsync(form, "09-download-movie");
            }

            // ---- v1.2 新增界面：清空输入框 / 本地缓存面板 / 搜索窗口 / 任务进度绘制
            form.Navigate("download");
            Application.DoEvents();
            page.TestInputText = "BV1test";
            var clearAvailable = page.ClearInputShown && page.TestInputText.Length > 0;
            page.TestClearInput();
            var cleared = page.TestInputText.Length == 0;
            ok &= clearAvailable && cleared;
            Say($"input clear button available={clearAvailable} cleared={cleared}");

            try
            {
                var fixture = Path.Combine(_dir, "cache-fixture");
                var leaf = Path.Combine(fixture, "1001", "2001");
                Directory.CreateDirectory(leaf);
                var srcCache = Path.Combine(Path.GetDirectoryName(_dir) ?? _dir, "featuretest", "work", "bili-cache", "123456", "789012");
                if (Directory.Exists(srcCache))
                {
                    foreach (var f in Directory.GetFiles(srcCache)) File.Copy(f, Path.Combine(leaf, Path.GetFileName(f)), true);
                }
                else
                {
                    File.WriteAllText(Path.Combine(leaf, "entry.json"), "{\"title\":\"本地缓存测试\",\"type_tag\":\"80\",\"page_data\":{\"part\":\"第1话\",\"duration\":3}}", Encoding.UTF8);
                    File.WriteAllBytes(Path.Combine(leaf, "video.m4s"), new byte[2048]);
                    File.WriteAllBytes(Path.Combine(leaf, "audio.m4s"), new byte[1024]);
                }
                var cacheCount = await page.TestShowLocalPanelAsync(fixture);
                Application.DoEvents();
                await Task.Delay(500);
                Say($"local panel visible={page.LocalPanelVisible} cacheCount={cacheCount} panelCount={page.TestLocalCacheCount}");
                ok &= page.LocalPanelVisible && cacheCount > 0;
                await CaptureAsync(form, "14-local-cache-panel");
                page.TestShowLocalFiles();
                Application.DoEvents();
                await Task.Delay(500);
                Say($"local files tab count={page.TestLocalFileCount}");
                await CaptureAsync(form, "15-local-files");
                page.TestCloseLocalPanel();
                Application.DoEvents();
            }
            catch (Exception ex) { Say("local panel smoke error: " + ex.Message); ok = false; }

            SearchDialog? searchDlg = null;
            try
            {
                searchDlg = new SearchDialog(form);
                searchDlg.Show(form);
                await Task.Delay(350);
                var videoSearchOk = await searchDlg.TestSearchAsync("凡人修仙传", 0, 1);
                Say($"search video ok={videoSearchOk} count={searchDlg.ResultCount} page={searchDlg.CurrentPage}/{searchDlg.NumPages} total={searchDlg.TotalResults} status=[{searchDlg.StatusText}]");
                await Task.Delay(500);
                if (searchDlg.IsHandleCreated) CaptureHwnd(searchDlg, Path.Combine(_dir, "16-search-video.png"));
                await Task.Delay(900);
                var bangumiSearchOk = await searchDlg.TestSearchAsync("凡人修仙传", 1, 1);
                Say($"search bangumi ok={bangumiSearchOk} count={searchDlg.ResultCount} page={searchDlg.CurrentPage}/{searchDlg.NumPages} total={searchDlg.TotalResults} status=[{searchDlg.StatusText}]");
                await Task.Delay(500);
                if (searchDlg.IsHandleCreated) CaptureHwnd(searchDlg, Path.Combine(_dir, "16b-search-bangumi.png"));
                ok &= videoSearchOk && bangumiSearchOk;
            }
            catch (Exception ex) { Say("search dialog smoke error: " + ex.Message); ok = false; }
            finally { try { searchDlg?.Close(); searchDlg?.Dispose(); } catch { } }

            try
            {
                using var demo = new TaskListView(form.Images) { Size = new Size(940, 260) };
                demo.SetTasks(new List<DownloadTask>
                {
                    new DownloadTask
                    {
                        Media = new MediaInfo { Title = "进度绘制示例" }, Episode = new EpisodeItem { Title = "P1" }, DisplayTitle = "正在下载 · 预计时间与速度示例",
                        Status = DownloadStatus.Downloading, StageText = "正在下载视频", TotalBytes = 100L * 1024 * 1024,
                        DownloadedBytes = 35L * 1024 * 1024, SpeedBps = 4L * 1024 * 1024, ActualQuality = "1080P 高清"
                    },
                    new DownloadTask
                    {
                        Media = new MediaInfo { Title = "合成示例" }, Episode = new EpisodeItem { Title = "P1" }, DisplayTitle = "正在合成 · FFmpeg 真实进度示例",
                        Status = DownloadStatus.Merging, StageText = "FFmpeg 无损合成中…", MergeProgress = 0.42, TotalBytes = 100L * 1024 * 1024,
                        DownloadedBytes = 100L * 1024 * 1024, ActualQuality = "1080P 高清"
                    }
                });
                using var bmp = new Bitmap(940, 260, PixelFormat.Format32bppArgb);
                demo.DrawToBitmap(bmp, new Rectangle(0, 0, 940, 260));
                bmp.Save(Path.Combine(_dir, "17-task-progress.png"), ImageFormat.Png);
                Say("task progress demo captured (ETA + FFmpeg merge 42%)");
            }
            catch (Exception ex) { Say("task progress demo error: " + ex.Message); }

            // ---- v1.3：首页已下载文件默认折叠 + 独立“已下载”页面
            try
            {
                form.Navigate("download");
                Application.DoEvents();
                await Task.Delay(350);
                var collapsedOk = page.FilesBarVisible && !page.FilesExpanded && !page.QuickFilesVisible;
                ok &= collapsedOk;
                Say($"home files bar collapsedByDefault={collapsedOk} summary=[{page.FilesBarSummary}]");
                await CaptureAsync(form, "18-home-files-collapsed");
                page.TestToggleFiles();
                Application.DoEvents();
                await Task.Delay(500);
                var expandedOk = page.FilesExpanded && page.QuickFilesVisible && page.QuickFileCount > 0;
                ok &= expandedOk;
                Say($"home files expanded={expandedOk} quickCount={page.QuickFileCount} summary=[{page.FilesBarSummary}]");
                await CaptureAsync(form, "18b-home-files-expanded");
                page.TestToggleFiles();
                Application.DoEvents();
                await Task.Delay(300);
                var recollapsed = !page.FilesExpanded && !page.QuickFilesVisible;
                ok &= recollapsed;
                Say($"home files recollapsed={recollapsed}");

                form.Navigate("downloaded");
                Application.DoEvents();
                await Task.Delay(500);
                var pageCount = form.PageDownloaded.FileCount;
                Say($"downloaded page visible={form.PageDownloaded.Visible} count={pageCount} summary=[{form.PageDownloaded.View.SummaryText}]");
                ok &= form.PageDownloaded.Visible && pageCount > 0;
                await CaptureAsync(form, "19-downloaded-page");
                var probeName = "__ui_delete_probe__.txt";
                var probePath = Path.Combine(form.Settings.DownloadDirectory, probeName);
                File.WriteAllText(probePath, "probe");
                form.PageDownloaded.RefreshFiles();
                Application.DoEvents();
                var afterProbe = form.PageDownloaded.FileCount == pageCount + 1;
                var deleted = form.PageDownloaded.View.DeleteFileForTest(probeName);
                Application.DoEvents();
                var gone = !File.Exists(probePath) && form.PageDownloaded.FileCount == pageCount;
                ok &= afterProbe && deleted && gone;
                Say($"downloaded page delete probe: listed={afterProbe} deleted={deleted} gone={gone} count={form.PageDownloaded.FileCount}");
                form.Navigate("download");
                Application.DoEvents();
            }
            catch (Exception ex) { Say("downloaded page smoke error: " + ex.Message); ok = false; }

            // ---- 登录窗口（WebView2 网页跳转）
            login = form.OpenLoginModeless();
            Say("LoginForm shown; waiting WebView2");
            var loginReady = await WaitFor(() => login.IsWebReady, 35000);
            Say($"WebView2 ready={loginReady} status=[{login.CurrentStatus}]");
            if (loginReady) await Task.Delay(3500); // 等待登录网页加载完成
            Directory.CreateDirectory(AppPaths.WebViewDataDir);
            var wvFiles = Directory.Exists(AppPaths.WebViewDataDir) ? Directory.GetFileSystemEntries(AppPaths.WebViewDataDir).Length : 0;
            Say($"WebView2 data dir entries={wvFiles}");
            try
            {
                login.Refresh();
                await Task.Delay(600);
                var pw = CaptureHwnd(login, Path.Combine(_dir, "10-login-window.png"));
                Say($"login PrintWindow ok={pw}");
                if (!pw)
                {
                    using var lb = new Bitmap(login.Width, login.Height);
                    login.DrawToBitmap(lb, new Rectangle(0, 0, login.Width, login.Height));
                    lb.Save(Path.Combine(_dir, "10-login-window.png"), ImageFormat.Png);
                    Say("saved 10-login-window.png (DrawToBitmap fallback)");
                }
            }
            catch (Exception ex) { Say("login capture error: " + ex.Message); }
            ok &= wvFiles > 0 && loginReady;
            login.Close();
            login = null;
        }
        catch (Exception ex)
        {
            ok = false;
            Say("EXCEPTION " + ex);
        }
        finally
        {
            try { login?.Close(); } catch { }
            try { form?.Close(); } catch { }
            await Task.Delay(700);
            Application.DoEvents();
        }
        Say("RESULT " + (ok ? "PASS" : "FAIL"));
        File.WriteAllText(Path.Combine(_dir, "uitest-result.txt"), _report.ToString(), Encoding.UTF8);
        return ok ? 0 : 1;
    }

    /// <summary>在真实消息循环中驱动界面（供 Program --uitest 调用）。</summary>
    public static int Run(string outputDir)
    {
        var code = 1;
        using var pump = new Form
        {
            ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Location = new Point(-30000, -30000), Size = new Size(1, 1), Opacity = 0
        };
        pump.Shown += async (_, _) =>
        {
            try { code = await RunAsync(outputDir); }
            catch (Exception ex)
            {
                try { Directory.CreateDirectory(outputDir); File.WriteAllText(Path.Combine(outputDir, "uitest-crash.txt"), ex.ToString(), Encoding.UTF8); } catch { }
                code = 2;
            }
            finally { pump.Close(); }
        };
        Application.Run(pump);
        return code;
    }
}
