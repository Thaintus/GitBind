using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using GitBind.Application.Settings;
using GitBind.Desktop;
using GitBind.Desktop.Controls;
using GitBind.Desktop.ViewModels;
using GitBind.Desktop.Views;
using GitBind.Domain.Projects;

namespace GitBind.UiSmoke;

public sealed partial class SmokeApp
{
    /// <summary>
    /// 仅向隔离验证窗口发送托管路由事件，不向操作系统注入鼠标或键盘。
    /// 实际经过 ListReorder 的 500ms 等待、指针捕获、命中、预览及保存/取消路径。
    /// </summary>
    private async Task VerifyDragPreviewAsync()
    {
        var vm = _fixture.Accounts;
        vm.SearchText = string.Empty;
        _fixture.Main.SelectedNav = _fixture.Main.NavigationItems.Single(nav => nav.Key == "Nav.Accounts");
        await SettleAsync();
        Check(vm.FilteredItems.Count >= 2, "拖动验证至少有两个内存账号条目");
        var view = _window.GetVisualDescendants().OfType<AccountsView>().Single();
        var list = view.GetVisualDescendants().OfType<ListBox>()
            .Single(control => ListReorder.GetScope(control) == ListOrderScope.Accounts);
        list.ScrollIntoView(0);
        await SettleAsync();
        var original = vm.FilteredItems.Select(item => item.Account.Id).ToArray();
        var first = vm.FilteredItems[0];
        var second = vm.FilteredItems[1];
        Check(vm.CanReorder(ListOrderScope.Accounts, first), "真实账号列表已接入排序服务且当前可拖动");

        // 普通点击不能进入排序，也不能改变原顺序。
        var shortPointer = new Pointer(79001, PointerType.Mouse, true);
        try
        {
            var row = DragAccountRow(list, first);
            var point = DragPoint(row, 0.25);
            DragPress(row, shortPointer, point);
            await Task.Delay(80);
            DragRelease(list, shortPointer, point);
            await SettleAsync();
            Check(vm.FilteredItems.Select(item => item.Account.Id).SequenceEqual(original)
                && !DragAccountRow(list, first).Classes.Contains("reorder-preview"),
                "账号短按不触发排序或预览");
        }
        finally { shortPointer.Capture(null); }

        // 长按计时还未到期时不允许切页。Esc 仅撤销候选，不能继续关闭主窗口。
        var waitingPointer = new Pointer(79006, PointerType.Mouse, true);
        try
        {
            var row = DragAccountRow(list, first);
            var point = DragPoint(row, 0.25);
            DragPress(row, waitingPointer, point);
            _window.RaiseEvent(Shortcut(Key.D4));
            Check(ReferenceEquals(_fixture.Main.CurrentPage, vm), "长按等待时不响应切页快捷键");
            PressEscape(_window);
            DragRelease(list, waitingPointer, point);
            Check(_window.IsVisible && waitingPointer.Captured is null
                && vm.FilteredItems.Select(item => item.Account.Id).SequenceEqual(original),
                "长按等待时 Escape 保留窗口和原顺序");
        }
        finally { waitingPointer.Capture(null); }

        // 长按后移动到第二项下半部，列表必须先实时让位；Escape 恢复而不保存。
        var cancelPointer = new Pointer(79002, PointerType.Mouse, true);
        try
        {
            var source = DragAccountRow(list, first);
            DragPress(source, cancelPointer, DragPoint(source, 0.25));
            await WaitForDragAsync(() => ReferenceEquals(cancelPointer.Captured, list)
                && DragAccountRow(list, first).Classes.Contains("reorder-preview"), "账号长按进入真实拖动状态");
            var target = DragAccountRow(list, second);
            DragMove(list, cancelPointer, DragPoint(target, 0.8));
            await WaitForDragAsync(() => ReferenceEquals(vm.FilteredItems[0], second)
                && ReferenceEquals(vm.FilteredItems[1], first), "长按移动后账号集合实时预览新顺序");
            await SettleAsync();
            var previewCard = DragAccountRow(list, first);
            Check(previewCard.Classes.Contains("reorder-preview") && ReferenceEquals(cancelPointer.Captured, list),
                "移动后源卡片保持预览标记和指针捕获");
            Check(previewCard.Background is ISolidColorBrush background
                && Avalonia.Application.Current!.Resources["PrimarySoftBrush"] is ISolidColorBrush expectedBackground
                && background.Color == expectedBackground.Color,
                "源卡片预览实际使用主色浅背景，未被普通卡片样式覆盖");
            Check(previewCard.BorderBrush is ISolidColorBrush border
                && Avalonia.Application.Current!.Resources["PrimaryBrush"] is ISolidColorBrush expectedBorder
                && border.Color == expectedBorder.Color,
                "源卡片预览实际使用主色描边");
            Check(DragAccountRow(list, second).TranslatePoint(default, list)!.Value.Y
                < DragAccountRow(list, first).TranslatePoint(default, list)!.Value.Y,
                "实时预览实际改变已实现卡片的屏幕排列");
            Check(vm.Items.Select(item => item.Account.Id).SequenceEqual(original),
                "预览期间全量账号顺序尚未提交");
            Capture(_window, "accounts-drag-preview");
            PressEscape(_window);
            await SettleAsync();
            Check(vm.FilteredItems.Select(item => item.Account.Id).SequenceEqual(original)
                && cancelPointer.Captured is null && _window.IsVisible,
                "拖动 Escape 还原账号顺序、释放捕获并保留主窗口");
            await vm.LoadAsync();
            await SettleAsync();
            Check(vm.FilteredItems.Select(item => item.Account.Id).SequenceEqual(original),
                "取消拖动后重载仍为原始顺序");
        }
        finally { cancelPointer.Capture(null); }

        // 源卡片已经移动到鼠标下，松开仍须保存当前预览，不得误判为无目标。
        var commitPointer = new Pointer(79003, PointerType.Mouse, true);
        try
        {
            var source = DragAccountRow(list, first);
            DragPress(source, commitPointer, DragPoint(source, 0.25));
            await WaitForDragAsync(() => ReferenceEquals(commitPointer.Captured, list)
                && DragAccountRow(list, first).Classes.Contains("reorder-preview"), "第二次账号长按可重新进入拖动");
            var target = DragAccountRow(list, second);
            DragMove(list, commitPointer, DragPoint(target, 0.8));
            await WaitForDragAsync(() => ReferenceEquals(vm.FilteredItems[0], second)
                && ReferenceEquals(vm.FilteredItems[1], first), "保存前先展示目标顺序");
            await SettleAsync();
            var preview = vm.FilteredItems.Select(item => item.Account.Id).ToArray();
            var sourceInNewPosition = DragAccountRow(list, first);
            DragRelease(list, commitPointer, DragPoint(sourceInNewPosition, 0.5));
            await WaitForDragAsync(() => vm.Items.Select(item => item.Account.Id).SequenceEqual(preview)
                && vm.CanReorder(ListOrderScope.Accounts, first), "松开源卡片预览位置后提交该顺序");
            await vm.LoadAsync();
            await SettleAsync();
            Check(vm.FilteredItems.Select(item => item.Account.Id).SequenceEqual(preview)
                && commitPointer.Captured is null,
                "拖动提交的顺序可从内存设置重新恢复，指针已释放");
            Capture(_window, "accounts-drag-committed");

            // 恢复同一 Fixture 的原顺序，后续 UI 套件仍使用原演示数据。
            var restore = vm.BeginReorderPreview(ListOrderScope.Accounts, first);
            Check(restore is not null && restore.Move(second, after: false), "排序验证可恢复原演示顺序");
            await restore!.CommitAsync();
            await SettleAsync();
            Check(vm.Items.Select(item => item.Account.Id).SequenceEqual(original), "排序验证结束恢复原账号顺序");
        }
        finally { commitPointer.Capture(null); }

        await VerifyGroupDragPreviewAsync();
        Check(App.Services is null, "真实拖动路由验证未建立产品服务容器或用户数据库");
    }

