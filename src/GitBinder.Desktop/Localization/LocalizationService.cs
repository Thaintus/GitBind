using System.ComponentModel;
using System.Globalization;
using GitBinder.Application.Common;

namespace GitBinder.Desktop.Localization;

/// <summary>
/// 本地化服务实现。支持 zh-CN 与 en-US 动态切换。
/// 通过实现 INotifyPropertyChanged 的索引器，使 XAML 绑定能在语言切换后自动刷新。
/// </summary>
public sealed class LocalizationService : ILocalizationService, INotifyPropertyChanged
{
    public static LocalizationService Instance { get; private set; } = null!;

    private static readonly CultureInfo ZhCn = new("zh-CN");
    private static readonly CultureInfo EnUs = new("en-US");

    public CultureInfo CurrentCulture { get; private set; } = ZhCn;

    public IReadOnlyList<CultureInfo> SupportedCultures { get; } = [ZhCn, EnUs];

    public event EventHandler? CultureChanged;

    public event PropertyChangedEventHandler? PropertyChanged;

    public LocalizationService() => Instance = this;

    /// <summary>索引器，供 XAML 绑定 {Binding [Key]} 使用。</summary>
    public string this[string key] => GetString(key);

    public string GetString(string key)
    {
        if (key is null)
        {
            return string.Empty;
        }

        // 直接查只读资源，切换语言时不用复制整张表或清空正在读取的字典。
        if (CurrentCulture.Name == EnUs.Name && StringsEnUs.Resources.TryGetValue(key, out var value))
        {
            return value;
        }

        // 回退到 zh-CN，再回退到 key。
        if (StringsZhCn.Resources.TryGetValue(key, out var zh))
        {
            return zh;
        }

        return key;
    }

    public string GetString(string key, params object[] args)
    {
        var template = GetString(key);
        // DomainError.Arguments 的静态类型是 IReadOnlyList<string>，传给 params 时会被
        // 包装成单个 object，展开领域参数，避免显示 System.String[] 或丢失后续占位符
        if (args is [IReadOnlyList<string> errorArguments])
        {
            args = errorArguments as string[] ?? errorArguments.ToArray();
        }
        if (args.Length == 0)
        {
            return template;
        }

        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            // 资源占位符与参数数量不匹配时保留安全模板，不能让错误提示再次抛错
            return template;
        }
    }

    public Task SetCultureAsync(CultureInfo culture, CancellationToken ct = default)
    {
        var next = culture.Name == EnUs.Name || culture.Name == ZhCn.Name ? culture : ZhCn;
        if (CurrentCulture.Name == next.Name) return Task.CompletedTask;
        CurrentCulture = next;

        CultureChanged?.Invoke(this, EventArgs.Empty);
        // Avalonia 的反射索引器绑定按 CLR 属性名 Item 判断刷新，不使用 WPF 的 Item[]。
        // 通知真实属性名，确保已创建的窗口文案也随语言切换更新。
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        return Task.CompletedTask;
    }
}
