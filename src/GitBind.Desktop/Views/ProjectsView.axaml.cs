using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GitBind.Domain.Accounts;
using GitBind.Desktop.ViewModels;

namespace GitBind.Desktop.Views;

public partial class ProjectsView : UserControl
{
    public ProjectsView()
    {
        InitializeComponent();
    }

    // 按键打开表单后可直接输入。鼠标点击不主动聚焦输入框，避免列表跟随滚动。
    private void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProjectItemViewModel item } button
            || !button.Classes.Contains(":focus-visible")) return;

        var inputName = button.Name == "EditPathButton" ? "LocalPathInput" : "RemoteAddressInput";
        // Click 先于命令触发，等本行可见性更新后再处理，切页或移走焦点时不追抢。
        Dispatcher.UIThread.Post(() =>
        {
            if (button.IsFocused && ReferenceEquals(button.DataContext, item)
                && button.FindControl<TextBox>(inputName) is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } input
                && ReferenceEquals(input.DataContext, item) && input.Focus(NavigationMethod.Tab))
                input.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    private void OnCancelEditClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !button.Classes.Contains(":focus-visible")) return;
        var path = button.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("project-path-editor"));
        button.FindControl<Button>(path ? "EditPathButton" : "EditRemoteButton")?.Focus(NavigationMethod.Tab);
    }

    /// <summary>Escape 只取消当前行编辑，不保存，也不打断正在进行的写入或传输</summary>
    public bool TryCancelInlineEdit(Control? focusedControl)
    {
        if (DataContext is not ProjectsViewModel viewModel) return false;
        Control[] focusedAncestors = focusedControl is null ? []
            : focusedControl.GetVisualAncestors().OfType<Control>().Prepend(focusedControl).ToArray();
        var editor = focusedAncestors.FirstOrDefault(control =>
            control.Classes.Contains("project-remote-editor") || control.Classes.Contains("project-path-editor"));
        var focusedItem = focusedAncestors.Select(control => control.DataContext)
            .OfType<ProjectItemViewModel>().FirstOrDefault();
        var item = focusedItem is { IsRemoteEditorOpen: true } or { IsPathEditorOpen: true }
            ? focusedItem
            : viewModel.FilteredItems.LastOrDefault(candidate => candidate.IsRemoteEditorOpen || candidate.IsPathEditorOpen);
        if (item is null) return false;
        if (!item.CanManageProject) return true;

        var cancelPath = item.IsPathEditorOpen
            && (editor?.Classes.Contains("project-path-editor") is true
                || (focusedControl?.Name == "EditPathButton" && ReferenceEquals(item, focusedItem))
                || !item.IsRemoteEditorOpen);
        // 仅在编辑区内按 Esc 时回到同一卡片的入口，保留搜索框或其他行的焦点。
        var trigger = editor?.FindControl<Button>(cancelPath ? "EditPathButton" : "EditRemoteButton");
        if (cancelPath)
            viewModel.CancelEditPathCommand.Execute(item);
        else
            viewModel.CancelEditRemoteCommand.Execute(item);
        if (trigger is not null && ReferenceEquals(trigger.DataContext, item))
            trigger.Focus(NavigationMethod.Tab);
        return true;
    }

    private async void OnProjectGroupSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { DataContext: ProjectItemViewModel item }
            && !item.IsRestoringSelection
            && DataContext is ProjectsViewModel viewModel
            && e.AddedItems.OfType<ProjectGroupItemViewModel>().FirstOrDefault() is { } group)
            await viewModel.SwitchProjectGroupAsync(item, group);
    }

    private async void OnBindingAccountSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { DataContext: ProjectItemViewModel item }
            || item.IsRestoringSelection
            || DataContext is not ProjectsViewModel viewModel
            || e.AddedItems.OfType<Account>().FirstOrDefault() is not { } selectedAccount)
        {
            return;
        }

        await viewModel.SwitchBindingAccountAsync(item, selectedAccount);
    }
}
