using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Accounts;
using GitBind.Application.Common;
using GitBind.Domain.Accounts;

namespace GitBind.Desktop.ViewModels;

/// <summary>
/// 账号编辑窗口 ViewModel（三块设计）：
/// 1. Git 信息：提交姓名、提交邮箱、别名（默认提交姓名）
/// 2. HTTPS 账密：账号、密码（可选；编辑时凭据留空保留已有凭据）
/// 3. SSH 私钥：上传私钥
/// 认证方式由填写内容自动推断。
/// </summary>
public partial class AccountEditViewModel : ViewModelBase
{
    private readonly AccountService _accountService;
    private readonly PlatformService _platformService;
    private readonly ILocalizationService _localization;
    private readonly FilePickerDelegate _filePicker;
    private readonly AccountIdentitySyncService? _identitySyncService;
    private readonly ProjectsViewModel? _projects;
    private readonly AccountsViewModel? _accountList;

    private Guid? _editingId;
    private (Guid? Id, string Name, string Host) _storedPlatform = (null, string.Empty, string.Empty);
    private (string Private, string Public) _storedKeyPaths = (string.Empty, string.Empty);
    private bool _hasStoredHttpsCredential;

    [ObservableProperty]
    private string _windowTitle = string.Empty;

    // ===== 块 1：Git 信息 =====
    [ObservableProperty]
    private string _gitName = string.Empty;

    [ObservableProperty]
    private string _gitEmail = string.Empty;

    [ObservableProperty]
    private string _alias = string.Empty;

    [ObservableProperty]
    private PlatformOption? _selectedPlatform;

    // ===== 块 2：HTTPS 账密 =====
    [ObservableProperty]
    private string _httpsUsername = string.Empty;

    [ObservableProperty]
    private string _httpsCredential = string.Empty;

