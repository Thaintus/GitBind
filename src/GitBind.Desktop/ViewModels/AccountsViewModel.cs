using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Accounts;
using GitBind.Application.Common;
using GitBind.Application.Settings;
using GitBind.Desktop.Views;
using GitBind.Domain.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace GitBind.Desktop.ViewModels;

/// <summary>
/// 账号页 ViewModel。
/// </summary>
public partial class AccountsViewModel : ViewModelBase, IListSearch
{
    private readonly IAccountRepository _repository;
    private readonly AccountService _accountService;
    private readonly ILocalizationService _localization;
    private readonly IServiceProvider _services;
    private readonly ProjectsViewModel? _projects;
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    public event Func<IReadOnlyList<Account>, Task>? DataRefreshed;

    public ObservableCollection<AccountItemViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatches))]
    private bool _hasItems;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatches))]
    [NotifyPropertyChangedFor(nameof(VisibleCountLabel))]
    private ObservableCollection<AccountItemViewModel> _filteredItems = [];

    public string VisibleCountLabel => _localization.GetString("Accounts.VisibleCount", FilteredItems.Count, Items.Count);

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    public bool HasNoMatches => HasItems && FilteredItems.Count == 0;

    [ObservableProperty]
    private AccountItemViewModel? _selectedItem;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand))]
    private bool _isAccountBusy;

    private string _feedback = string.Empty;
    public string Feedback
    {
        get => _feedback;
        set => SetNotice(ref _feedback, value);
    }

    public AccountsViewModel(
        IAccountRepository repository,
        AccountService accountService,
        ILocalizationService localization,
        IServiceProvider services,
        ProjectsViewModel? projects = null,
        ListOrderService? listOrder = null)
    {
        _repository = repository;
        _accountService = accountService;
        _localization = localization;
        _services = services;
        _projects = projects;
        _listOrder = listOrder;
        _localization.CultureChanged += (_, _) => OnPropertyChanged(nameof(VisibleCountLabel));
    }

    public async Task<IReadOnlyList<Account>> LoadAsync()
    {
        await _loadGate.WaitAsync();
        try
        {
            var (allAccounts, accounts) = await Task.Run(async () =>
            {
                var all = await _repository.GetAllAsync();
                var ordered = _listOrder is null ? all
                    : await _listOrder.ApplyAsync(ListOrderScope.Accounts, all, account => account.Id);
                return (all, ordered);
            });
            ListOrdering.RefreshRows(Items, accounts, item => item.Account.Id, account => account.Id,
                (item, account) => item.ApplySnapshot(account), account => new AccountItemViewModel(account, _localization));
            HasItems = Items.Count > 0;
            ApplyFilter();

            // 全局账号选择器沿用仓储原顺序，账号列表拖动顺序仅在本页生效。
            if (DataRefreshed is { } refreshed)
                foreach (Func<IReadOnlyList<Account>, Task> handler in refreshed.GetInvocationList())
                    await handler(allAccounts);
            return allAccounts;
        }
        finally { _loadGate.Release(); }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    private void ApplyFilter()
    {
        // 保留完整集合与条目引用，输入仅影响展示，不重新读取账号或访问凭据。
        var query = SearchText?.Trim();
        ListOrdering.Synchronize(FilteredItems, string.IsNullOrEmpty(query) ? Items :
            Items.Where(item => ListSearch.Matches(query, item.DisplayAlias, item.Account.GitName,
                item.EmailText, item.PlatformText, item.HostText)).ToList());
        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(VisibleCountLabel));
    }

    private bool CanOpenEditor() => !IsAccountBusy;

    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private Task AddAsync() => OpenEditorAsync(null);

    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private Task EditAsync(AccountItemViewModel? item)
        => item is null ? Task.CompletedTask : OpenEditorAsync(item.Account);

    private async Task OpenEditorAsync(Account? account)
    {
        if (!CanOpenEditor()) return;
        IsAccountBusy = true;
        Feedback = string.Empty;
        try
        {
            var editor = _services.GetRequiredService<AccountEditViewModel>();
            await editor.LoadPlatformsAsync();
            if (account is null)
            {
                editor.InitializeForCreate();
            }
            else
            {
                editor.InitializeForEdit(account);
            }

            var result = await DialogHelper.ShowDialogAsync<bool>(new AccountEditWindow(editor));
            if ((result is true || editor.HasPersistedChanges) && !editor.HasRefreshedAccountList)
            {
                await LoadAsync();
            }
        }
        catch (Exception)
        {
            // 编辑器打开失败时留在列表页提示，避免 AsyncRelayCommand 未处理异常直接终止桌面程序。
            Feedback = _localization.GetString("Accounts.Edit.OpenFailed");
        }
        finally { IsAccountBusy = false; }
    }

    [RelayCommand]
    private async Task SetDefaultAsync(AccountItemViewModel? item)
    {
        if (item is null || !TryBeginAccountOperation()) return;
        try
        {
            Feedback = string.Empty;
            var id = item.Account.Id;
            var result = await Task.Run(() => _accountService.SetDefaultAsync(id));
            if (!result.IsSuccess) Feedback = _localization.GetString(result.Error!.Code);
        }
        catch (Exception) { Feedback = _localization.GetString("Accounts.OperationFailed"); }
        finally { await CompleteAccountOperationAsync(refresh: true); }
    }

    [RelayCommand]
    private async Task DeleteAsync(AccountItemViewModel? item)
    {
        if (item is null || !TryBeginAccountOperation()) return;
        var refresh = false;
        try
        {
            Feedback = string.Empty;
            var confirmed = await DialogHelper.ConfirmAsync(
                _localization.GetString("Common.Confirm"),
                _localization.GetString("Accounts.Delete.Confirm", item.DisplayAlias),
                _localization.GetString("Common.Delete"));
            if (!confirmed) return;
            refresh = true;
            var id = item.Account.Id;
            var result = await Task.Run(() => _accountService.DeleteAsync(id));
            if (!result.IsSuccess)
                Feedback = _localization.Format(result.Error!);
        }
        catch (Exception) { Feedback = _localization.GetString("Accounts.OperationFailed"); }
        finally { await CompleteAccountOperationAsync(refresh); }
    }

    private bool TryBeginAccountOperation()
    {
        if (IsAccountBusy) return false;
        if (_projects is not null && !_projects.TryBeginExternalOperation())
        {
            Feedback = _localization.GetString("Accounts.OperationBusy");
            return false;
        }
        IsAccountBusy = true;
        return true;
    }

    private async Task CompleteAccountOperationAsync(bool refresh)
    {
        try
        {
            if (!refresh) return;
            var refreshFailed = false;
            IReadOnlyList<Account>? accounts = null;
            try { accounts = await LoadAsync(); }
            catch (Exception) { refreshFailed = true; }
            if (_projects is not null)
            {
                try { await _projects.ReloadAfterExternalOperationAsync(accounts); }
                catch (Exception) { refreshFailed = true; }
            }
            if (refreshFailed)
            {
                var refreshError = _localization.GetString("Accounts.RefreshFailed");
                Feedback = string.IsNullOrWhiteSpace(Feedback) ? refreshError : Feedback + " " + refreshError;
            }
        }
        finally
        {
            _projects?.EndExternalOperation();
            IsAccountBusy = false;
        }
    }
}

