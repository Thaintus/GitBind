using CommunityToolkit.Mvvm.Input;

namespace GitBind.Desktop.ViewModels;

/// <summary>搜索栏的编译绑定只依赖查询与计数，不接触具体条目或集合。</summary>
public interface IListSearch
{
    string SearchText { get; set; }
    bool HasSearchText { get; }
    string VisibleCountLabel { get; }
    IRelayCommand ClearSearchCommand { get; }
}

/// <summary>已加载列表的本地包含匹配；不区分大小写，不解释正则或通配符。</summary>
internal static class ListSearch
{
    public static bool Matches(string query, params ReadOnlySpan<string?> fields)
    {
        foreach (var field in fields)
            if (field?.Contains(query, StringComparison.OrdinalIgnoreCase) is true) return true;
        return false;
    }
}
