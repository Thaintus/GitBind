using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Common;
using GitBind.Application.Git;
using GitBind.Application.Security;
using GitBind.Application.Settings;
using GitBind.Desktop;

namespace GitBind.Desktop.ViewModels;

/// <summary>
/// 设置页 ViewModel。
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    private const string LanguageKey = "settings.language";

    private readonly IApplicationDataPath _dataPath;
    private readonly IGitLocator _gitLocator;
    private readonly ISshLocator _sshLocator;
    private readonly ILocalizationService _localization;
    private readonly ISettingsRepository _settings;
    private Task? _pendingLoad;
    private bool _restoringPreferences;
    private bool _trayEdited;

    [ObservableProperty]
    private string _realGitPath = string.Empty;

    [ObservableProperty]
    private string _gitVersion = string.Empty;

    [ObservableProperty]
    private string _sshExecutable = string.Empty;

    // 初次进入时路径尚未返回，只有完成探测后才显示缺失提示。
    [ObservableProperty]
    private bool _gitNotDetected;

    [ObservableProperty]
    private bool _sshNotDetected;

    [ObservableProperty]
    private string _databasePath = string.Empty;

    [ObservableProperty]
    private string _dataDirectory = string.Empty;

    [ObservableProperty]
    private CultureOption _selectedLanguage;

    /// <summary>关闭主窗口时是否隐藏到系统托盘；使用与主窗口一致的平台默认值。</summary>
    [ObservableProperty]
    private bool _closeToTrayOnClose = DesktopSettingKeys.DefaultCloseToTrayOnClose;

    public ObservableCollection<CultureOption> Languages { get; } = [];

    /// <summary>读取桌面程序集的发布版本，保留预发布后缀，隐藏构建提交哈希。</summary>
    public string ApplicationVersion { get; } = ReadApplicationVersion();

    public Uri ProjectUri { get; } = new("https://github.com/Thaintus/GitBind");

    public string ProjectUrl => ProjectUri.AbsoluteUri;

    internal void ReportProjectOpenFailed()
        => DialogHelper.Notify(_localization.GetString("Settings.OpenProjectFailed", ProjectUrl), this);

    internal void ReportCopyFailed()
        => DialogHelper.Notify(_localization.GetString("Settings.CopyFailed"), this);

    private static string ReadApplicationVersion()
    {
        var assembly = typeof(SettingsViewModel).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return !string.IsNullOrWhiteSpace(version)
            ? version.Split('+')[0]
            : assembly.GetName().Version?.ToString(3) ?? string.Empty;
    }

    public SettingsViewModel(
        IApplicationDataPath dataPath,
        IGitLocator gitLocator,
        ISshLocator sshLocator,
        ILocalizationService localization,
        ISettingsRepository settings)
    {
        _dataPath = dataPath;
        _gitLocator = gitLocator;
        _sshLocator = sshLocator;
        _localization = localization;
        _settings = settings;

        Languages.Add(new CultureOption("zh-CN", "简体中文"));
        Languages.Add(new CultureOption("en-US", "English"));

        _selectedLanguage = Languages[0];
    }

    public Task LoadAsync() => _pendingLoad is { IsCompleted: false }
        ? _pendingLoad : _pendingLoad = LoadCoreAsync();

    private async Task LoadCoreAsync()
    {
        DatabasePath = _dataPath.DatabasePath;
        DataDirectory = _dataPath.DataDirectory;

        // PATH 探测和 SQLite 查询均含同步 I/O，导航和手动检测复用尚未完成的读取。
        _trayEdited = false;
        var (closeToTray, git, ssh) = await Task.Run(async () =>
            (await _settings.GetAsync(DesktopSettingKeys.CloseToTrayOnClose),
                await _gitLocator.LocateAsync(), await _sshLocator.LocateAsync()));
        RealGitPath = git ?? string.Empty;
        SshExecutable = ssh ?? string.Empty;
        GitNotDetected = string.IsNullOrWhiteSpace(git);
        SshNotDetected = string.IsNullOrWhiteSpace(ssh);

        // 回填不持久化，也不覆盖等待路径探测期间用户刚改过的选项。
        _restoringPreferences = true;
        try
        {
            var current = _localization.CurrentCulture.Name;
            SelectedLanguage = Languages.FirstOrDefault(l => l.Name == current) ?? Languages[0];
            if (!_trayEdited)
                CloseToTrayOnClose = bool.TryParse(closeToTray, out var enabled)
                    ? enabled : DesktopSettingKeys.DefaultCloseToTrayOnClose;
        }
        finally { _restoringPreferences = false; }
    }

    partial void OnSelectedLanguageChanged(CultureOption value)
    {
        if (_restoringPreferences || value is null)
        {
            return;
        }

        var culture = new CultureInfo(value.Name);
        _ = _localization.SetCultureAsync(culture);

        // 持久化语言选择。
        _ = _settings.SetAsync(LanguageKey, value.Name);
    }

    partial void OnCloseToTrayOnCloseChanged(bool value)
    {
        if (_restoringPreferences) return;
        _trayEdited = true;
        _ = _settings.SetAsync(DesktopSettingKeys.CloseToTrayOnClose, value.ToString());
    }

    [RelayCommand]
    private async Task DetectAsync()
    {
        try { await LoadAsync(); }
        catch (Exception) { DialogHelper.Notify(_localization.GetString("Navigation.LoadFailed"), this); }
    }
}

/// <summary>语言选项。</summary>
public sealed class CultureOption
{
    public string Name { get; }

    public string Label { get; }

    public CultureOption(string name, string label)
    {
        Name = name;
        Label = label;
    }

    public override string ToString() => Label;
}
