using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Accounts;
using GitBind.Application.Common;
using GitBind.Application.GlobalMode;
using GitBind.Desktop.Styles;
using GitBind.Domain.Accounts;
using GitBind.Domain.Common;

namespace GitBind.Desktop.ViewModels;

/// <summary>
/// 主窗口 ViewModel，负责导航与全局状态。
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly ILocalizationService _localization;
    private readonly GlobalModeService _globalModeService;
    private readonly IAccountRepository _accountRepository;
    private readonly SemaphoreSlim _globalModeLoadGate = new(1, 1);
    private readonly Dictionary<ViewModelBase, Task<bool>> _navigationLoads = [];
    private int _navigationVersion;

    private readonly DashboardViewModel _dashboard;
    private readonly AccountsViewModel _accounts;
    private readonly ProjectsViewModel _projects;
    private readonly PlatformsViewModel _platforms;
    private readonly SettingsViewModel _settings;

    public ObservableCollection<NavItem> NavigationItems { get; } = [];

    private IReadOnlyList<Account> _globalAccounts = [];
    public IReadOnlyList<Account> Accounts
    {
        get => _globalAccounts;
        private set => SetProperty(ref _globalAccounts, value);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSettingsSelected))]
    private ViewModelBase _currentPage = null!;

    public bool IsSettingsSelected => ReferenceEquals(CurrentPage, _settings);

    public bool CanChangeGlobalMode => _projects.CanManageGroups;

    /// <summary>即使已切换页面，也不能通过 Escape 中断另一页的 Git 或持久化操作。</summary>
    public bool CanCloseWithEscape => !_projects.HasPendingOperations
        && !EnableGlobalModeCommand.IsRunning && !SwitchGlobalAccountCommand.IsRunning && !DisableGlobalModeCommand.IsRunning
        && !_accounts.IsAccountBusy && !_platforms.IsPlatformBusy && !_platforms.IsEditorOpen;

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GlobalModeStatusText))]
    [NotifyPropertyChangedFor(nameof(GlobalModeToggleText))]
    [NotifyPropertyChangedFor(nameof(GlobalModeDisabled))]
    private bool _globalModeEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GlobalModeStatusText))]
    private bool _isApplyingGlobalMode;

    [ObservableProperty]
    private string _globalAccountAlias = string.Empty;

    [ObservableProperty]
    private Account? _selectedGlobalAccount;

    private string _globalModeFeedback = string.Empty;
    public string GlobalModeFeedback
    {
        get => _globalModeFeedback;
        set
        {
            SetNotice(ref _globalModeFeedback, value);
            OnPropertyChanged(nameof(HasGlobalModeFeedback));
        }
    }

    public MainViewModel(
        ILocalizationService localization,
        GlobalModeService globalModeService,
        IAccountRepository accountRepository,
        DashboardViewModel dashboard,
        AccountsViewModel accounts,
        ProjectsViewModel projects,
        PlatformsViewModel platforms,
        SettingsViewModel settings)
    {
        _localization = localization;
        _globalModeService = globalModeService;
        _accountRepository = accountRepository;
        _dashboard = dashboard;
        _accounts = accounts;
        _projects = projects;
        _platforms = platforms;
        _settings = settings;
        _accounts.DataRefreshed += RefreshGlobalAccountStateAsync;
        _accounts.AddCommand.CanExecuteChanged += (_, _) => AddAccountCommand.NotifyCanExecuteChanged();

        _projects.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectsViewModel.CanManageProjects))
            {
                AddProjectCommand.NotifyCanExecuteChanged();
                CloneProjectCommand.NotifyCanExecuteChanged();
            }
            if (args.PropertyName != nameof(ProjectsViewModel.CanManageGroups)) return;
            OnPropertyChanged(nameof(CanChangeGlobalMode));
            EnableGlobalModeCommand.NotifyCanExecuteChanged();
            SwitchGlobalAccountCommand.NotifyCanExecuteChanged();
            DisableGlobalModeCommand.NotifyCanExecuteChanged();
        };

        _localization.CultureChanged += (_, _) => RefreshLocalization();

        BuildNavigation();
        RefreshLocalization();

        _currentPage = _dashboard;
        // 构造时只设置初始选择；首次读取统一交给 InitializeAsync，避免总览加载两次。
        _selectedNav = NavigationItems[0];
    }

    private void BuildNavigation()
    {
        void Add(string key, ViewModelBase page) =>
            NavigationItems.Add(new NavItem(key, page, NavigationItems.Count + 1));

        Add("Nav.Dashboard", _dashboard);
        Add("Nav.Accounts", _accounts);
        Add("Nav.Platforms", _platforms);
        Add("Nav.Projects", _projects);
    }

    private void RefreshLocalization()
    {
        foreach (var item in NavigationItems)
        {
            item.Refresh(_localization);
        }

        OnPropertyChanged(nameof(GlobalModeStatusText));
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is not null)
        {
            CurrentPage = value.Page;
            _ = LoadPageAsync(value.Page);
        }
    }

    // 多次导航可能复用尚未结束的加载任务。离开页面或关闭窗口后不再打开上一次请求的弹窗。
    partial void OnCurrentPageChanged(ViewModelBase value) => CancelPendingDashboardAction();
    internal void CancelPendingDashboardAction() => _navigationVersion++;

    private bool CanAddAccount() => _accounts.AddCommand.CanExecute(null);
    private bool CanAddProject() => _projects.CanManageProjects;

    // 统计入口只切换页面，保留目标页的搜索条件、分组与未保存的草稿。
    [RelayCommand]
    private void OpenAccounts() => SelectPage(_accounts);

    [RelayCommand]
    private void OpenProjects() => SelectPage(_projects);

    private void SelectPage(ViewModelBase page) =>
        SelectedNav = NavigationItems.First(item => item.Page == page);

    [RelayCommand(CanExecute = nameof(CanAddAccount))]
    private Task AddAccountAsync() => OpenFromDashboardAsync(_accounts, _accounts.AddCommand);

    [RelayCommand(CanExecute = nameof(CanAddProject))]
    private Task AddProjectAsync() => OpenFromDashboardAsync(_projects, _projects.CreateCommand);

    [RelayCommand(CanExecute = nameof(CanAddProject))]
    private Task CloneProjectAsync() => OpenFromDashboardAsync(_projects, _projects.OpenCloneCommand);

    // 总览入口等同于选中侧栏后点击页头按钮。沿用启动的那次导航加载，避免重复读取。
    private async Task OpenFromDashboardAsync(ViewModelBase page, IAsyncRelayCommand command)
    {
        if (CurrentPage != _dashboard || !command.CanExecute(null)) return;
        SelectPage(page);
        var version = _navigationVersion;
        if (!_navigationLoads.TryGetValue(page, out var load) || !await load) return;
        if (CurrentPage != page || version != _navigationVersion) return;
        if (page == _projects && (!_projects.CanManageProjects || _projects.IsCloneEditorOpen)) return;
        if (command.CanExecute(null)) await command.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        SelectedNav = null;
        CurrentPage = _settings;
        await LoadPageAsync(_settings);
    }

    /// <summary>导航切换后即时加载该页面的数据，避免升级或首次进入时看到空列表。</summary>
    private Task<bool> LoadPageAsync(ViewModelBase page)
    {
        if (_navigationLoads.TryGetValue(page, out var pending) && !pending.IsCompleted) return pending;
        // 只合并进行中的导航读取；保存后的显式 LoadAsync 仍保持独立的新鲜读取。
        return _navigationLoads[page] = LoadPageCoreAsync(page);
    }

    private async Task<bool> LoadPageCoreAsync(ViewModelBase page)
    {
        try
        {
            switch (page)
            {
                case DashboardViewModel:
                    await _dashboard.LoadAsync();
                    break;
                case AccountsViewModel:
                    await _accounts.LoadAsync();
                    break;
                case ProjectsViewModel:
                    await _projects.LoadAsync();
                    break;
                case PlatformsViewModel:
                    await _platforms.LoadAsync();
                    break;
                case SettingsViewModel:
                    await _settings.LoadAsync();
                    break;
            }
            return true;
        }
        catch (Exception)
        {
            // 页面加载异常不应让导航失效，也不能再静默显示为空列表。
            GlobalModeFeedback = _localization.GetString("Navigation.LoadFailed");
            return false;
        }
    }

    [RelayCommand]
    private Task LoadGlobalModeAsync() => LoadGlobalModeCoreAsync(null);

    private async Task LoadGlobalModeCoreAsync(IReadOnlyList<Account>? loadedAccounts)
    {
        await _globalModeLoadGate.WaitAsync();
        try
        {
            // 完整读完快照再更新控件，串行读取避免旧请求最后覆盖新账号状态
            var (all, config) = await Task.Run(async () =>
                (loadedAccounts ?? await _accountRepository.GetAllAsync(), await _globalModeService.GetConfigAsync()));
            Accounts = all;
            GlobalModeEnabled = config.Enabled;

            if (config.Enabled && config.GlobalAccountId is Guid id)
            {
                // 下拉框以引用匹配选项，使用本次集合内的账号实例
                var account = Accounts.FirstOrDefault(a => a.Id == id);
                GlobalAccountAlias = account?.DisplayAlias ?? string.Empty;
                SelectedGlobalAccount = account;
            }
            else
            {
                var def = Accounts.FirstOrDefault(a => a.IsDefault && a.Enabled);
                GlobalAccountAlias = def?.DisplayAlias ?? string.Empty;
                SelectedGlobalAccount = def;
            }
            OnPropertyChanged(nameof(GlobalModeStatusText));
        }
        finally { _globalModeLoadGate.Release(); }
    }

    private async Task RefreshGlobalAccountStateAsync(IReadOnlyList<Account> accounts)
    {
        try { await LoadGlobalModeCoreAsync(accounts); }
        catch (Exception) { GlobalModeFeedback = _localization.GetString("Accounts.RefreshFailed"); }
    }

    [RelayCommand(CanExecute = nameof(CanChangeGlobalMode))]
    private Task EnableGlobalModeAsync()
    {
        var id = SelectedGlobalAccount?.Id;
        return RunGlobalModeOperationAsync(() => _globalModeService.EnableAsync(id));
    }

    [RelayCommand(CanExecute = nameof(CanChangeGlobalMode))]
    private Task SwitchGlobalAccountAsync()
    {
        var id = SelectedGlobalAccount?.Id;
        return id.HasValue
            ? RunGlobalModeOperationAsync(() => _globalModeService.SwitchAccountAsync(id.Value))
            : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanChangeGlobalMode))]
    private Task DisableGlobalModeAsync() => RunGlobalModeOperationAsync(() => _globalModeService.DisableAsync());

    private async Task RunGlobalModeOperationAsync(Func<Task<Result>> operation)
    {
        // 全局模式会重应用多个项目的身份，与项目写入互斥，但不阻止导航
        if (!_projects.TryBeginExternalOperation()) return;
        try
        {
            IsApplyingGlobalMode = true;
            GlobalModeFeedback = string.Empty;
            // 服务只操作存储和 Git；进程启动及 SQLite 同步入口不能占用 UI 线程。
            var result = await Task.Run(operation);
            await LoadGlobalModeAsync();
            await _projects.ReloadAfterExternalOperationAsync(Accounts);
            if (!result.IsSuccess)
                GlobalModeFeedback = _localization.Format(result.Error!);
        }
        catch (Exception)
        {
            GlobalModeFeedback = _localization.GetString("GlobalMode.OperationFailed");
        }
        finally
        {
            IsApplyingGlobalMode = false;
            _projects.EndExternalOperation();
        }
    }

    public async Task<bool> InitializeAsync()
    {
        try
        {
            // 启动只恢复已登记的展示信息；仓库配置仅由用户明确操作时写入。
            await LoadGlobalModeAsync();
            await _projects.LoadStoredAsync(Accounts);
            return await LoadPageAsync(_dashboard);
        }
        catch (Exception)
        {
            GlobalModeFeedback = _localization.GetString("Navigation.LoadFailed");
            return false;
        }
    }

    public string GlobalModeStatusText => _localization.GetString(
        IsApplyingGlobalMode ? "GlobalMode.Updating" : GlobalModeEnabled ? "Dashboard.On" : "Dashboard.Off");

    public string GlobalModeToggleText =>
        GlobalModeEnabled
            ? _localization.GetString("GlobalMode.Disable")
            : _localization.GetString("GlobalMode.Enable");

    public bool GlobalModeDisabled => !GlobalModeEnabled;

    public bool HasGlobalModeFeedback => !string.IsNullOrWhiteSpace(GlobalModeFeedback);
}

/// <summary>
/// 导航项。
/// </summary>
public sealed partial class NavItem : ViewModelBase
{
    public string Key { get; }

    public ViewModelBase Page { get; }

    public Geometry Icon => Key switch
    {
        "Nav.Dashboard" => Glyphs.Dashboard,
        "Nav.Accounts" => Glyphs.Account,
        "Nav.Platforms" => Glyphs.Platform,
        "Nav.Projects" => Glyphs.Folder,
        _ => Glyphs.Settings
    };

    public string Shortcut { get; }

    public NavItem(string key, ViewModelBase page, int number)
    {
        Key = key;
        Page = page;
        Shortcut = OperatingSystem.IsMacOS() ? $"⌘{number}" : $"Ctrl+{number}";
    }

    [ObservableProperty]
    private string _label = string.Empty;

    public void Refresh(ILocalizationService localization)
    {
        Label = localization.GetString(Key);
    }
}
