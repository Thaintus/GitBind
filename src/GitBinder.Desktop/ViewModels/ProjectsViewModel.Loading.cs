using GitBinder.Domain.Accounts;
using GitBinder.Domain.Bindings;
using GitBinder.Domain.Common;
using GitBinder.Domain.Projects;
using GitBinder.Domain.Services;
using GitBinder.Application.Settings;

namespace GitBinder.Desktop.ViewModels;

public partial class ProjectsViewModel
{
    private Task? _navigationLoad;

    // 启动与切换页签只读取登记信息，并共用进行中的读取；实际 Git 配置由手动刷新同步。
    public Task LoadAsync() => _navigationLoad is { IsCompleted: false }
        ? _navigationLoad : _navigationLoad = ReloadProjectsAsync(allowPageOperation: false);

    /// <summary>启动只读取已登记信息，不启动 Git、不自动覆盖仓库配置或外部改动。</summary>
    public Task LoadStoredAsync() => LoadAsync();

    private async Task ReloadProjectsAsync(bool allowPageOperation,
        IReadOnlyDictionary<Guid, DomainError?>? pullErrors = null)
    {
        if (!allowPageOperation && !CanManageProjects) return;
        _pendingLoads++;
        NotifyOperationState();
        await _reloadGate.WaitAsync();
        try
        {
            // SQLite 在后台读取，卡片和列表只在 UI 上下文回填。登记、克隆、拉取服务已处理目标仓库。
            var stored = await Task.Run(async () =>
            {
                var projects = await _repository.GetAllAsync();
                if (_listOrder is not null)
                    projects = await _listOrder.ApplyAsync(ListOrderScope.Projects, projects, project => project.Id);
                var accounts = await _accountRepository.GetAllAsync();
                var identity = _effectiveAccountResolver.CaptureDisplaySnapshot(accounts);
                var snapshots = new ProjectSnapshot[projects.Count];
                if (projects.Count != 0)
                {
                    var bindings = (await _bindingRepository.GetAllAsync()).ToDictionary(binding => binding.ProjectId);
                    for (var i = 0; i < projects.Count; i++)
                    {
                        var project = projects[i];
                        snapshots[i] = CreateProjectSnapshot(project, bindings.GetValueOrDefault(project.Id), identity,
                            pullErrors?.GetValueOrDefault(project.Id));
                    }
                }
                return (Snapshots: snapshots, Accounts: accounts.Where(account => account.Enabled).ToArray());
            });

            var selectedId = SelectedCloneAccount?.Id;
            CloneAccounts = stored.Accounts;
            SelectedCloneAccount = stored.Accounts.FirstOrDefault(a => a.Id == selectedId)
                ?? stored.Accounts.FirstOrDefault(a => a.IsDefault) ?? stored.Accounts.FirstOrDefault();
            // 一次建立 ID 索引，逐项取出。剩下的行才需要重新确认是否已删除。
            var remaining = Items.ToDictionary(item => item.Project.Id);
            var ordered = new List<ProjectItemViewModel>(stored.Snapshots.Length);
            foreach (var snapshot in stored.Snapshots)
            {
                remaining.Remove(snapshot.Id, out var item);
                using var reservation = TryReserveProject(snapshot.Id, item, showBusy: false);
                if (reservation is not null) item = ApplyProjectSnapshot(snapshot, stored.Accounts, item);
                if (item is not null) ordered.Add(item);
            }
            foreach (var item in remaining.Values)
            {
                using var reservation = TryReserveProject(item.Project.Id, item, showBusy: false);
                if (reservation is null || await Task.Run(() => _repository.GetByIdAsync(item.Project.Id)) is not null)
                    ordered.Add(item);
                else
                    RemoveProjectItem(item);
            }
            ListOrdering.Synchronize(Items, ordered);
            HasItems = Items.Count > 0;
            await ReloadGroupsCoreAsync();
        }
        finally
        {
            _reloadGate.Release();
            _pendingLoads--;
            NotifyOperationState();
        }
    }

    private void RemoveProjectItem(ProjectItemViewModel item)
    {
        Items.Remove(item);
        item.Dispose();
        if (ReferenceEquals(SelectedItem, item)) SelectedItem = null;
    }

    // 拉取服务已读过目标仓库。只把元数据错误带回卡片，不把网络或认证失败误报为缓存过期。
    private static bool IsMetadataError(DomainError? error) => error?.Code is
        "PULL_METADATA_FAILED" or "PROJECT_METADATA_READ_FAILED" or "PROJECT_REPOSITORY_NOT_FOUND"
        or "PROJECT_DIRECTORY_NOT_FOUND" or "PROJECT_ALREADY_EXISTS" or "PROJECT_REMOTE_CREDENTIAL_FORBIDDEN";

    private async Task<ProjectSnapshot> ReadProjectSnapshotAsync(Guid projectId,
        EffectiveAccountResolver.DisplaySnapshot identity, bool refreshMetadata, DomainError? pullError)
    {
        var refresh = refreshMetadata ? await _projectService.RefreshMetadataAsync(projectId) : null;
        var project = refresh?.Value ?? await _repository.GetByIdAsync(projectId);
        if (project is null) return new(projectId, null, null, null, null, EffectiveReason.Default);
        var binding = await _bindingRepository.GetByProjectIdAsync(projectId);
        return CreateProjectSnapshot(project, binding, identity, refresh?.Error ?? pullError);
    }

    private static ProjectSnapshot CreateProjectSnapshot(Project project, Binding? binding,
        EffectiveAccountResolver.DisplaySnapshot identity, DomainError? metadataError = null)
    {
        var effective = identity.Resolve(binding?.AccountId);
        return new(project.Id, project, binding, identity.GetBoundAccount(binding?.AccountId),
            project.IsLocalDirectory ? null : effective.Account, effective.Reason, metadataError);
    }

    private ProjectItemViewModel? ApplyProjectSnapshot(ProjectSnapshot snapshot, IReadOnlyList<Account> selectableAccounts,
        ProjectItemViewModel? item)
    {
        if (snapshot.Project is not { } project)
        {
            if (item is not null) RemoveProjectItem(item);
            return null;
        }
        var warning = snapshot.MetadataError is { } error
            ? _localization.GetString(error.Code, error.Arguments) + " " + _localization.GetString("Projects.CachedMetadata")
            : project.IsLocalDirectory ? _localization.GetString("Projects.LocalDirectoryHint")
                : string.IsNullOrWhiteSpace(project.OriginUrl) ? _localization.GetString("Projects.NoOrigin") : string.Empty;
        if (item is null)
        {
            item = new ProjectItemViewModel(project, snapshot.Binding, snapshot.BoundAccount,
                snapshot.EffectiveAccount, snapshot.EffectiveReason, selectableAccounts, _localization);
            item.MetadataWarning = warning;
            item.MetadataReadFailed = snapshot.MetadataError is not null;
            item.IsPageOperationBusy = !CanManageProjects;
            Items.Add(item);
        }
        else
        {
            item.IsPageOperationBusy = !CanManageProjects;
            item.ApplySnapshot(project, snapshot.Binding, snapshot.BoundAccount,
                snapshot.EffectiveAccount, snapshot.EffectiveReason, selectableAccounts, warning, snapshot.MetadataError is not null);
        }
        return item;
    }

    private readonly record struct ProjectSnapshot(Guid Id, Project? Project, Binding? Binding, Account? BoundAccount,
        Account? EffectiveAccount, EffectiveReason EffectiveReason, DomainError? MetadataError = null);
}
