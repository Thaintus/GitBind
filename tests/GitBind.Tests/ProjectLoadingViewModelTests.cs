using System.Globalization;
using System.Threading.Channels;
using GitBind.Application.Bindings;
using GitBind.Application.Common;
using GitBind.Application.Git;
using GitBind.Application.Projects;
using GitBind.Desktop.ViewModels;
using GitBind.Domain.Accounts;
using GitBind.Domain.Bindings;
using GitBind.Domain.Common;
using GitBind.Domain.Projects;
using GitBind.Domain.Services;
using GitBind.Tests.Fakes;

namespace GitBind.Tests;

/// <summary>加载回归仅使用内存仓储和受控 Git 端口，不创建窗口、文件、进程或网络连接。</summary>
public sealed class ProjectLoadingViewModelTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Reload_UpdatesAccountChoicesBeforeRestoringSelectedAccount()
    {
        var f = await Fixture.CreateAsync(projectCount: 1);
        await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
        var item = Assert.Single(f.ViewModel.Items);
        var sourceUpdated = false;
        item.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(ProjectItemViewModel.AvailableAccounts)) return;
            sourceUpdated = true;
            // 模拟控件更换 ItemsSource 时清空 SelectedItem 的反馈。
            item.SelectedBindingAccount = null;
        };
        await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
        Assert.True(sourceUpdated);
        Assert.NotNull(item.SelectedBindingAccount);
        Assert.Equal(item.Binding!.AccountId, item.SelectedBindingAccount.Id);
        Assert.Contains(item.AvailableAccounts, account => ReferenceEquals(account, item.SelectedBindingAccount));
        Assert.False(item.IsRestoringSelection);
        Assert.Equal(0, f.Git.ValidationCount);
    }

    [Fact]
    public async Task Reload_EquivalentDatabaseRecordUpdatesModelWithoutInvalidatingTheEntireCard()
    {
        var f = await Fixture.CreateAsync(projectCount: 1);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var item = Assert.Single(f.ViewModel.Items);
        var original = item.Project;
        var replacement = new Project
        {
            Id = original.Id, Name = original.Name, RepositoryPath = original.RepositoryPath,
            CanonicalPath = original.CanonicalPath, GitDir = original.GitDir, CurrentBranch = original.CurrentBranch,
            OriginUrl = original.OriginUrl, RemoteHost = original.RemoteHost, RemoteProtocol = original.RemoteProtocol,
        };
        await f.Projects.UpdateAsync(replacement);
        var fullNotifications = 0;
        item.PropertyChanged += (_, args) =>
        {
            if (string.IsNullOrEmpty(args.PropertyName)) fullNotifications++;
        };

        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        Assert.Same(item, Assert.Single(f.ViewModel.Items));
        Assert.Same(replacement, item.Project);
        Assert.Equal(0, fullNotifications);
        Assert.Same(item.BoundAccount, item.SelectedBindingAccount);
    }

    [Fact]
    public async Task Reload_DisabledBoundAccountStillAppearsInChoicesAndRemainsSelected()
    {
        var f = await Fixture.CreateAsync(projectCount: 1, accountEnabled: false);
        await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
        var item = Assert.Single(f.ViewModel.Items);
        Assert.NotNull(item.BoundAccount);
        Assert.False(item.BoundAccount.Enabled);
        Assert.Same(item.BoundAccount, item.SelectedBindingAccount);
        Assert.Contains(item.BoundAccount, item.AvailableAccounts);
        Assert.Empty(f.ViewModel.CloneAccounts);
        await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
        Assert.Equal(item.Binding!.AccountId, item.SelectedBindingAccount!.Id);
        Assert.Equal(0, f.Git.ValidationCount);
    }

    [Fact]
    public async Task ExternalIdentityRefresh_ReadsCacheWithoutWaitingForGitAndKeepsRowInstance()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        f.Git.BlockValidation();
        Assert.True(f.ViewModel.TryBeginExternalOperation());
        try
        {
            await f.ViewModel.ReloadAfterExternalOperationAsync().WaitAsync(Timeout);
            var rows = f.ViewModel.Items.ToArray();
            Assert.Equal(2, f.ViewModel.FilteredItems.Count);
            Assert.Equal(0, f.Git.ValidationCount);
            Assert.True(f.ViewModel.IsExternalOperationBusy);
            await f.ViewModel.ReloadAfterExternalOperationAsync().WaitAsync(Timeout);
            Assert.Same(rows[0], f.ViewModel.Items[0]);
            Assert.Same(rows[1], f.ViewModel.Items[1]);
            Assert.Equal(0, f.Git.ValidationCount);
            Assert.False(f.ViewModel.HasProjectOperations);
        }
        finally
        {
            f.Git.ReleaseValidation();
            f.ViewModel.EndExternalOperation();
        }
        Assert.False(f.ViewModel.HasPendingOperations);
        Assert.True(f.ViewModel.CanManageProjects);
    }

    [Fact]
    public async Task Load_ReadsStoredProjectsWithoutStartingGit()
    {
        var f = await Fixture.CreateAsync(projectCount: 1);
        f.Git.BlockValidation();
        try
        {
            await f.ViewModel.LoadAsync().WaitAsync(Timeout);
            var item = Assert.Single(f.ViewModel.FilteredItems);
            Assert.Equal(Fixture.Origin, item.OriginUrlDisplay);
            Assert.Equal("project-0", item.Name);
            Assert.True(f.ViewModel.HasItems);
            Assert.Equal(0, f.Git.ValidationCount);
            Assert.False(item.IsBusy);
            Assert.False(f.ViewModel.HasPendingOperations);
        }
        finally { f.Git.ReleaseValidation(); }
    }

    [Fact]
    public async Task Load_StartupAndRepeatedNavigationShareRunningStorageRead()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        f.Projects.BlockListRead();
        var first = f.ViewModel.LoadStoredAsync();
        try
        {
            await f.Projects.ListReadEntered.Task.WaitAsync(Timeout);
            for (var i = 0; i < 5; i++) Assert.Same(first, f.ViewModel.LoadAsync());
            Assert.Same(first, f.ViewModel.LoadStoredAsync());
            Assert.Equal(1, f.Projects.ListReadCount);
            Assert.Equal(0, f.Git.ValidationCount);
        }
        finally
        {
            f.Projects.ReleaseListRead();
            await first.WaitAsync(Timeout);
        }

        Assert.Equal(0, f.Git.ValidationCount);
        Assert.Equal(1, f.Projects.ListReadCount);
    }

    [Fact]
    public async Task Load_RepeatedCachePopulationNeverTogglesCardBusyState()
    {
        var f = await Fixture.CreateAsync(projectCount: 18);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var busyChanges = 0;
        var pageChanges = 0;
        var choices = f.ViewModel.Items[0].GroupChoices;
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectsViewModel.CanManageGroups)) pageChanges++;
        };
        foreach (var item in f.ViewModel.Items)
        {
            item.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ProjectItemViewModel.IsBusy)) busyChanges++;
            };
        }
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
        Assert.Equal(18, f.ViewModel.FilteredItems.Count);
        Assert.Equal(0, busyChanges);
        Assert.Equal(4, pageChanges); // 每次整页读取只在开始和结束时通知。
        Assert.All(f.ViewModel.Items, item => Assert.Same(choices, item.GroupChoices));
        Assert.Equal(0, f.Git.ValidationCount);
        Assert.False(f.ViewModel.HasPendingOperations);
        Assert.All(f.ViewModel.Items, item => Assert.True(item.CanManageProject));
    }

    [Fact]
    public async Task Clone_InvalidInputReloadsSavedRowsWithoutProbingOtherRepositories()
    {
        var f = await Fixture.CreateAsync(projectCount: 18);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        Assert.NotNull(f.ViewModel.SelectedCloneAccount);
        await f.ViewModel.CloneCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.NotEmpty(f.ViewModel.CloneFeedback);
        Assert.Equal(18, f.ViewModel.Items.Count);
        Assert.Equal(0, f.Git.ValidationCount);
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    [Fact]
    public async Task Load_AfterCompletionRetainsRecordedMetadataFilteredItemsAndDrafts()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        f.ViewModel.SearchText = "project-0";
        var item = Assert.Single(f.ViewModel.FilteredItems);
        var filtered = f.ViewModel.FilteredItems;
        f.ViewModel.StartEditRemoteCommand.Execute(item);
        f.ViewModel.StartEditPathCommand.Execute(item);
        const string remoteDraft = "https://example.org/team/unsaved.git";
        var pathDraft = Path.Combine(item.PathText, "unsaved");
        item.EditingOriginUrl = remoteDraft;
        item.EditingPath = pathDraft;
        const string newOrigin = "https://example.org/team/changed.git";
        f.Git.Origin = newOrigin;

        await f.ViewModel.LoadAsync().WaitAsync(Timeout);

        Assert.Equal(0, f.Git.ValidationCount);
        Assert.Equal(2, f.Projects.ListReadCount);
        Assert.Same(filtered, f.ViewModel.FilteredItems);
        Assert.Same(item, Assert.Single(f.ViewModel.FilteredItems));
        Assert.Equal(Fixture.Origin, item.OriginUrlDisplay);
        Assert.True(item.IsRemoteEditorOpen);
        Assert.True(item.IsPathEditorOpen);
        Assert.Equal(remoteDraft, item.EditingOriginUrl);
        Assert.Equal(pathDraft, item.EditingPath);
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    [Fact]
    public async Task Pull_MetadataFailureKeepsWarningWithoutRescanningOtherProjects()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        f.Git.FailOriginRead = true;
        var first = f.ViewModel.Items[0];
        await f.ViewModel.PullCommand.ExecuteAsync(first).WaitAsync(Timeout);
        Assert.Equal(1, f.Git.ValidationCount);
        Assert.Equal(Fixture.Origin, first.OriginUrlDisplay);
        Assert.True(first.HasMetadataError);
        Assert.Contains("Projects.CachedMetadata", first.MetadataWarning);
        Assert.False(f.ViewModel.Items[1].HasMetadataError);
    }

    [Fact]
    public async Task ManualRefresh_MetadataFailureRetainsCacheAndAllowsNextRefresh()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        f.Git.FailOriginRead = true;

        foreach (var item in f.ViewModel.Items.ToArray())
            await f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(item).WaitAsync(Timeout);

        Assert.All(f.ViewModel.Items, item =>
        {
            Assert.Equal(Fixture.Origin, item.OriginUrlDisplay);
            Assert.True(item.MetadataReadFailed);
            Assert.Contains("PROJECT_METADATA_READ_FAILED", item.MetadataWarning);
            Assert.Contains("Projects.CachedMetadata", item.MetadataWarning);
            Assert.False(item.IsBusy);
        });
        Assert.False(f.ViewModel.HasPendingOperations);
        Assert.True(f.ViewModel.CanManageGroups);
        f.Git.FailOriginRead = false;

        foreach (var item in f.ViewModel.Items.ToArray())
            await f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(item).WaitAsync(Timeout);

        Assert.Equal(4, f.Git.ValidationCount);
        Assert.Equal(1, f.Groups.MembershipReads); // 仅首次加载读取分组，单项刷新及失败重试都无需重扫。
        Assert.All(f.ViewModel.Items, item => Assert.False(item.MetadataReadFailed));
    }

    [Fact]
    public async Task ManualRefresh_UnexpectedRowFailureKeepsCacheAndAllowsRetry()
    {
        var f = await Fixture.CreateAsync(projectCount: 6);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var failedItem = f.ViewModel.Items[0];
        f.BindingReads.ThrowOnProjectId = failedItem.Project.Id;
        const string newOrigin = "https://example.org/team/after-refresh.git";
        f.Git.Origin = newOrigin;

        await f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(failedItem).WaitAsync(Timeout);
        Assert.Equal("PROJECT_CONFIGURATION_READ_FAILED", f.ViewModel.Feedback);
        Assert.Equal(Fixture.Origin, failedItem.OriginUrlDisplay);
        Assert.All(f.ViewModel.Items.Where(item => item != failedItem), item =>
        {
            Assert.False(item.MetadataReadFailed);
            Assert.Equal(Fixture.Origin, item.OriginUrlDisplay);
        });
        Assert.Equal(1, f.Git.ValidationCount);
        Assert.False(f.ViewModel.HasPendingOperations);
        Assert.False(f.ViewModel.HasProjectOperations);
        Assert.True(f.ViewModel.CanManageGroups);
        Assert.All(f.ViewModel.Items, item => Assert.False(item.IsBusy));
        f.BindingReads.ThrowOnProjectId = null;

        await f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(failedItem).WaitAsync(Timeout);

        Assert.Equal(6, f.ViewModel.FilteredItems.Count);
        Assert.False(failedItem.MetadataReadFailed);
        Assert.Equal(newOrigin, failedItem.OriginUrlDisplay);
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    [Fact]
    public async Task Load_RemovesDeletedRecordsAndUpdatesExistingRecordsWithoutBusyAnimation()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var removed = f.ViewModel.Items[0];
        var retained = f.ViewModel.Items[1];
        f.ViewModel.SelectedItem = removed;
        f.ViewModel.SearchText = "renamed";
        await f.Projects.DeleteAsync(removed.Project.Id);
        var original = retained.Project;
        await f.Projects.UpdateAsync(new Project
        {
            Id = original.Id, Name = "renamed", RepositoryPath = original.RepositoryPath,
            CanonicalPath = original.CanonicalPath, GitDir = original.GitDir, CurrentBranch = original.CurrentBranch,
            OriginUrl = original.OriginUrl, RemoteHost = original.RemoteHost, RemoteProtocol = original.RemoteProtocol,
        });

        await f.ViewModel.LoadAsync().WaitAsync(Timeout);

        Assert.Same(retained, Assert.Single(f.ViewModel.Items));
        Assert.Same(retained, Assert.Single(f.ViewModel.FilteredItems));
        Assert.Equal("renamed", retained.Name);
        Assert.Null(f.ViewModel.SelectedItem);
        Assert.Equal(1, Assert.Single(f.ViewModel.Groups, group => group.IsAll).Count);
        Assert.Equal(0, f.Git.ValidationCount);
        Assert.False(retained.IsBusy);

        await f.Projects.DeleteAsync(retained.Project.Id);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        Assert.Empty(f.ViewModel.Items);
        Assert.Empty(f.ViewModel.FilteredItems);
        Assert.False(f.ViewModel.HasItems);
        Assert.False(f.ViewModel.HasNoMatches);
    }

    [Fact]
    public async Task ManualRefresh_SlowGitDoesNotBlockStoredNavigationOrReplaceTheActiveRow()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var row = f.ViewModel.Items[0];
        f.Git.BlockValidation();
        var refresh = f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(row);
        try
        {
            await f.Git.WaitForEntriesAsync(1);
            await f.ViewModel.LoadStoredAsync().WaitAsync(Timeout);
            Assert.Same(row, f.ViewModel.Items[0]);
            Assert.True(row.IsBusy);
            Assert.False(f.ViewModel.Items[1].IsBusy);
            Assert.Equal(1, f.Git.ValidationCount);
        }
        finally
        {
            f.Git.ReleaseValidation();
            await refresh.WaitAsync(Timeout);
        }
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    [Fact]
    public async Task ManualRefresh_OnlyReadsChosenProjectAndKeepsBusyUntilCompletion()
    {
        var f = await Fixture.CreateAsync(projectCount: 2);
        await f.ViewModel.LoadAsync().WaitAsync(Timeout);
        var chosen = f.ViewModel.Items[0];
        var other = f.ViewModel.Items[1];
        const string changedOrigin = "https://example.org/team/changed.git";
        f.Git.Origin = changedOrigin;
        f.Git.BlockValidation();
        var refresh = f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(chosen);
        try
        {
            Assert.Equal(chosen.PathText, Assert.Single(await f.Git.WaitForEntriesAsync(1)));
            Assert.True(chosen.IsBusy);
            Assert.False(other.IsBusy);
            Assert.False(refresh.IsCompleted);
            await f.ViewModel.RefreshConfigurationCommand.ExecuteAsync(chosen).WaitAsync(Timeout);
            Assert.Equal(1, f.Git.ValidationCount);
        }
        finally
        {
            f.Git.ReleaseValidation();
            await refresh.WaitAsync(Timeout);
        }
        Assert.Equal(changedOrigin, chosen.OriginUrlDisplay);
        Assert.Equal(Fixture.Origin, other.OriginUrlDisplay);
        Assert.Same(other.AvailableAccounts, chosen.AvailableAccounts);
        Assert.Same(chosen.BoundAccount, chosen.SelectedBindingAccount);
        Assert.Equal(chosen.Binding!.AccountId, chosen.SelectedBindingAccount!.Id);
        Assert.Equal(1, f.Git.ValidationCount);
        Assert.False(chosen.IsBusy);
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    [Fact]
    public async Task Load_InitialStorageFailureReleasesPendingLoadAndAllowsRetry()
    {
        var f = await Fixture.CreateAsync(projectCount: 1);
        f.Projects.ThrowOnListRead = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => f.ViewModel.LoadAsync().WaitAsync(Timeout));

        Assert.False(f.ViewModel.HasPendingOperations);
        Assert.True(f.ViewModel.CanManageGroups);
        f.Projects.ThrowOnListRead = false;

        await f.ViewModel.LoadAsync().WaitAsync(Timeout);

        Assert.Single(f.ViewModel.FilteredItems);
        Assert.False(f.ViewModel.HasPendingOperations);
    }

    private sealed class Fixture
    {
        public const string Origin = "https://example.org/team/demo.git";
        public SafeProjectRepository Projects { get; } = new();
        public FakeProjectGroupRepository Groups { get; } = new();
        public ControlledGitService Git { get; } = new();
        public FaultingBindingRepository BindingReads { get; private set; } = null!;
        public ProjectsViewModel ViewModel { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync(int projectCount, bool accountEnabled = true)
        {
            var f = new Fixture();
            // 这些仓储只在启动加载前写入；后台阶段仅并发读取。
            var accounts = new FakeAccountRepository();
            var bindings = new FakeBindingRepository();
            var account = new Account { Alias = "test", GitName = "test", GitEmail = "test@example.org", Host = "example.org", IsDefault = true, Enabled = accountEnabled };
            await accounts.AddAsync(account);
            var root = Path.Combine(Path.GetTempPath(), "gitbind-load-fake-" + Guid.NewGuid().ToString("N"));
            for (var i = 0; i < projectCount; i++)
            {
                var path = Path.Combine(root, "project-" + i);
                var project = new Project
                {
                    Name = "project-" + i, RepositoryPath = path, CanonicalPath = path,
                    GitDir = Path.Combine(path, ".git"), CurrentBranch = "main", OriginUrl = Origin,
                    RemoteProtocol = RemoteProtocol.Https, RemoteHost = "example.org",
                };
                await f.Projects.AddAsync(project);
                await bindings.AddAsync(new Binding { ProjectId = project.Id, AccountId = account.Id });
            }
            f.BindingReads = new FaultingBindingRepository(bindings);
            var resolver = new EffectiveAccountResolver(new FakeGlobalModeState(), bindings, accounts);
            var transfer = new FakeGitTransfer();
            var bindingService = new BindingService(f.BindingReads, accounts, f.Projects, new FakeSecretStore(),
                f.Git, new FakeGitConfigApplier(), new FakeSnapshotRepository(), transfer, resolver);
            var paths = new IdentityPathNormalizer();
            var projectService = new ProjectService(f.Projects, f.Git, paths, accounts, bindingService);
            var groups = f.Groups;
            var transfers = new ProjectTransferService(transfer, projectService, f.Projects, accounts,
                bindingService, resolver, paths, groups);
            f.ViewModel = new ProjectsViewModel(f.Projects, projectService, f.BindingReads, accounts,
                bindingService, resolver, new TestLocalization(), () => throw new InvalidOperationException("No picker expected"),
                transfers, new ProjectGroupService(groups), (_, _, _) => Task.FromResult(false));
            return f;
        }
    }

    /// <summary>复用现有 Fake，所有同步完成的字典访问放在同一锁内，允许不同项目并行更新缓存。</summary>
    private sealed class SafeProjectRepository : IProjectRepository
    {
        private readonly FakeProjectRepository _inner = new();
        private readonly object _sync = new();
        private int _listReadCount;
        private TaskCompletionSource? _listReadRelease;
        public TaskCompletionSource ListReadEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int ListReadCount => Volatile.Read(ref _listReadCount);
        public bool ThrowOnListRead { get; set; }
        public void BlockListRead() => _listReadRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ReleaseListRead() => _listReadRelease?.TrySetResult();
        public Task<Project?> GetByIdAsync(Guid id, CancellationToken ct = default)
        { lock (_sync) return _inner.GetByIdAsync(id, ct); }
        public async Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _listReadCount);
            if (ThrowOnListRead) throw new InvalidOperationException("Controlled initial storage failure");
            ListReadEntered.TrySetResult();
            if (_listReadRelease is { } release) await release.Task.WaitAsync(ct);
            Task<IReadOnlyList<Project>> read;
            lock (_sync) read = _inner.GetAllAsync(ct);
            return await read;
        }
        public Task<Project?> FindByPathAsync(string canonicalPath, CancellationToken ct = default)
        { lock (_sync) return _inner.FindByPathAsync(canonicalPath, ct); }
        public Task AddAsync(Project project, CancellationToken ct = default)
        { lock (_sync) return _inner.AddAsync(project, ct); }
        public Task UpdateAsync(Project project, CancellationToken ct = default)
        { lock (_sync) return _inner.UpdateAsync(project, ct); }
        public Task DeleteAsync(Guid id, CancellationToken ct = default)
        { lock (_sync) return _inner.DeleteAsync(id, ct); }
    }

    private sealed class FaultingBindingRepository(FakeBindingRepository inner) : IBindingRepository
    {
        public Guid? ThrowOnProjectId { get; set; }
        public Task<Binding?> GetByProjectIdAsync(Guid projectId, CancellationToken ct = default)
            => ThrowOnProjectId == projectId ? throw new InvalidOperationException("Controlled snapshot failure")
                : inner.GetByProjectIdAsync(projectId, ct);
        public Task<IReadOnlyList<Binding>> GetAllAsync(CancellationToken ct = default) => inner.GetAllAsync(ct);
        public Task<IReadOnlyList<Binding>> GetByAccountIdAsync(Guid accountId, CancellationToken ct = default)
            => inner.GetByAccountIdAsync(accountId, ct);
        public Task<int> CountByAccountIdAsync(Guid accountId, CancellationToken ct = default) => inner.CountByAccountIdAsync(accountId, ct);
        public Task AddAsync(Binding binding, CancellationToken ct = default) => inner.AddAsync(binding, ct);
        public Task UpdateAsync(Binding binding, CancellationToken ct = default) => inner.UpdateAsync(binding, ct);
        public Task DeleteByProjectIdAsync(Guid projectId, CancellationToken ct = default) => inner.DeleteByProjectIdAsync(projectId, ct);
    }

    private sealed class ControlledGitService : IGitService
    {
        private readonly FakeGitService _inner = new();
        private readonly Channel<string> _entries = Channel.CreateUnbounded<string>();
        private readonly object _sync = new();
        private TaskCompletionSource? _validationRelease;
        private int _validationCount;
        private int _activeValidations;
        private int _peakActiveValidations;
        public string Origin { get; set; } = Fixture.Origin;
        public bool FailOriginRead { get; set; }
        public int ValidationCount { get { lock (_sync) return _validationCount; } }
        public int ActiveValidations { get { lock (_sync) return _activeValidations; } }
        public int PeakActiveValidations { get { lock (_sync) return _peakActiveValidations; } }
        public void BlockValidation() => _validationRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ReleaseValidation() => _validationRelease?.TrySetResult();

        public async Task<IReadOnlyList<string>> WaitForEntriesAsync(int count)
        {
            var result = new List<string>();
            using var timeout = new CancellationTokenSource(Timeout);
            for (var i = 0; i < count; i++) result.Add(await _entries.Reader.ReadAsync(timeout.Token));
            return result;
        }

        public async Task<bool> ValidateRepositoryAsync(string path, CancellationToken ct = default)
        {
            lock (_sync)
            {
                _validationCount++;
                _activeValidations++;
                _peakActiveValidations = Math.Max(_peakActiveValidations, _activeValidations);
            }
            _entries.Writer.TryWrite(path);
            try
            {
                if (_validationRelease is { } release) await release.Task.WaitAsync(ct);
                return true;
            }
            finally { lock (_sync) _activeValidations--; }
        }

        public Task<string?> GetRepositoryRootAsync(string path, CancellationToken ct = default) => Task.FromResult<string?>(path);
        public Task<string?> GetGitDirAsync(string path, CancellationToken ct = default) => Task.FromResult<string?>(Path.Combine(path, ".git"));
        public Task<string?> GetOriginUrlAsync(string path, CancellationToken ct = default) => Task.FromResult<string?>(FailOriginRead ? null : Origin);
        public Task<string?> GetTransferOriginUrlAsync(string path, CancellationToken ct = default) => GetOriginUrlAsync(path, ct);
        public Task<string?> GetCurrentBranchAsync(string path, CancellationToken ct = default) => Task.FromResult<string?>("main");
        public Task<RepositoryIdentity?> GetCurrentIdentityAsync(string path, CancellationToken ct = default)
            => Task.FromResult<RepositoryIdentity?>(new("test", "test@example.org"));
        public Task<string?> GetGitVersionAsync(CancellationToken ct = default) => _inner.GetGitVersionAsync(ct);
        public (RemoteProtocol Protocol, string Host) ParseRemote(string url) => _inner.ParseRemote(url);
        public Task<Result> InitializeRepositoryAsync(string path, CancellationToken ct = default)
            => throw new InvalidOperationException("Loading must not initialize repositories");
        public Task<Result> SetTransferOriginUrlAsync(string path, string originUrl, CancellationToken ct = default)
            => throw new InvalidOperationException("Loading must not change Git configuration");
        public Task<Result> SetOriginUrlAsync(string path, string originUrl, CancellationToken ct = default)
            => throw new InvalidOperationException("Loading must not change Git configuration");
    }

    private sealed class IdentityPathNormalizer : IPathNormalizer
    {
        public string Normalize(string path) => path;
        public string Canonicalize(string path) => path;
        public bool Equals(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        public string ToKey(string path) => path.ToUpperInvariant();
    }

    private sealed class TestLocalization : ILocalizationService
    {
        public CultureInfo CurrentCulture { get; private set; } = CultureInfo.InvariantCulture;
        public IReadOnlyList<CultureInfo> SupportedCultures { get; } = [CultureInfo.InvariantCulture];
        public event EventHandler? CultureChanged;
        public string GetString(string key) => key;
        public string GetString(string key, params object[] args) => key;
        public Task SetCultureAsync(CultureInfo culture, CancellationToken ct = default)
        {
            CurrentCulture = culture;
            CultureChanged?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }
    }
}
