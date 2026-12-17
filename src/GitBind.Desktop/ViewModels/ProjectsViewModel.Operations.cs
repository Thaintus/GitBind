using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Domain.Accounts;
using GitBind.Domain.Bindings;
using GitBind.Domain.Common;
using GitBind.Domain.Projects;
using GitBind.Domain.Services;

namespace GitBind.Desktop.ViewModels;

public partial class ProjectsViewModel
{
    private readonly object _projectOperationSync = new();
    // null 只占用项目 ID，整页回填不为每一行分配可取消的操作对象。
    private readonly Dictionary<Guid, ProjectOperation?> _projectOperations = [];
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private int _pendingLoads;
    private bool _lastPageOperationBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProjects))]
    private bool _isProjectRegistrationBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProjects))]
    [NotifyPropertyChangedFor(nameof(HasPageProgress))]
    private bool _isExternalOperationBusy;

    public bool HasProjectOperations
    {
        get { lock (_projectOperationSync) return _projectOperations.Count > 0; }
    }

    public bool CanPullGroup => CanManageProjects && !HasProjectOperations && _pendingLoads == 0;
    public bool CanManageGroups => CanPullGroup;

    public bool TryBeginExternalOperation()
    {
        lock (_projectOperationSync)
        {
            if (!CanManageGroups) return false;
            IsExternalOperationBusy = true;
            return true;
        }
    }

    public void EndExternalOperation() => IsExternalOperationBusy = false;

    public Task ReloadAfterExternalOperationAsync(IReadOnlyList<Account>? loadedAccounts = null) => IsExternalOperationBusy
        ? ReloadProjectsAsync(allowPageOperation: true, loadedAccounts: loadedAccounts) : Task.CompletedTask;

    private ProjectOperation? TryBeginProjectOperation(ProjectItemViewModel? item)
    {
        ProjectOperation operation;
        lock (_projectOperationSync)
        {
            if (item is null || !CanManageProjects || !item.CanManageProject || !Items.Contains(item)) return null;
            var id = item.Project.Id;
            if (_projectOperations.ContainsKey(id)) return null;
            operation = new ProjectOperation(this, id, item);
            _projectOperations.Add(id, operation);
        }
        item.IsBusy = true;
        NotifyOperationState();
        return operation;
    }

    private bool TryReserveForLoad(Guid id)
    {
        lock (_projectOperationSync) return _projectOperations.TryAdd(id, null);
    }

    private void ReleaseProject(Guid id)
    {
        lock (_projectOperationSync) _projectOperations.Remove(id);
    }

    private void NotifyOperationState()
    {
        OnPropertyChanged(nameof(HasProjectOperations));
        OnPropertyChanged(nameof(HasPendingOperations));
        OnPropertyChanged(nameof(CanPullGroup));
        OnPropertyChanged(nameof(CanManageGroups));
        var pageOperationBusy = !CanManageProjects;
        if (_lastPageOperationBusy != pageOperationBusy)
        {
            _lastPageOperationBusy = pageOperationBusy;
            foreach (var item in Items) item.IsPageOperationBusy = pageOperationBusy;
        }
    }

    partial void OnIsCloneBusyChanged(bool value) => NotifyOperationState();
    partial void OnIsTransferBusyChanged(bool value) => NotifyOperationState();
    partial void OnIsGroupBusyChanged(bool value) => NotifyOperationState();
    partial void OnIsBindingBusyChanged(bool value) => NotifyOperationState();
    partial void OnIsProjectRegistrationBusyChanged(bool value) => NotifyOperationState();
    partial void OnIsExternalOperationBusyChanged(bool value) => NotifyOperationState();

    [RelayCommand]
    private void CancelProjectOperation(ProjectItemViewModel? item)
    {
        if (item is null) return;
        lock (_projectOperationSync)
        {
            if (_projectOperations.TryGetValue(item.Project.Id, out var operation))
                operation?.Cancel();
        }
    }

    private async Task RefreshProjectAsync(Guid projectId, bool refreshMetadata = true, DomainError? metadataError = null)
    {
        // 调用方已独占目标项目。慢速的 Git 读取不能阻塞其他项目或整页登记数据加载。
        var refresh = refreshMetadata ? await Task.Run(() => _projectService.RefreshMetadataAsync(projectId)) : null;
        await _reloadGate.WaitAsync();
        try
        {
            var choices = CloneAccounts;
            var result = await Task.Run(async () =>
            {
                var accounts = await _accountRepository.GetAllAsync();
                var identity = _effectiveAccountResolver.CaptureSnapshot(accounts);
                var snapshot = await ReadProjectSnapshotAsync(projectId, identity, refresh?.Value, refresh?.Error ?? metadataError);
                // 下拉框只展示别名并按 ID 选择。避免逐个刷新后每张卡片各保留一整套账号实体。
                var enabled = accounts.Where(account => account.Enabled);
                if (!enabled.Select(ChoiceKey).SequenceEqual(choices.Select(ChoiceKey)))
                    return (Snapshot: snapshot, Accounts: (IReadOnlyList<Account>)enabled.ToArray());
                if (snapshot.BoundAccount is { Enabled: true } bound)
                    snapshot = snapshot with { BoundAccount = choices.First(account => account.Id == bound.Id) };
                return (Snapshot: snapshot, Accounts: choices);
            });
            var existing = Items.FirstOrDefault(item => item.Project.Id == projectId);
            var updated = ApplyProjectSnapshot(result.Snapshot, result.Accounts, existing);
            HasItems = Items.Count > 0;
            // 修改地址、绑定或拉取不会改变分组。项目增删和显式分组操作才需要重新计数。
            if (existing is null || updated is null) await ReloadGroupsCoreAsync();
            else if (HasSearchText) ApplyFilter();
        }
        finally { _reloadGate.Release(); }

        static (Guid, string, DateTimeOffset, bool, bool) ChoiceKey(Account account)
            => (account.Id, account.DisplayAlias, account.UpdatedAt, account.Enabled, account.IsDefault);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshConfigurationAsync(ProjectItemViewModel? item)
    {
        using var operation = TryBeginProjectOperation(item);
        if (operation is null || item is null) return;
        item.OperationProgress = _localization.GetString("Projects.RefreshConfigurationRunning");
        var synchronized = false;
        try
        {
            var projectId = item.Project.Id;
            var (metadataError, bindingError) = await Task.Run(() => SynchronizeConfigurationAsync(projectId));
            synchronized = metadataError is null && bindingError is null;
            // 即使账号未匹配也要显示已保存的元数据。完成匹配后再回填，避免短暂显示旧绑定。
            await RefreshProjectAsync(projectId, refreshMetadata: false, metadataError: metadataError);
            if (!Items.Contains(item)) return;
            if (metadataError is not null) Feedback = _localization.GetString("PROJECT_CONFIGURATION_READ_FAILED");
            else if (bindingError is not null) Feedback = _localization.Format(bindingError);
        }
        catch (Exception) { Feedback = _localization.GetString(synchronized
            ? "BINDING_REFRESH_RELOAD_FAILED" : "PROJECT_CONFIGURATION_READ_FAILED"); }
    }

    private async Task<(DomainError? MetadataError, DomainError? BindingError)> SynchronizeConfigurationAsync(Guid projectId)
    {
        var metadata = await _projectService.RefreshMetadataAsync(projectId);
        if (!metadata.IsSuccess) return (metadata.Error, null);
        var identity = await _projectService.ReadCurrentIdentityAsync(projectId);
        if (!identity.IsSuccess) return (null, identity.Error);
        var synced = await _bindingService.SynchronizeRecordedBindingAsync(projectId, identity.Value!);
        return (null, synced.Error);
    }

    private sealed class ProjectOperation(ProjectsViewModel owner, Guid projectId, ProjectItemViewModel item) : IDisposable
    {
        private CancellationTokenSource? _cancellation;
        private bool _disposed;

        public CancellationToken EnableCancellation()
        {
            _cancellation = new CancellationTokenSource();
            item.CanCancelOperation = true;
            return _cancellation.Token;
        }

        public void Cancel()
        {
            _cancellation?.Cancel();
            item.CanCancelOperation = false;
        }

        public void FinishCancellation()
        {
            item.CanCancelOperation = false;
            _cancellation?.Dispose();
            _cancellation = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            FinishCancellation();
            owner.ReleaseProject(projectId);
            item.OperationProgress = string.Empty;
            item.IsBusy = false;
            owner.NotifyOperationState();
        }
    }
}

