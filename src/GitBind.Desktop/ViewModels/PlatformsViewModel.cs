using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitBind.Application.Accounts;
using GitBind.Application.Common;
using GitBind.Application.Settings;
using GitBind.Domain.Accounts;
using GitBind.Domain.Common;

namespace GitBind.Desktop.ViewModels;

/// <summary>
/// 平台管理页 ViewModel：维护平台名称与 Host。
/// </summary>
public partial class PlatformsViewModel : ViewModelBase, IListSearch
{
    private readonly PlatformService _platformService;
    private readonly ILocalizationService _localization;
    private readonly Func<string, string, string, Func<string, string, Task<string?>>, Task<bool>> _editPlatform;

    public ObservableCollection<PlatformItemViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatches))]
    private bool _hasItems;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatches))]
    [NotifyPropertyChangedFor(nameof(VisibleCountLabel))]
    private ObservableCollection<PlatformItemViewModel> _filteredItems = [];

    public string VisibleCountLabel => _localization.GetString("Platforms.VisibleCount", FilteredItems.Count, Items.Count);

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    public bool HasNoMatches => HasItems && FilteredItems.Count == 0;

    private string _feedback = string.Empty;
    public string Feedback
    {
        get => _feedback;
        set => SetNotice(ref _feedback, value);
    }

    /// <summary>阻止新建和编辑命令重复打开模态窗口。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartEditCommand))]
    private bool _isEditorOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartEditCommand))]
    private bool _isPlatformBusy;

    public PlatformsViewModel(PlatformService platformService, ILocalizationService localization,
        Func<string, string, string, Func<string, string, Task<string?>>, Task<bool>>? editPlatform = null,
        ListOrderService? listOrder = null)
    {
        _platformService = platformService;
        _localization = localization;
        _editPlatform = editPlatform ?? DialogHelper.EditPlatformAsync;
        _listOrder = listOrder;
        // 页面 VM 为单例，只订阅一次；不让每个条目长期订阅语言服务。
        _localization.CultureChanged += OnCultureChanged;
    }

    public async Task LoadAsync()
    {
        await _orderGate.WaitAsync();
        try
        {
            var all = await Task.Run(async () =>
            {
                IReadOnlyList<GitPlatform> baseline = (await _platformService.GetAllAsync())
                    .OrderByDescending(platform => platform.Enabled).ThenBy(platform => platform.SortOrder)
                    .ThenBy(platform => platform.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                return _listOrder is null ? baseline
                    : await _listOrder.ApplyAsync(ListOrderScope.Platforms, baseline, platform => platform.Id);
            });
            ListOrdering.RefreshRows(Items, all, item => item.Platform.Id, platform => platform.Id,
                (item, platform) => item.ApplySnapshot(platform), platform => new PlatformItemViewModel(platform, _localization));

            HasItems = Items.Count > 0;
            ApplyFilter();
        }
        finally { _orderGate.Release(); }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(VisibleCountLabel));
        foreach (var item in Items) item.RefreshLocalization();
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    private void ApplyFilter()
    {
        // 未手动排序时沿用默认顺序；手动排序后优先保留用户的顺序。
        var query = SearchText?.Trim();
        ListOrdering.Synchronize(FilteredItems, string.IsNullOrEmpty(query) ? Items :
            Items.Where(item => ListSearch.Matches(query, item.Name, item.Host)).ToList());
        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(VisibleCountLabel));
    }

    private bool CanOpenEditor() => !IsEditorOpen && !IsPlatformBusy;

    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private Task NewAsync() => OpenEditorAsync(null);

    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private Task StartEditAsync(PlatformItemViewModel? item)
        => item is null ? Task.CompletedTask : OpenEditorAsync(item);

    private async Task OpenEditorAsync(PlatformItemViewModel? item)
    {
        if (!CanOpenEditor()) return;
        IsEditorOpen = true;
        Feedback = string.Empty;
        try
        {
            var saved = await _editPlatform(
                _localization.GetString(item is null ? "Platforms.Editor.New" : "Platforms.Editor.Edit"),
                item?.Name ?? string.Empty, item?.Host ?? string.Empty,
                (name, host) => SavePlatformAsync(item?.Platform.Id, name, host));
            if (saved) await ReloadAfterSaveAsync();
        }
        catch (Exception)
        {
            Feedback = _localization.GetString("Platforms.Editor.OpenFailed");
        }
        finally { IsEditorOpen = false; }
    }

    private async Task ReloadAfterSaveAsync()
    {
        try { await LoadAsync(); }
        catch (Exception)
        {
            // 写入已经完成，刷新失败不能被误报为保存失败，也不能重复新建。
            Feedback = _localization.GetString("Platforms.ReloadFailed");
        }
    }

    private async Task<string?> SavePlatformAsync(Guid? id, string name, string host)
    {
        try
        {
            var result = await Task.Run(() => id is Guid editingId
                ? _platformService.UpdateAsync(editingId, name, host)
                : _platformService.CreateAsync(name, host));
            return result.IsSuccess ? null : _localization.Format(result.Error!);
        }
        catch (Exception)
        {
            // 原始异常可能包含路径等信息，只返回可读且可复制的本地化错误。
            return _localization.GetString("Platforms.Editor.SaveFailed");
        }
    }

    [RelayCommand]
    private Task DeleteAsync(PlatformItemViewModel? item)
    {
        if (item is null) return Task.CompletedTask;
        var id = item.Platform.Id;
        return ApplyChangeAsync(() => _platformService.DeleteAsync(id),
            _localization.GetString("Platforms.Delete.Confirm", item.Name));
    }

    [RelayCommand]
    private Task ToggleEnabledAsync(PlatformItemViewModel? item)
    {
        if (item is null) return Task.CompletedTask;
        var id = item.Platform.Id;
        var enabled = !item.Enabled;
        return ApplyChangeAsync(() => _platformService.SetEnabledAsync(id, enabled));
    }

    [RelayCommand]
    private Task RestoreDefaultsAsync() => ApplyChangeAsync(async () =>
    {
        await _platformService.RestoreDefaultsAsync();
        return Result.Success();
    });

    private async Task ApplyChangeAsync(Func<Task<Result>> change, string? deleteConfirmation = null)
    {
        if (!CanOpenEditor()) return;
        IsPlatformBusy = true;
        try
        {
            if (deleteConfirmation is not null && !await DialogHelper.ConfirmAsync(
                _localization.GetString("Common.Confirm"), deleteConfirmation,
                _localization.GetString("Common.Delete"))) return;

            Feedback = string.Empty;
            var result = await Task.Run(change);
            if (result.IsSuccess)
                await ReloadAfterSaveAsync();
            else
                Feedback = _localization.Format(result.Error!);
        }
        catch (Exception)
        {
            Feedback = _localization.GetString("Platforms.Editor.SaveFailed");
        }
        finally { IsPlatformBusy = false; }
    }
}