    // ===== 块 3：SSH 私钥 =====
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKey))]
    private string _sshPrivateKeyPath = string.Empty;

    [ObservableProperty]
    private string _sshKeyFileName = string.Empty;

    /// <summary>是否已上传私钥（控制"移除"按钮显示）。</summary>
    public bool HasKey => !string.IsNullOrWhiteSpace(SshPrivateKeyPath);

    private string _error = string.Empty;
    public string Error
    {
        get => _error;
        set => SetNotice(ref _error, value);
    }

    public ObservableCollection<PlatformOption> Platforms { get; } = [];

    /// <summary>保存成功后返回 true。</summary>
    public bool Saved { get; private set; }

    /// <summary>本次编辑中已有账号数据持久化，关闭后列表仍应刷新。</summary>
    public bool HasPersistedChanges { get; private set; }
    internal bool HasRefreshedAccountList { get; private set; }

    /// <summary>请求关闭窗口（保存成功时触发）。</summary>
    public event Action? CloseRequested;

    public AccountEditViewModel(
        AccountService accountService,
        PlatformService platformService,
        ILocalizationService localization,
        FilePickerDelegate filePicker,
        AccountIdentitySyncService? identitySyncService = null,
        ProjectsViewModel? projects = null,
        AccountsViewModel? accountList = null)
    {
        _accountService = accountService;
        _platformService = platformService;
        _localization = localization;
        _filePicker = filePicker;
        _identitySyncService = identitySyncService;
        _projects = projects;
        _accountList = accountList;
    }

    /// <summary>加载平台目录（每次打开窗口时调用，仅启用的平台）。</summary>
    public async Task LoadPlatformsAsync()
    {
        var all = await Task.Run(() => _platformService.GetAllAsync());
        Platforms.Clear();
        foreach (var p in all.Where(p => p.Enabled))
        {
            Platforms.Add(new PlatformOption(p.Id, p.Name, p.Host));
        }
    }

    /// <summary>初始化新建。</summary>
    public void InitializeForCreate()
    {
        _editingId = null;
        _storedPlatform = (null, string.Empty, string.Empty);
        _storedKeyPaths = (string.Empty, string.Empty);
        HasPersistedChanges = false;
        HasRefreshedAccountList = false;
        _hasStoredHttpsCredential = false;
        WindowTitle = _localization.GetString("Accounts.Edit.New");
        GitName = string.Empty;
        GitEmail = string.Empty;
        Alias = string.Empty;
        HttpsUsername = string.Empty;
        HttpsCredential = string.Empty;
        SshPrivateKeyPath = string.Empty;
        SshKeyFileName = string.Empty;
        SelectedPlatform = Platforms.Count > 0 ? Platforms[0] : null;
        Error = string.Empty;
        Saved = false;
    }

    /// <summary>初始化编辑。</summary>
    public void InitializeForEdit(Account account)
    {
        _editingId = account.Id;
        _storedPlatform = (account.PlatformId, account.PlatformName, account.Host);
        _storedKeyPaths = (account.SshPrivateKeyPath, account.SshPublicKeyPath);
        HasPersistedChanges = false;
        HasRefreshedAccountList = false;
        // 只保留凭据引用状态，不解密或回填密码；兼容旧版误降级的认证类型。
        _hasStoredHttpsCredential = !string.IsNullOrWhiteSpace(account.HttpsSecretId);
        WindowTitle = _localization.GetString("Accounts.Edit.Title");
        GitName = account.GitName;
        GitEmail = account.GitEmail;
        Alias = account.Alias;
        HttpsUsername = account.HttpsUsername;
        HttpsCredential = string.Empty;
        SshPrivateKeyPath = account.SshPrivateKeyPath;
        SshKeyFileName = string.IsNullOrEmpty(account.SshPrivateKeyPath)
            ? string.Empty
            : Path.GetFileName(account.SshPrivateKeyPath);
        SelectedPlatform = FindPlatform(account.PlatformId, account.PlatformName);
        Error = string.Empty;
        Saved = false;
    }

    /// <summary>上传 SSH 私钥：选择文件并导入到应用 keys 目录。</summary>
    [RelayCommand]
    private async Task UploadKeyAsync()
    {
        var picked = await _filePicker();
        if (string.IsNullOrWhiteSpace(picked))
        {
            return;
        }

        var result = await _accountService.ImportPrivateKeyAsync(picked);
        if (result.IsSuccess)
        {
            SshPrivateKeyPath = result.Value!;
            SshKeyFileName = Path.GetFileName(result.Value!);
            Error = string.Empty;
        }
        else
        {
            Error = _localization.Format(result.Error!);
        }
    }

    /// <summary>经确认后移除当前表单中的已上传私钥。</summary>
    [RelayCommand]
    private async Task ClearKeyAsync()
    {
        var confirmed = await DialogHelper.ConfirmAsync(
            _localization.GetString("Common.Confirm"),
            _localization.GetString("Accounts.ClearKey.Confirm"),
            _localization.GetString("Common.Delete"));
        if (!confirmed)
        {
            return;
        }

        SshPrivateKeyPath = string.Empty;
        SshKeyFileName = string.Empty;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (UploadKeyCommand.IsRunning || ClearKeyCommand.IsRunning) return;
        Saved = false;
        if (_projects is not null && !_projects.TryBeginExternalOperation())
        {
            Error = _localization.GetString("Accounts.OperationBusy");
            return;
        }

        try
        {
            var editedId = _editingId;
            try
            {
                if (!await SaveAccountAsync()) return;
            }
            catch (Exception)
            {
                // 保留输入供重试，避免暴露路径、凭据或加密异常详情。
                Error = _localization.GetString("Accounts.Edit.SaveFailed");
                return;
            }

            // 本次已持久化。即使同步 Git 失败也要回填列表，后续表单校验失败则不重复回填。
            HasRefreshedAccountList = false;
            var synchronized = true;
            if (editedId is Guid accountId && _identitySyncService is not null)
            {
                try
                {
                    var result = await Task.Run(() => _identitySyncService.SyncAsync(accountId));
                    synchronized = result.IsSuccess;
                }
                catch (Exception) { synchronized = false; }
                if (!synchronized) Error = _localization.GetString("Accounts.Edit.IdentitySyncFailed");
            }

            var refreshFailed = false;
            IReadOnlyList<Account>? accounts = null;
            if (_accountList is not null)
            {
                try { accounts = await _accountList.LoadAsync(); HasRefreshedAccountList = true; }
                catch (Exception) { refreshFailed = true; }
            }
            if (_projects is not null)
            {
                try { await _projects.ReloadAfterExternalOperationAsync(accounts); }
                catch (Exception) { refreshFailed = true; }
            }
            if (refreshFailed)
            {
                var refreshError = _localization.GetString("Accounts.RefreshFailed");
                Error = string.IsNullOrWhiteSpace(Error) ? refreshError : Error + " " + refreshError;
                return;
            }
            if (!synchronized) return;
        }
        finally { _projects?.EndExternalOperation(); }

        Saved = true;
        CloseRequested?.Invoke();
    }

    private async Task<bool> SaveAccountAsync()
    {
        Error = string.Empty;

        // 别名默认提交姓名。
        if (string.IsNullOrWhiteSpace(Alias))
        {
            Alias = GitName.Trim();
        }

        // 校验：提交姓名必填。
        if (string.IsNullOrWhiteSpace(GitName))
        {
            Error = _localization.GetString("ACCOUNT_NAME_REQUIRED");
            return false;
        }

        // 编辑时空凭据表示不变更，不能因此丢失已有 HTTPS 能力。
        var hasHttps = !string.IsNullOrWhiteSpace(HttpsUsername)
            && (!string.IsNullOrWhiteSpace(HttpsCredential) || _hasStoredHttpsCredential);
        var hasSsh = !string.IsNullOrWhiteSpace(SshPrivateKeyPath);
        var authType = (hasHttps, hasSsh) switch
        {
            (true, true) => AuthenticationType.Both,
            (true, false) => AuthenticationType.Https,
            (false, true) => AuthenticationType.Ssh,
            _ => AuthenticationType.None,
        };

        // 先在 UI 线程捕获当前表单，后台仅处理存储及凭据加密。
        CreateAccountInput input = _editingId is Guid id ? new UpdateAccountInput { Id = id } : new CreateAccountInput();
        input.GitName = GitName.Trim();
        input.GitEmail = GitEmail.Trim();
        input.HttpsUsername = HttpsUsername.Trim();
        input.Username = input.HttpsUsername.Length == 0 ? input.GitName : input.HttpsUsername;
        input.Alias = Alias.Trim();
        // 停用或删除的平台不在候选项中，编辑其他字段时保留原绑定快照。
        input.PlatformId = SelectedPlatform?.Id ?? _storedPlatform.Id;
        input.PlatformName = SelectedPlatform?.Name ?? _storedPlatform.Name;
        input.Host = SelectedPlatform?.Host ?? _storedPlatform.Host;
        input.AuthenticationType = authType;
        input.SshPrivateKeyPath = SshPrivateKeyPath.Trim();
        if (input.SshPrivateKeyPath == _storedKeyPaths.Private)
            input.SshPublicKeyPath = _storedKeyPaths.Public;
        input.HttpsCredential = HttpsCredential;
        var result = await Task.Run(() => input is UpdateAccountInput update
            ? _accountService.UpdateAsync(update) : _accountService.CreateAsync(input));
        if (!result.IsSuccess)
        {
            Error = _localization.Format(result.Error!);
            return false;
        }

        // 保存后的重试按编辑处理，避免同一表单重复创建账号。
        _editingId = result.Value!.Id;
        _storedPlatform = (result.Value.PlatformId, result.Value.PlatformName, result.Value.Host);
        _storedKeyPaths = (result.Value.SshPrivateKeyPath, result.Value.SshPublicKeyPath);
        _hasStoredHttpsCredential = !string.IsNullOrWhiteSpace(result.Value.HttpsSecretId);
        HasPersistedChanges = true;
        return true;
    }

    // 仅无 ID 的旧数据按名称回退，防止同名新平台接管原账号。
    private PlatformOption? FindPlatform(Guid? platformId, string platformName)
        => platformId is Guid id
            ? Platforms.FirstOrDefault(p => p.Id == id)
            : Platforms.FirstOrDefault(p => p.Name == platformName);
}

/// <summary>平台选项（来自平台目录）。</summary>
public sealed class PlatformOption
{
    public Guid Id { get; }

    public string Name { get; }

    public string Host { get; }

    public PlatformOption(Guid id, string name, string host)
    {
        Id = id;
        Name = name;
        Host = host;
    }

    public override string ToString() => Name;
}