public partial class ProjectItemViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProject))]
    [NotifyPropertyChangedFor(nameof(CanBindAccount))]
    [NotifyPropertyChangedFor(nameof(CanTest))]
    [NotifyPropertyChangedFor(nameof(CanPull))]
    [NotifyPropertyChangedFor(nameof(CanUnbind))]
    [NotifyPropertyChangedFor(nameof(CanAssignGroup))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProject))]
    [NotifyPropertyChangedFor(nameof(CanBindAccount))]
    [NotifyPropertyChangedFor(nameof(CanTest))]
    [NotifyPropertyChangedFor(nameof(CanPull))]
    [NotifyPropertyChangedFor(nameof(CanUnbind))]
    [NotifyPropertyChangedFor(nameof(CanAssignGroup))]
    private bool _isPageOperationBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOperationProgress))]
    private string _operationProgress = string.Empty;

    [ObservableProperty] private bool _canCancelOperation;

    public bool CanManageProject => !IsBusy && !IsPageOperationBusy
        && !IsPathSaving && !IsSwitchingBinding && !IsAssigningGroup;
    public bool CanUnbind => CanManageProject && HasBinding;
    public bool CanAssignGroup => CanManageProject && !IsAssigningGroup;
    public bool HasOperationProgress => !string.IsNullOrWhiteSpace(OperationProgress);
    public bool IsRestoringSelection { get; private set; }
    internal Account? PendingBindingAccount { get; set; }

    internal void RestorePendingBindingSelection()
    {
        var wasRestoring = IsRestoringSelection;
        IsRestoringSelection = true;
        try
        {
            var requested = PendingBindingAccount ?? BoundAccount;
            SelectedBindingAccount = AvailableAccounts.FirstOrDefault(account => account.Id == requested?.Id);
            OnPropertyChanged(nameof(SelectedBindingAccount));
        }
        finally { IsRestoringSelection = wasRestoring; }
    }

    partial void OnIsPathSavingChanged(bool value) => NotifyRowAvailability();
    partial void OnIsSwitchingBindingChanged(bool value) => NotifyRowAvailability();

    private void NotifyRowAvailability()
    {
        OnPropertyChanged(nameof(CanManageProject));
        OnPropertyChanged(nameof(CanBindAccount));
        OnPropertyChanged(nameof(CanTest));
        OnPropertyChanged(nameof(CanPull));
        OnPropertyChanged(nameof(CanUnbind));
        OnPropertyChanged(nameof(CanAssignGroup));
    }

    internal void ApplySnapshot(Project project, Binding? binding, Account? boundAccount,
        Account? effectiveAccount, EffectiveReason effectiveReason, IReadOnlyList<Account> accounts,
        string metadataWarning, bool metadataReadFailed)
    {
        // 存储层通常返回新实体。只在展示字段有变化时重刷整行，原地修改的实体保守重刷。
        var displayChanged = ReferenceEquals(Project, project) || Project.Name != project.Name
            || Project.RepositoryPath != project.RepositoryPath || Project.OriginUrl != project.OriginUrl
            || Project.RemoteHost != project.RemoteHost || Project.RemoteProtocol != project.RemoteProtocol
            || Project.IsLocalDirectory != project.IsLocalDirectory || Binding?.AccountId != binding?.AccountId
            || BoundAccount?.DisplayAlias != boundAccount?.DisplayAlias
            || EffectiveAccount?.Id != effectiveAccount?.Id || EffectiveAccount?.DisplayAlias != effectiveAccount?.DisplayAlias
            || EffectiveReason != effectiveReason || MetadataWarning != metadataWarning || MetadataReadFailed != metadataReadFailed;
        IsRestoringSelection = true;
        try
        {
            Project = project;
            Binding = binding;
            BoundAccount = boundAccount;
            EffectiveAccount = project.IsLocalDirectory ? null : effectiveAccount;
            EffectiveReason = effectiveReason;
            AvailableAccounts = IncludeBoundAccount(accounts, boundAccount);
            // 先让控件切换 ItemsSource，再设置属于新列表的账号实例。
            // 否则 SelectedItem 指向新实例时旧列表仍在使用，会清空选择。
            OnPropertyChanged(nameof(AvailableAccounts));
            MetadataWarning = metadataWarning;
            MetadataReadFailed = metadataReadFailed;
            if (ReferenceEquals(SelectedBindingAccount, boundAccount))
                OnPropertyChanged(nameof(SelectedBindingAccount));
            else
                SelectedBindingAccount = boundAccount;
            if (displayChanged) OnPropertyChanged(string.Empty);
        }
        finally { IsRestoringSelection = false; }
    }
}
