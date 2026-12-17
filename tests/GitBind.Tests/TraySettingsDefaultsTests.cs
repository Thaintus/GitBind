using GitBind.Application.Common;
using GitBind.Application.Git;
using GitBind.Application.Security;
using GitBind.Desktop.Localization;
using GitBind.Desktop.ViewModels;
using GitBind.Tests.Fakes;

namespace GitBind.Tests;

public sealed class TraySettingsDefaultsTests
{
    [Theory]
    [InlineData("zh-CN")]
    [InlineData("en-US")]
    public async Task WindowTrayAndAboutUseTheSameProduct(string culture)
    {
        var localization = new LocalizationService();
        await localization.SetCultureAsync(System.Globalization.CultureInfo.GetCultureInfo(culture));
        var vm = new SettingsViewModel(new FixturePaths(), new EmptyLocator(), new EmptyLocator(),
            localization, new FakeSettingsRepository());

        Assert.Equal("GitBind", localization.GetString("App.Title"));
        Assert.StartsWith("GitBind - ", localization.GetString("Tray.Tooltip"));
        Assert.EndsWith(" GitBind", localization.GetString("Tray.Exit"));
        Assert.Equal("https://github.com/Thaintus/GitBind", vm.ProjectUrl);
        Assert.Equal(vm.ProjectUrl, vm.ProjectUri.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    public async Task UnsetOrInvalidPreference_UsesPlatformDefault(string? stored)
    {
        var settings = new FakeSettingsRepository();
        if (stored is not null) await settings.SetAsync("settings.close_to_tray_on_close", stored);
        var vm = Create(settings);
        Assert.Equal(!OperatingSystem.IsLinux(), vm.CloseToTrayOnClose);
        await vm.LoadAsync();
        Assert.Equal(!OperatingSystem.IsLinux(), vm.CloseToTrayOnClose);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitPreference_IsPreservedOnEveryPlatform(bool value)
    {
        var settings = new FakeSettingsRepository();
        var stored = value.ToString().ToLowerInvariant();
        await settings.SetAsync("settings.close_to_tray_on_close", stored);
        var vm = Create(settings);
        await vm.LoadAsync();
        Assert.Equal(value, vm.CloseToTrayOnClose);
        Assert.Equal(stored, await settings.GetAsync("settings.close_to_tray_on_close"));
    }

    [Fact]
    public async Task Detection_ReusesPendingLookupAndPreservesUserChangesWithoutReapplyingLanguage()
    {
        var settings = new FakeSettingsRepository();
        var localization = new LocalizationService();
        await localization.SetCultureAsync(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        var changes = 0;
        localization.CultureChanged += (_, _) => changes++;
        var git = new PausedLocator();
        var vm = new SettingsViewModel(new FixturePaths(), git, new EmptyLocator(), localization, settings);
        var newPreference = !vm.CloseToTrayOnClose;
        var load = vm.LoadAsync();
        try
        {
            await git.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Same(load, vm.LoadAsync());
            vm.CloseToTrayOnClose = newPreference;
        }
        finally { git.Finish.TrySetResult("fixture-git"); }
        await load.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("fixture-git", vm.RealGitPath);
        Assert.Equal(newPreference, vm.CloseToTrayOnClose);
        Assert.Equal(vm.CloseToTrayOnClose.ToString(), await settings.GetAsync("settings.close_to_tray_on_close"));
        Assert.Equal("en-US", vm.SelectedLanguage.Name);
        Assert.Equal(0, changes);
        Assert.Null(await settings.GetAsync("settings.language"));
        vm.SelectedLanguage = vm.Languages[0];
        Assert.Equal("zh-CN", await settings.GetAsync("settings.language"));
        Assert.Equal(1, changes);
    }

    private static SettingsViewModel Create(FakeSettingsRepository settings)
        => new(new FixturePaths(), new EmptyLocator(), new EmptyLocator(), new LocalizationService(), settings);

    private sealed class EmptyLocator : IGitLocator, ISshLocator
    {
        public Task<string?> LocateAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
    }

    private sealed class PausedLocator : IGitLocator
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<string?> Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string?> LocateAsync(CancellationToken ct = default)
        {
            Started.TrySetResult();
            return Finish.Task;
        }
    }

    private sealed class FixturePaths : IApplicationDataPath
    {
        public string DataDirectory => "fixture-data";
        public string DatabasePath => "fixture-db";
        public string LogDirectory => "fixture-logs";
        public string KeysDirectory => "fixture-keys";
    }
}
