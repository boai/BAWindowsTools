using System;
using System.IO;

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

using BAWindowsTools.App.Services;
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Core;
using BAWindowsTools.Core.ChangeJournal;
using BAWindowsTools.Core.Debloat;
using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Core.Logging;
using BAWindowsTools.Core.Modules;
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Core.Rules;
using BAWindowsTools.Core.Settings;
using BAWindowsTools.Core.Updates;
using BAWindowsTools.Modules.Cleaner;
using BAWindowsTools.Modules.Debloat;
using BAWindowsTools.Modules.Disk;
using BAWindowsTools.Modules.Files;
using BAWindowsTools.Platform.Mac;
using BAWindowsTools.Platform.Windows;
using BAWindowsTools.Sdk;

using Microsoft.Extensions.DependencyInjection;

namespace BAWindowsTools.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private HttpClient? _httpClient;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var platform = CreatePlatformInfo();
            var dataRoot = AppDataPaths.GetRoot();
            Directory.CreateDirectory(dataRoot);

            IRegistryService registry = OperatingSystem.IsWindows()
                ? new WindowsRegistryService()
                : new MacRegistryService();

            IChangeJournal journal = new FileChangeJournal(Path.Combine(dataRoot, "changes.jsonl"));
            IQuarantineService quarantine = new FileQuarantineService(Path.Combine(dataRoot, "quarantine"));
            IModuleLoggerFactory loggerFactory = new FileModuleLoggerFactory(Path.Combine(dataRoot, "logs"));
            IModuleSettingsFactory settingsFactory = new ModuleSettingsFactory(Path.Combine(dataRoot, "settings"));
            IElevationBroker helper = new NamedPipeHelperClient(HelperPipeNames.Default);

            _services = new ServiceCollection()
                .AddSingleton<IPlatformInfo>(platform)
                .AddSingleton(journal)
                .AddSingleton(quarantine)
                .AddSingleton(helper)
                .BuildServiceProvider();

#if STORE_CHANNEL
            var channel = ModuleChannel.Store;
#else
            var channel = ModuleChannel.Full;
#endif

            var currentVersion = AppVersionInfo.GetCurrentVersion(typeof(App).Assembly);
            var updateOptions = new UpdateOptions { IncludePrereleases = currentVersion.IsPrerelease };
            _httpClient = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            var updateService = new UpdateService(
                new GitHubReleaseSource(_httpClient, updateOptions),
                new UpdateDownloader(_httpClient, updateOptions),
                currentVersion,
                updateOptions.IncludePrereleases);

            var host = new ModuleHost(
                _services,
                loggerFactory,
                settingsFactory,
                platform,
                channel,
                new Version(1, 0));

            var ruleStore = new JsonRuleStore(Path.Combine(
                AppContext.BaseDirectory,
                "rules",
                "core",
                "cleaner.rules.json"));
            var cleanerService = new CleanerService(
                ruleStore,
                quarantine,
                journal,
                platform,
                channel,
                loggerFactory.Create(CleanerService.ModuleId));
            var cleanerPage = new CleanerPageViewModel(cleanerService);

            var debloatStore = new JsonDebloatItemStore(Path.Combine(
                AppContext.BaseDirectory,
                "rules",
                "core",
                "debloat.items.json"));
            var debloatService = new DebloatService(
                debloatStore,
                registry,
                journal,
                platform,
                channel,
                loggerFactory.Create(DebloatService.ModuleId));
            var debloatPage = new DebloatPageViewModel(debloatService);

            var fileService = new FileDedupService(
                quarantine,
                journal,
                platform,
                loggerFactory.Create(FileDedupService.ModuleId));
            var filesPage = new FilesPageViewModel(fileService, new PreviewService(), new AvaloniaFolderPicker());

            var diskService = new DiskUsageService(
                platform,
                loggerFactory.Create(DiskUsageService.ModuleId));
            var diskPage = new DiskPageViewModel(diskService);

            var userShell = new UserShell();
            var aboutPage = new AboutPageViewModel(
                updateService,
                platform,
                channel,
                userShell,
                UserFolders.GetDownloadsDirectory());

            var pageFactory = new PageViewModelFactory(cleanerPage, debloatPage, filesPage, diskPage);
            var quarantinePreferences = new QuarantinePreferences(settingsFactory.Create("app.quarantine"));
            var quarantinePage = new QuarantinePageViewModel(quarantine, quarantinePreferences);

            IModule[] modules =
            [
                new CleanerModule(cleanerService),
                new DebloatModule(debloatService),
                new FilesModule(fileService),
                new DiskModule(diskService)
            ];

#if STORE_CHANNEL
            modules = modules.Where(module => module.Manifest.StoreSafe).ToArray();
#endif

            host.LoadAsync(modules).AsTask().GetAwaiter().GetResult();

            var channelName = channel == ModuleChannel.Full ? "完整版" : "Store 版";
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel(host.Modules, platform, channelName, pageFactory, aboutPage, quarantinePage)
            };
            desktop.MainWindow.Show();
            desktop.MainWindow.Activate();


            _ = debloatPage.RefreshCommand.ExecuteAsync(null);
            _ = diskPage.LoadVolumesCommand.ExecuteAsync(null);
            _ = PurgeExpiredQuarantineAsync(
                quarantine,
                quarantinePreferences,
                loggerFactory.Create("app.quarantine"));

            desktop.ShutdownRequested += (_, _) =>
            {
                filesPage.Dispose();
                host.ShutdownAsync().AsTask().GetAwaiter().GetResult();
                _httpClient?.Dispose();
                _services?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static IPlatformInfo CreatePlatformInfo()
    {
        return OperatingSystem.IsWindows()
            ? new WindowsPlatformInfo()
            : new MacPlatformInfo();
    }

    private static async Task PurgeExpiredQuarantineAsync(
        IQuarantineService quarantine,
        QuarantinePreferences preferences,
        IModuleLogger logger)
    {
        try
        {
            var days = await preferences.GetRetentionDaysAsync().ConfigureAwait(false);
            var purged = await quarantine.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-days)).ConfigureAwait(false);
            if (purged > 0)
            {
                logger.Info($"Purged {purged} expired quarantine item(s) (retention {days} days).");
            }
        }
        catch (Exception exception)
        {
            logger.Warn($"Quarantine startup purge failed: {exception.Message}");
        }
    }
}
