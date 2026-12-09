using BAWindowsTools.App.Services;
using BAWindowsTools.Core.Updates;
using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public partial class AboutPageViewModel : ObservableObject
{
    private readonly IUpdateService _updateService;
    private readonly IUserShell _userShell;
    private readonly string _downloadDirectory;

    private UpdateRelease? _release;

    [ObservableProperty]
    private string statusText = "尚未检查更新。点击“检查更新”获取最新版本。";

    [ObservableProperty]
    private string releaseTitle = string.Empty;

    [ObservableProperty]
    private string releaseNotes = string.Empty;

    [ObservableProperty]
    private bool hasUpdate;

    [ObservableProperty]
    private bool isChecking;

    [ObservableProperty]
    private bool isDownloading;

    [ObservableProperty]
    private double downloadProgress;

    [ObservableProperty]
    private string downloadPath = string.Empty;

    public AboutPageViewModel(
        IUpdateService updateService,
        IPlatformInfo platform,
        ModuleChannel channel,
        IUserShell userShell,
        string downloadDirectory)
    {
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        ArgumentNullException.ThrowIfNull(platform);
        _userShell = userShell ?? throw new ArgumentNullException(nameof(userShell));
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadDirectory);
        _downloadDirectory = downloadDirectory;

        VersionText = $"v{_updateService.CurrentVersion}";
        ChannelText = channel == ModuleChannel.Full ? "完整版" : "Store 版";
        PlatformText = $"{platform.OsDescription} · {platform.OsVersion}";
        IsUpdateSupported = platform.IsWindows && channel == ModuleChannel.Full;
        SupportMessage = !platform.IsWindows
            ? "更新检查仅支持 Windows 完整版。"
            : channel != ModuleChannel.Full
                ? "Store 版由 Microsoft Store 管理更新。"
                : string.Empty;

        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync, CanCheckForUpdates);
        DownloadUpdateCommand = new AsyncRelayCommand(DownloadUpdateAsync, CanDownloadUpdate);
        CancelDownloadCommand = new RelayCommand(
            () => DownloadUpdateCommand.Cancel(),
            () => IsDownloading);
        OpenReleasePageCommand = new RelayCommand(OpenReleasePage, CanOpenReleasePage);
        OpenDownloadFolderCommand = new RelayCommand(OpenDownloadFolder, CanOpenDownloadFolder);
    }

    public string VersionText { get; }

    public string ChannelText { get; }

    public string PlatformText { get; }

    public bool IsUpdateSupported { get; }

    public string SupportMessage { get; }

    public IAsyncRelayCommand CheckForUpdatesCommand { get; }

    public IAsyncRelayCommand DownloadUpdateCommand { get; }

    public IRelayCommand CancelDownloadCommand { get; }

    public IRelayCommand OpenReleasePageCommand { get; }

    public IRelayCommand OpenDownloadFolderCommand { get; }

    partial void OnIsCheckingChanged(bool value)
    {
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
        DownloadUpdateCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsDownloadingChanged(bool value)
    {
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
        DownloadUpdateCommand.NotifyCanExecuteChanged();
        CancelDownloadCommand.NotifyCanExecuteChanged();
    }

    partial void OnHasUpdateChanged(bool value)
    {
        DownloadUpdateCommand.NotifyCanExecuteChanged();
        OpenReleasePageCommand.NotifyCanExecuteChanged();
    }

    partial void OnDownloadPathChanged(string value)
    {
        OpenDownloadFolderCommand.NotifyCanExecuteChanged();
    }

    private bool CanCheckForUpdates()
    {
        return IsUpdateSupported && !IsChecking && !IsDownloading;
    }

    private bool CanDownloadUpdate()
    {
        return CanCheckForUpdates() && HasUpdate && _release is not null;
    }

    private bool CanOpenReleasePage()
    {
        return HasUpdate && _release is not null && !string.IsNullOrWhiteSpace(_release.HtmlUrl);
    }

    private bool CanOpenDownloadFolder()
    {
        return !string.IsNullOrWhiteSpace(DownloadPath);
    }

    private async Task CheckForUpdatesAsync()
    {
        if (!CanCheckForUpdates())
        {
            return;
        }

        IsChecking = true;
        HasUpdate = false;
        _release = null;
        ReleaseTitle = string.Empty;
        ReleaseNotes = string.Empty;
        DownloadPath = string.Empty;
        DownloadProgress = 0;
        StatusText = "正在检查更新…";

        try
        {
            var result = await _updateService.CheckForUpdatesAsync();

            if (result.IsUpdateAvailable && result.Release is not null)
            {
                _release = result.Release;
                HasUpdate = true;
                ReleaseTitle = $"v{result.Release.Version}";
                ReleaseNotes = string.IsNullOrWhiteSpace(result.Release.Notes)
                    ? "该版本没有发布说明。"
                    : result.Release.Notes;
            }

            StatusText = result.Message;
        }
        catch (Exception exception)
        {
            StatusText = $"检查更新失败：{exception.Message}";
        }
        finally
        {
            IsChecking = false;
        }
    }

    private async Task DownloadUpdateAsync(CancellationToken cancellationToken)
    {
        if (!CanDownloadUpdate() || _release is null)
        {
            return;
        }

        IsDownloading = true;
        DownloadProgress = 0;
        DownloadPath = string.Empty;
        StatusText = "正在下载并校验 SHA-256…";

        try
        {
            var progress = new Progress<double>(value => DownloadProgress = value * 100);
            var result = await _updateService.DownloadUpdateAsync(
                _release,
                _downloadDirectory,
                progress,
                cancellationToken);

            if (result.Success && !string.IsNullOrWhiteSpace(result.FilePath))
            {
                DownloadPath = result.FilePath;
                StatusText = $"已下载并通过 SHA-256 校验：{result.FilePath}";
            }
            else
            {
                StatusText = result.Message;
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消下载。";
        }
        catch (Exception exception)
        {
            StatusText = $"下载更新失败：{exception.Message}";
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private void OpenReleasePage()
    {
        if (_release is null || string.IsNullOrWhiteSpace(_release.HtmlUrl))
        {
            return;
        }

        try
        {
            _userShell.OpenUrl(_release.HtmlUrl);
        }
        catch (Exception exception)
        {
            StatusText = $"无法打开发布页：{exception.Message}";
        }
    }

    private void OpenDownloadFolder()
    {
        if (string.IsNullOrWhiteSpace(DownloadPath))
        {
            return;
        }

        var directory = Path.GetDirectoryName(DownloadPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            directory = DownloadPath;
        }

        try
        {
            _userShell.OpenFolder(directory);
        }
        catch (Exception exception)
        {
            StatusText = $"无法打开下载文件夹：{exception.Message}";
        }
    }
}
