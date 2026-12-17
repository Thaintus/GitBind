using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace GitBind.Desktop.Controls;

/// <summary>三个列表共用输入和清空交互。直接绑定页面的筛选状态，不复制集合。</summary>
public partial class ListSearchBar : UserControl
{
    public static readonly StyledProperty<string> HintProperty =
        AvaloniaProperty.Register<ListSearchBar, string>(nameof(Hint), string.Empty);

    public string Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public ListSearchBar() => InitializeComponent();

    // 清空按钮随查询消失前先归还焦点，下一次输入可直接开始。
    private void OnClearClick(object? sender, RoutedEventArgs e) => Query.Focus();
}