    private async Task VerifyGroupDragPreviewAsync()
    {
        var vm = _fixture.Projects;
        if (vm.Groups.Count(group => group.Id.HasValue) < 2)
        {
            // 拖动专项模式没有执行新增分组用例，只向内存 Fake 补一项。
            var extra = new ProjectGroup(Guid.NewGuid(), "拖动验证分组");
            _fixture.Groups.Groups.Add(extra.Id, extra);
            await vm.LoadAsync();
        }
        vm.SearchText = string.Empty;
        _fixture.Main.SelectedNav = _fixture.Main.NavigationItems.Single(nav => nav.Key == "Nav.Projects");
        await SettleAsync();
        var groups = vm.Groups.Where(group => group.Id.HasValue).Take(2).ToArray();
        Check(groups.Length == 2, "分组拖动验证至少有两个内存自建分组");
        var first = groups[0];
        var second = groups[1];
        var original = vm.Groups.Select(group => group.Id).ToArray();
        var view = _window.GetVisualDescendants().OfType<ProjectsView>().Single();
        var list = view.GetVisualDescendants().OfType<ListBox>()
            .Single(control => ListReorder.GetScope(control) == ListOrderScope.Groups);
        list.ScrollIntoView(vm.Groups.IndexOf(first));
        await SettleAsync();
        Check(vm.CanReorder(ListOrderScope.Groups, first), "真实分组列表已接入排序服务且当前可拖动");

        var pointer = new Pointer(79004, PointerType.Mouse, true);
        try
        {
            var row = DragGroupRow(list, first);
            DragPress(row, pointer, DragPoint(row, 0.25));
            await WaitForDragAsync(() => ReferenceEquals(pointer.Captured, list)
                && DragGroupItem(list, first).Classes.Contains("reorder-preview"),
                "分组长按进入拖动，外层 ListBoxItem 获得预览标记");
            await SettleAsync();
            var item = DragGroupItem(list, first);
            var inner = DragGroupRow(list, first);
            var surface = item.GetVisualDescendants().OfType<Border>()
                .Single(border => border.Name == "NavigationSurface");
            Check(!inner.Classes.Contains("reorder-preview"), "分组模板内层 Border 不再描出缩进的选中框");
            Check(surface.Bounds.Width > inner.Bounds.Width && surface.Bounds.Height > inner.Bounds.Height,
                "分组预览描边所在外层卡片包围模板内的拖动区域");
            Check(surface.Background is ISolidColorBrush background
                && Avalonia.Application.Current!.Resources["PrimarySoftBrush"] is ISolidColorBrush expectedBackground
                && background.Color == expectedBackground.Color,
                "分组外层卡片预览实际使用主色浅背景");
            Check(surface.BorderBrush is ISolidColorBrush border
                && Avalonia.Application.Current!.Resources["PrimaryBrush"] is ISolidColorBrush expectedBorder
                && border.Color == expectedBorder.Color,
                "分组外层卡片预览实际使用主色描边");

            DragMove(list, pointer, DragPoint(DragGroupRow(list, second), 0.8));
            await WaitForDragAsync(() => vm.Groups.IndexOf(first) > vm.Groups.IndexOf(second),
                "分组拖动实时预览新顺序");
            await SettleAsync();
            Check(DragGroupItem(list, first).Classes.Contains("reorder-preview")
                && !DragGroupRow(list, first).Classes.Contains("reorder-preview")
                && ReferenceEquals(pointer.Captured, list),
                "分组移动后外框仍附着源项，内框不高亮且保持指针捕获");
            Capture(_window, "groups-drag-preview");

            PressEscape(_window);
            await SettleAsync();
            Check(vm.Groups.Select(group => group.Id).SequenceEqual(original)
                && !DragGroupItem(list, first).Classes.Contains("reorder-preview")
                && pointer.Captured is null && _window.IsVisible,
                "分组 Escape 还原顺序、清除外框预览并释放指针捕获");
            await vm.LoadAsync();
            await SettleAsync();
            Check(vm.Groups.Select(group => group.Id).SequenceEqual(original),
                "取消分组拖动后重新加载仍保持原始顺序");
        }
        finally { pointer.Capture(null); }
    }

