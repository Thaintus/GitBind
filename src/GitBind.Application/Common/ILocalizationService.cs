using System.Globalization;
using GitBind.Domain.Common;

namespace GitBind.Application.Common;

/// <summary>
/// 本地化服务，所有用户可见文本统一经过此服务。
/// </summary>
public interface ILocalizationService
{
    CultureInfo CurrentCulture { get; }

    IReadOnlyList<CultureInfo> SupportedCultures { get; }

    string GetString(string key);

    string GetString(string key, params object[] args);

    event EventHandler? CultureChanged;

    Task SetCultureAsync(CultureInfo culture, CancellationToken ct = default);

    /// <summary>为本地化目的格式化资源键（等价于 GetString(key, args)）。</summary>
    string Format(string key, params object[] args) => GetString(key, args);

    /// <summary>展开领域错误的展示参数，避免把整个集合当成一个占位符。技术详情不参与格式化。</summary>
    string Format(DomainError error) => GetString(error.Code, error.Arguments as string[] ?? error.Arguments.ToArray());
}