/// <summary>平台列表项 ViewModel。</summary>
public sealed class PlatformItemViewModel : ViewModelBase
{
    private readonly GitBind.Application.Common.ILocalizationService _localization;
    private (string Name, string Host, bool Enabled) _display;
    private string _statusText;
    private string _toggleText;

    public GitPlatform Platform { get; private set; }

    public PlatformItemViewModel(GitPlatform platform, GitBind.Application.Common.ILocalizationService localization)
    {
        Platform = platform;
        _localization = localization;
        _display = (platform.Name, platform.Host, platform.Enabled);
        _statusText = GetStatusText();
        _toggleText = GetToggleText();
    }

    public string Name => _display.Name;

    public string Host => _display.Host;

    public bool Enabled => _display.Enabled;

    public string StatusText => _statusText;

    public string ToggleText => _toggleText;

    public void ApplySnapshot(GitPlatform platform)
    {
        var old = _display;
        var replaced = !ReferenceEquals(Platform, platform);
        Platform = platform;
        _display = (platform.Name, platform.Host, platform.Enabled);
        if (replaced) OnPropertyChanged(nameof(Platform));
        if (old.Name != _display.Name) OnPropertyChanged(nameof(Name));
        if (old.Host != _display.Host) OnPropertyChanged(nameof(Host));
        if (old.Enabled != _display.Enabled)
        {
            OnPropertyChanged(nameof(Enabled));
            RefreshLocalization();
        }
    }

    public void RefreshLocalization()
    {
        SetProperty(ref _statusText, GetStatusText(), nameof(StatusText));
        SetProperty(ref _toggleText, GetToggleText(), nameof(ToggleText));
    }

    private string GetStatusText() => Enabled
        ? _localization.GetString("Platforms.Status.Enabled")
        : _localization.GetString("Platforms.Status.Disabled");

    private string GetToggleText() => Enabled
        ? _localization.GetString("Platforms.Disable")
        : _localization.GetString("Platforms.Enable");
}
