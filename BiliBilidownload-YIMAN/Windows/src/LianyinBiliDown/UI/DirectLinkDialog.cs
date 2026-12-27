using System.Text;
using System.Windows.Forms;
using LianyinBiliDown.Models;
using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

/// <summary>直链导出：视频 / 音频 / 备用镜像 / 封面 / 弹幕 / 页面地址。</summary>
public sealed class DirectLinkDialog : Form
{
    private readonly string _allText;
    private readonly string _videoText;
    private readonly string _audioText;

    public DirectLinkDialog(MediaInfo media, EpisodeItem? ep, PlayInfo? play, VideoFormat? video, AudioFormat? audio)
    {
        Text = "导出直链 · " + AppInfo.Name;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(820, 610);
        BackColor = Theme.Bg;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var videoLinks = new List<string>();
        var audioLinks = new List<string>();
        if (play is not null)
        {
            if (play.DirectParts.Count > 0)
            {
                foreach (var p in play.DirectParts)
                {
                    videoLinks.Add(p.Url);
                    videoLinks.AddRange(p.Backups);
                }
            }
            else
            {
                if (video is not null) { videoLinks.Add(video.Url); videoLinks.AddRange(video.Backups); }
                if (audio is not null) { audioLinks.Add(audio.Url); audioLinks.AddRange(audio.Backups); }
            }
        }
        var pageUrl = media.Kind == MediaKind.Pgc && ep?.EpId > 0
            ? $"https://www.bilibili.com/bangumi/play/ep{ep.EpId}"
            : $"https://www.bilibili.com/video/{(!string.IsNullOrWhiteSpace(media.Bvid) ? media.Bvid : "av" + media.Aid)}" +
              (ep is not null && ep.Page > 1 ? $"?p={ep.Page}" : "");
        var danmakuUrl = ep is not null && ep.Cid > 0 ? "https://api.bilibili.com/x/v1/dm/list.so?oid=" + ep.Cid : "";

        var sb = new StringBuilder();
        sb.AppendLine("涟音 BiliDown · 直链导出");
        sb.AppendLine("作品：" + media.Title);
        if (ep is not null) sb.AppendLine("剧集 / 分 P：" + ep.EpisodeTitle);
        sb.AppendLine("提示：直链带有 B 站 CDN 的时效签名，通常约 2 小时后失效；失效后请重新解析。");
        sb.AppendLine();
        sb.AppendLine("===== 视频直链 =====");
        _videoText = JoinLinks(videoLinks);
        sb.AppendLine(_videoText.Length > 0 ? _videoText : "（当前没有独立的视频直链，可能为试看 MP4 或音频模式）");
        sb.AppendLine();
        sb.AppendLine("===== 音频直链 =====");
        _audioText = JoinLinks(audioLinks);
        sb.AppendLine(_audioText.Length > 0 ? _audioText : "（当前没有独立的音频直链）");
        sb.AppendLine();
        sb.AppendLine("===== 封面 =====");
        sb.AppendLine(string.IsNullOrWhiteSpace(media.CoverUrl) ? "（无）" : media.CoverUrl);
        sb.AppendLine();
        sb.AppendLine("===== 弹幕 XML =====");
        sb.AppendLine(string.IsNullOrWhiteSpace(danmakuUrl) ? "（当前剧集没有 CID）" : danmakuUrl);
        sb.AppendLine();
        sb.AppendLine("===== 页面地址 =====");
        sb.AppendLine(pageUrl);
        _allText = sb.ToString();

        var title = new TextBlock
        {
            Text = "导出直链", Font = Theme.H2, ForeColor = Theme.Ink, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
        };
        title.SetBounds(24, 14, 300, 34);
        var hint = new TextBlock
        {
            Text = "可以复制给 IDM、Motrix、aria2 等下载工具；备用镜像按顺序排列。链接会过期，失效后重新解析即可。",
            Font = Theme.Small, ForeColor = Theme.InkSecondary, BackColor = Theme.Bg,
            Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
        };
        hint.SetBounds(24, 48, 760, 22);

        var text = new RichTextBox
        {
            Text = _allText, ReadOnly = true, BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface, ForeColor = Theme.Ink,
            Font = new Font("Consolas", 9.2f, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = RichTextBoxScrollBars.Both, WordWrap = false, DetectUrls = false
        };
        var card = new CardPanel { Radius = 16 };
        card.SetBounds(24, 82, 772, 452);
        text.SetBounds(16, 14, 740, 424);
        card.Controls.Add(text);
        card.Resize += (_, _) => text.SetBounds(16, 14, card.Width - 32, card.Height - 28);

        var copyVideo = new LiangButton { Text = "复制视频直链", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        var copyAudio = new LiangButton { Text = "复制音频直链", Style = LiangButtonStyle.Outline, Font = Theme.SmallBold, Radius = 11 };
        var copyAll = new LiangButton { Text = "复制全部", Style = LiangButtonStyle.Primary, Font = Theme.SmallBold, Radius = 11 };
        var close = new LiangButton { Text = "关闭", Style = LiangButtonStyle.Ghost, Font = Theme.SmallBold, Radius = 11 };
        close.SetBounds(ClientSize.Width - 24 - 86, 552, 86, 38);
        copyAll.SetBounds(close.Left - 112, 552, 104, 38);
        copyAudio.SetBounds(copyAll.Left - 126, 552, 118, 38);
        copyVideo.SetBounds(copyAudio.Left - 126, 552, 118, 38);
        copyVideo.Enabled = _videoText.Length > 0;
        copyAudio.Enabled = _audioText.Length > 0;
        copyVideo.Click += (_, _) => CopyToClipboard(_videoText, "视频直链");
        copyAudio.Click += (_, _) => CopyToClipboard(_audioText, "音频直链");
        copyAll.Click += (_, _) => CopyToClipboard(_allText, "全部直链");
        close.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { title, hint, card, copyVideo, copyAudio, copyAll, close });
    }

    private static string JoinLinks(IEnumerable<string> links) =>
        string.Join(Environment.NewLine, links.Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.Ordinal));

    private void CopyToClipboard(string text, string label)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Clipboard.SetText(text);
            MessageBox.Show(this, $"{label}已复制到剪贴板♪\n链接有时效，请尽快使用。", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "复制失败：" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}