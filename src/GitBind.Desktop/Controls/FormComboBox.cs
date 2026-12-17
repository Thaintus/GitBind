using Avalonia.Controls;
using Avalonia.Input;

namespace GitBind.Desktop.Controls;

/// <summary>下拉框收起后将滚轮留给外层列表，避免滚动页面时误改即时保存的选项。</summary>
public sealed class FormComboBox : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsDropDownOpen)
            base.OnPointerWheelChanged(e);
    }
}
