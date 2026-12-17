using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GitBind.Desktop.ViewModels;

namespace GitBind.Desktop.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private async void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } button || string.IsNullOrWhiteSpace(path)
            || DataContext is not SettingsViewModel viewModel) return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                viewModel.ReportCopyFailed();
                return;
            }
            await clipboard.SetTextAsync(path);
        }
        catch (Exception)
        {
            viewModel.ReportCopyFailed();
            return;
        }

        // 在原按钮内确认，不抢焦点。快速重复点击仍可复制，但不叠加延时任务。
        if (!Equals(button.Tag, path) || button.Classes.Contains("copied")) return;
        button.Classes.Add("copied");
        await Task.Delay(1500);
        button.Classes.Remove("copied");
    }

    private async void OnProjectLinkClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel viewModel) return;
        try
        {
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null && await launcher.LaunchUriAsync(viewModel.ProjectUri)) return;
        }
        catch (Exception)
        {
            // 系统未配置浏览器或启动失败时给出可读提示，不传播平台异常。
        }
        viewModel.ReportProjectOpenFailed();
    }
}
