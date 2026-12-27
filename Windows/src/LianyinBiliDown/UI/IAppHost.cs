using LianyinBiliDown.Services;

namespace LianyinBiliDown.UI;

public interface IAppHost
{
    BiliApiClient Api { get; }
    TaskManager Tasks { get; }
    ImageLoader Images { get; }
    CredentialStore Credentials { get; }
    AppSettings Settings { get; }
    void Navigate(string key);
    void ShowLogin();
    void UpdateSettings(AppSettings newSettings, bool save);
    Task OpenDownloadLinkAsync(string link);
}
