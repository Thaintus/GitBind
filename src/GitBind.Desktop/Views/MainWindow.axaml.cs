using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GitBind.Desktop.Controls;
using GitBind.Desktop.ViewModels;

namespace GitBind.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _isInitializing;
    private static readonly KeyModifiers ShortcutModifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    public static string SearchShortcut => OperatingSystem.IsMacOS() ? "⌘F" : "Ctrl+F";
    public static string NewShortcut => OperatingSystem.IsMacOS() ? "⌘N" : "Ctrl+N";
    public static string SettingsShortcut => OperatingSystem.IsMacOS() ? "⌘," : "Ctrl+,";

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        Closing += (_, _) => (DataContext as MainViewModel)?.CancelPendingDashboardAction();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        var escape = e.Key == Key.Escape;
        if (!escape && (e.KeyModifiers != ShortcutModifier ||
            e.Key is not (Key.F or Key.N or Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.OemComma))) return;
        if (e.Handled || OwnedWindows.Any(window => window.IsVisible)) return;
        if (!escape && e.Source is Visual source && !ReferenceEquals(TopLevel.GetTopLevel(source), this)) return;

        // 只在命中快捷键时查找一次。长按和展开的下拉框优先处理，不在拖动中切页。
        TextBox? search = null;
        Button? create = null;
        foreach (var child in this.GetVisualDescendants())
        {
            if (child is ItemsControl list)
            {
                if (ListReorder.IsHolding(list)) return;
                if (ListReorder.TryHandleMenuShortcut(list, escape))
                {
                    e.Handled = true;
                    return;
                }
            }
            if (child is ComboBox { IsDropDownOpen: true } combo)
            {
                if (!escape) return;
                combo.IsDropDownOpen = false;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.N && child is Button button && button.Classes.Contains("create-entry")
                && button.IsEffectivelyVisible && button.IsEffectivelyEnabled) create = button;
            if (child is TextBox box && box.Classes.Contains("search-input")
                && box.IsEffectivelyVisible && box.IsEffectivelyEnabled) search = box;
        }
        if (escape) return;
        if (e.Key == Key.N)
        {
            // 只调用当前页可用的新增入口，保留页面自己的选择器、模态和忙碌保护。
            if (create is not { Command: { } command } || !command.CanExecute(create.CommandParameter)) return;
            e.Handled = true;
            command.Execute(create.CommandParameter);
            return;
        }
        if (e.Key == Key.F)
        {
            if (search is null || !search.Focus()) return;
            search.SelectAll();
            e.Handled = true;
            return;
        }

        if (DataContext is not MainViewModel vm) return;
        e.Handled = true;
        if (e.Key == Key.OemComma)
        {
            if (!vm.IsSettingsSelected && vm.OpenSettingsCommand.CanExecute(null))
                vm.OpenSettingsCommand.Execute(null);
            return;
        }
        var index = (int)e.Key - (int)Key.D1;
        if ((uint)index < (uint)vm.NavigationItems.Count) vm.SelectedNav = vm.NavigationItems[index];
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape || e.Handled) return;

        // 模态窗口自行处理 Escape，不把子窗口的关闭动作传递给主窗口。
        if (e.Source is Visual source && !ReferenceEquals(TopLevel.GetTopLevel(source), this)) return;
        e.Handled = true;
        if (OwnedWindows.Any(window => window.IsVisible)) return;

        // 拖动和下拉已在隧道路由优先处理。清空搜索不得同时丢弃项目编辑草稿。
        if (FocusManager?.GetFocusedElement() is TextBox { Text.Length: > 0 } search
            && search.Classes.Contains("search-input"))
        {
            search.SetCurrentValue(TextBox.TextProperty, string.Empty);
            return;
        }

        var projectsView = this.GetVisualDescendants().OfType<ProjectsView>()
            .FirstOrDefault(view => view.IsVisible);
        if (projectsView?.TryCancelInlineEdit(FocusManager?.GetFocusedElement() as Control) is true) return;
        if (_isInitializing || DataContext is MainViewModel { CanCloseWithEscape: false }) return;

        // 复用右上角关闭入口：根据现有设置隐藏到托盘或退出，不直接 Shutdown。
        Close();
    }

    private async void OnOpened(object? sender, System.EventArgs e)
    {
        if (_isInitializing || DataContext is not MainViewModel vm) return;
        _isInitializing = true;
        try
        {
            // 从托盘恢复也会触发 Opened。启动成功后不再重复读库，失败可在下次显示时重试。
            if (await vm.InitializeAsync()) Opened -= OnOpened;
        }
        finally { _isInitializing = false; }
    }
}
