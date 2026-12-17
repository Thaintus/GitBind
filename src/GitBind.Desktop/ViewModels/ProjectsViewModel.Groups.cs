using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Settings;
using GitBind.Application.Projects;
using GitBind.Domain.Common;

namespace GitBind.Desktop.ViewModels;

public partial class ProjectsViewModel
{
    private readonly ProjectGroupService _groupService;

    [ObservableProperty] private ObservableCollection<ProjectGroupItemViewModel> _groups = [];
    [ObservableProperty] private ProjectGroupItemViewModel? _selectedGroup;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProjects))]
    private bool _isGroupBusy;

    public bool CanManageProjects => !IsTransferBusy && !IsCloneBusy && !IsGroupBusy && !IsBindingBusy
        && !IsProjectRegistrationBusy && !IsExternalOperationBusy;
    partial void OnSelectedGroupChanged(ProjectGroupItemViewModel? value) => ApplyFilter();

    private async Task ReloadGroupsAsync()
    {
        await _reloadGate.WaitAsync();
        try { await ReloadGroupsCoreAsync(); }
        finally { _reloadGate.Release(); }
    }

    private async Task ReloadGroupsCoreAsync()
    {
        var (definitions, membership) = await Task.Run(async () =>
        {
            var all = await _groupService.GetAllAsync();
            if (_listOrder is not null)
                all = await _listOrder.ApplyAsync(ListOrderScope.Groups, all, group => group.Id);
            return (all, await _groupService.GetMembershipsAsync());
        });
        var selectedId = SelectedGroup?.Id;
        var selectedAll = SelectedGroup?.IsAll ?? true;
        // 正在变更分组的条目保留已接受的选择，不能被较早的数据库快照回填
        Guid? GroupOf(ProjectItemViewModel item) => item.IsAssigningGroup ? item.GroupId
            : membership.TryGetValue(item.Project.Id, out var id) ? id : null;
        var groupCounts = new Dictionary<Guid, int>();
        var ungroupedCount = 0;
        foreach (var item in Items)
        {
            if (GroupOf(item) is not Guid id) { ungroupedCount++; continue; }
            groupCounts[id] = groupCounts.GetValueOrDefault(id) + 1;
        }
        var ungrouped = new ProjectGroupItemViewModel(null, _localization.GetString("Groups.Ungrouped"),
            ungroupedCount, false);
        var groups = new List<ProjectGroupItemViewModel>
        {
            new(null, _localization.GetString("Groups.All"), Items.Count, true),
        };
        if (ungrouped.Count > 0) groups.Add(ungrouped);
        groups.AddRange(definitions.Select(g => new ProjectGroupItemViewModel(g.Id, g.Name,
            groupCounts.GetValueOrDefault(g.Id), false)));
        UpdateGroupChoices(ungrouped, groups, GroupOf);
        ListOrdering.Synchronize(Groups, groups);
        var selected = Groups.FirstOrDefault(g => g.IsAll == selectedAll && g.Id == selectedId) ?? Groups[0];
        if (SelectedGroup == selected) ApplyFilter();
        else SelectedGroup = selected;
    }

    private void UpdateGroupChoices(ProjectGroupItemViewModel ungrouped,
        IEnumerable<ProjectGroupItemViewModel> groups, Func<ProjectItemViewModel, Guid?> groupOf)
    {
        if (Items.Count == 0) return;
        // 所有项目共用一份下拉选项。每轮只比较一次，并按 ID 定位选中项。
        IReadOnlyList<ProjectGroupItemViewModel> choices = [ungrouped, .. groups.Where(g => g.CanEdit)];
        if (Items[0].GroupChoices.SequenceEqual(choices)) choices = Items[0].GroupChoices;
        Dictionary<Guid, ProjectGroupItemViewModel>? byId = null;
        foreach (var item in Items)
        {
            // 写入尚未完成时保留用户正在选择的分组，写入成功的当前行也要接收新的选项和计数。
            if (item.IsAssigningGroup && item.GroupId != item.PendingProjectGroup?.Id) continue;
            var id = groupOf(item);
            if (item.GroupId == id && ReferenceEquals(item.GroupChoices, choices)) continue;
            if (id.HasValue) byId ??= choices.Skip(1).ToDictionary(group => group.Id!.Value);
            item.SetGroups(choices, id, id is Guid key ? byId!.GetValueOrDefault(key) : choices[0]);
        }
    }

    [RelayCommand]
    private Task NewGroupAsync() => EditGroupAsync(null, string.Empty);

    [RelayCommand]
    private Task RenameGroupAsync(ProjectGroupItemViewModel? group)
    {
        return group?.Id is { } id ? EditGroupAsync(id, group.Name) : Task.CompletedTask;
    }

    private async Task EditGroupAsync(Guid? groupId, string initialName)
    {
        if (!CanManageGroups) return;
        IsGroupBusy = true;
        try
        {
            var saved = await DialogHelper.EditProjectGroupAsync(
                _localization.GetString(groupId is null ? "Groups.New" : "Groups.Rename"), initialName,
                async name =>
                {
                    var result = await Task.Run(() => _groupService.SaveAsync(groupId, name));
                    return result.IsSuccess ? null
                        : _localization.Format(result.Error!);
                });
            if (!saved) return;
            await ReloadGroupsAsync();
            Feedback = _localization.GetString("Groups.Saved");
        }
        catch (Exception) { Feedback = _localization.GetString("GROUP_RELOAD_FAILED"); }
        finally { IsGroupBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteGroupAsync(ProjectGroupItemViewModel? group)
    {
        if (!CanManageGroups || group?.Id is not { } id) return;
        IsGroupBusy = true;
        try
        {
            if (!await DialogHelper.ConfirmAsync(_localization.GetString("Common.Confirm"),
                _localization.GetString("Groups.DeleteConfirm", group.Name), _localization.GetString("Common.Delete"))) return;
            var result = await Task.Run(() => _groupService.DeleteAsync(id));
            if (!result.IsSuccess) { Feedback = _localization.GetString(result.Error!.Code); return; }
            await ReloadGroupsAsync();
            Feedback = _localization.GetString("Groups.Deleted");
        }
        catch (Exception) { Feedback = _localization.GetString("GROUP_RELOAD_FAILED"); }
        finally { IsGroupBusy = false; }
    }

    public async Task SwitchProjectGroupAsync(ProjectItemViewModel item, ProjectGroupItemViewModel group)
    {
        if (item.IsRestoringSelection) return;
        if (item.IsAssigningGroup) { item.RestorePendingGroupSelection(); return; }
        if (group.Id == item.GroupId) return;
        using var operation = TryBeginProjectOperation(item);
        if (operation is null) { item.RestoreGroup(); return; }
        item.PendingProjectGroup = group;
        item.IsAssigningGroup = true;
        try
        {
            var projectId = item.Project.Id;
            var result = await Task.Run(() => _groupService.AssignAsync(projectId, group.Id));
            if (!result.IsSuccess)
            {
                item.RestoreGroup();
                Feedback = _localization.GetString(result.Error!.Code);
                return;
            }
            item.GroupId = group.Id;
            item.RestoreGroup();
            ApplyFilter();
            await ReloadGroupsAsync();
            Feedback = _localization.GetString("Groups.Saved");
        }
        catch (Exception) { item.RestoreGroup(); Feedback = _localization.GetString("GROUP_RELOAD_FAILED"); }
        finally { item.IsAssigningGroup = false; item.PendingProjectGroup = null; }
    }

    [RelayCommand]
    private async Task PullGroupAsync(ProjectGroupItemViewModel? group)
    {
        if (!CanPullGroup || group is null || group.Count == 0) return;
        IsTransferBusy = true;
        var message = string.Empty;
        var transferStarted = false;
        Dictionary<Guid, DomainError?>? metadataErrors = null;
        try
        {
            if (!await DialogHelper.ConfirmAsync(_localization.GetString("Common.Confirm"),
                _localization.GetString("Groups.PullConfirm", group.Name, group.Count), _localization.GetString("Projects.Pull"))) return;
            _transferCancellation = new CancellationTokenSource();
            transferStarted = true;
            var cancellation = _transferCancellation;
            var progress = new Progress<GroupPullProgress>(p =>
            {
                // 忽略取消或结束后仍排队的进度通知，避免覆盖最终汇总。
                if (_transferCancellation == cancellation)
                    OperationProgress = _localization.GetString("Groups.Progress", p.Index, p.Total, p.ProjectName);
            });
            var result = await Task.Run(() => _transferService.PullGroupAsync(group.Id, group.IsAll, progress, cancellation.Token));
            if (!result.IsSuccess) message = _localization.GetString(result.Error!.Code);
            else
            {
                var report = result.Value!;
                foreach (var outcome in report.Outcomes)
                    if (IsMetadataError(outcome.Error)) (metadataErrors ??= [])[outcome.ProjectId] = outcome.Error;
                var summary = _localization.GetString(report.Cancelled ? "Groups.CancelledSummary" : "Groups.Summary",
                    report.Total, report.Succeeded, report.Failed, report.Unfinished);
                var details = string.Join(Environment.NewLine, report.Outcomes.Select(o =>
                    o.ProjectName + "：" + (o.Error is null ? _localization.GetString("Projects.PullSuccess")
                    : _localization.Format(o.Error))));
                message = summary + Environment.NewLine + Environment.NewLine + details;
            }
        }
        catch (OperationCanceledException) when (_transferCancellation?.IsCancellationRequested == true)
        {
            message = _localization.GetString("TRANSFER_CANCELLED");
        }
        catch (Exception) { message = _localization.GetString("TRANSFER_FAILED"); }
        finally
        {
            _transferCancellation?.Dispose();
            _transferCancellation = null;
            try
            {
                if (transferStarted) await ReloadProjectsAsync(allowPageOperation: true, pullErrors: metadataErrors);
            }
            catch (Exception) { message += " " + _localization.GetString("Projects.TransferReloadFailed"); }
            finally
            {
                IsTransferBusy = false;
                OperationProgress = string.Empty;
            }
        }
        Feedback = message;
    }
}

public sealed record ProjectGroupItemViewModel(Guid? Id, string Name, int Count, bool IsAll)
{
    public bool CanEdit => Id.HasValue;
    public bool CanPull => Count > 0;
}

public partial class ProjectItemViewModel
{
    public Guid? GroupId { get; internal set; }
    internal ProjectGroupItemViewModel? PendingProjectGroup { get; set; }
    [ObservableProperty] private IReadOnlyList<ProjectGroupItemViewModel> _groupChoices = [];
    [ObservableProperty] private ProjectGroupItemViewModel? _selectedProjectGroup;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageProject))]
    [NotifyPropertyChangedFor(nameof(CanBindAccount))]
    [NotifyPropertyChangedFor(nameof(CanTest))]
    [NotifyPropertyChangedFor(nameof(CanPull))]
    [NotifyPropertyChangedFor(nameof(CanUnbind))]
    [NotifyPropertyChangedFor(nameof(CanAssignGroup))]
    private bool _isAssigningGroup;

    internal void SetGroups(IReadOnlyList<ProjectGroupItemViewModel> choices, Guid? groupId,
        ProjectGroupItemViewModel? selected)
    {
        var wasRestoring = IsRestoringSelection;
        IsRestoringSelection = true;
        try { GroupId = groupId; GroupChoices = choices; SelectedProjectGroup = selected; }
        finally { IsRestoringSelection = wasRestoring; }
    }

    internal void RestoreGroup()
    {
        var wasRestoring = IsRestoringSelection;
        IsRestoringSelection = true;
        try { SelectedProjectGroup = GroupChoices.FirstOrDefault(g => g.Id == GroupId); }
        finally { IsRestoringSelection = wasRestoring; }
    }

    internal void RestorePendingGroupSelection()
    {
        var wasRestoring = IsRestoringSelection;
        IsRestoringSelection = true;
        try { SelectedProjectGroup = PendingProjectGroup; }
        finally { IsRestoringSelection = wasRestoring; }
    }
}
