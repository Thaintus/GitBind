using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using GitBinder.Desktop.ViewModels;

namespace GitBinder.Desktop;

/// <summary>
/// 按类型直接创建导航页面，仅复用包含项目卡片的视图。
/// </summary>
public class ViewLocator : IDataTemplate
{
    private readonly ConditionalWeakTable<ProjectsViewModel, Views.ProjectsView> _projectViews = new();

    public Control? Build(object? param) => param switch
    {
        null => null,
        DashboardViewModel => new Views.DashboardView(),
        AccountsViewModel => new Views.AccountsView(),
        PlatformsViewModel => new Views.PlatformsView(),
        ProjectsViewModel projects => _projectViews.GetValue(projects, static _ => new Views.ProjectsView()),
        SettingsViewModel => new Views.SettingsView(),
        _ => new TextBlock { Text = "Not Found: " + param.GetType().FullName?.Replace("ViewModel", "View") },
    };

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}