/// <summary>
/// 账号列表项 ViewModel。
/// </summary>
public partial class AccountItemViewModel : ViewModelBase
{
    private (string Alias, string Platform, string Host, string Email, bool Default, bool Enabled) _display;

    public Account Account { get; private set; }

    public AccountItemViewModel(Account account, ILocalizationService localization)
    {
        Account = account;
        _display = CaptureDisplay(account);
        // 当前字段来自账号本身，不随 UI 语言变化，不订阅全局语言事件。
    }

    public string DisplayAlias => _display.Alias;

    // 按完整字素取首字符，避免把组合字符或代理对截断。
    public string Initial => string.IsNullOrWhiteSpace(DisplayAlias)
        ? "?"
        : System.Globalization.StringInfo.GetNextTextElement(DisplayAlias.TrimStart()).ToUpperInvariant();

    public string PlatformText => _display.Platform;

    public string HostText => _display.Host;

    public string EmailText => _display.Email;

    public bool IsDefault => _display.Default;

    public bool Enabled => _display.Enabled;

    public void ApplySnapshot(Account account)
    {
        var old = _display;
        var replaced = !ReferenceEquals(Account, account);
        Account = account;
        _display = CaptureDisplay(account);
        if (replaced) OnPropertyChanged(nameof(Account));
        if (old.Alias != _display.Alias)
        {
            OnPropertyChanged(nameof(DisplayAlias));
            OnPropertyChanged(nameof(Initial));
        }
        if (old.Platform != _display.Platform) OnPropertyChanged(nameof(PlatformText));
        if (old.Host != _display.Host) OnPropertyChanged(nameof(HostText));
        if (old.Email != _display.Email) OnPropertyChanged(nameof(EmailText));
        if (old.Default != _display.Default) OnPropertyChanged(nameof(IsDefault));
        if (old.Enabled != _display.Enabled) OnPropertyChanged(nameof(Enabled));
    }

    private static (string Alias, string Platform, string Host, string Email, bool Default, bool Enabled)
        CaptureDisplay(Account account) =>
        (account.DisplayAlias, account.PlatformName, account.Host, account.GitEmail, account.IsDefault, account.Enabled);
}