    private static Border DragAccountRow(ListBox list, AccountItemViewModel item)
        => list.GetVisualDescendants().OfType<Border>().Single(row => ListReorder.GetIsItem(row)
            && ReferenceEquals(row.DataContext, item)
            && row.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault() == list);

    private static Border DragGroupRow(ListBox list, ProjectGroupItemViewModel item)
        => list.GetVisualDescendants().OfType<Border>().Single(row => ListReorder.GetIsItem(row)
            && ReferenceEquals(row.DataContext, item)
            && row.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault() == list);

    private static ListBoxItem DragGroupItem(ListBox list, ProjectGroupItemViewModel item)
        => list.ContainerFromItem(item) as ListBoxItem
            ?? throw new InvalidOperationException("拖动测试分组尚未生成外层卡片。");

    private Point DragPoint(Control row, double heightRatio)
        => row.TranslatePoint(new Point(row.Bounds.Width * 0.35, row.Bounds.Height * heightRatio), _window)
            ?? throw new InvalidOperationException("拖动测试卡片不在验证窗口中。");

    private void DragPress(Control row, IPointer pointer, Point point)
        => row.RaiseEvent(new PointerPressedEventArgs(row, pointer, _window, point, DragTimestamp(),
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None, 1));

    private void DragMove(Control list, IPointer pointer, Point point)
        => list.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, list, pointer, _window, point,
            DragTimestamp(), new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other),
            KeyModifiers.None));

    private void DragRelease(Control list, IPointer pointer, Point point)
        => list.RaiseEvent(new PointerReleasedEventArgs(list, pointer, _window, point, DragTimestamp(),
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
            KeyModifiers.None, MouseButton.Left));

    private static ulong DragTimestamp() => (ulong)Environment.TickCount64;

    private async Task WaitForDragAsync(Func<bool> condition, string message)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(50);
        Check(condition(), message);
    }
}
