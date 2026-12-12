using GitBinder.Domain.Accounts;
using GitBinder.Domain.Projects;

namespace GitBinder.Domain.Services;

/// <summary>
/// 有效账号解析器。任何 Git 身份相关操作都必须经由它统一决策。
/// 规则：Global Mode > Project Binding > Default Account。
/// </summary>
public sealed class EffectiveAccountResolver
{
    private readonly IGlobalModeState _globalModeState;
    private readonly IBindingReader _bindingReader;
    private readonly IAccountReader _accountReader;

    public EffectiveAccountResolver(
        IGlobalModeState globalModeState,
        IBindingReader bindingReader,
        IAccountReader accountReader)
    {
        _globalModeState = globalModeState;
        _bindingReader = bindingReader;
        _accountReader = accountReader;
    }

    /// <summary>解析指定仓库路径的有效账号。</summary>
    public Account? Resolve(Project? project)
    {
        var id = _globalModeState.IsEnabled ? _globalModeState.GlobalAccountId
            : project is null ? null : _bindingReader.GetAccountIdByProject(project.Id);
        return ResolveEnabled(_accountReader, id);
    }

    private static Account? ResolveEnabled(IAccountReader accounts, Guid? id)
        => id is Guid key && accounts.GetById(key) is { Enabled: true } account ? account : accounts.GetDefault();

    /// <summary>克隆前尚无项目绑定：全局模式优先，否则使用用户明确选择的账号。</summary>
    public Account? ResolveForClone(Account selectedAccount)
        => _globalModeState.IsEnabled ? ResolveEnabled(_accountReader, _globalModeState.GlobalAccountId) : selectedAccount;

    /// <summary>解析原因描述码，供 GUI 展示 Status。</summary>
    public EffectiveReason ResolveReason(Project? project)
    {
        var global = _globalModeState.IsEnabled;
        return Reason(global, global || project is null ? null : _bindingReader.GetAccountIdByProject(project.Id));
    }

    private static EffectiveReason Reason(bool global, Guid? binding)
        => global ? EffectiveReason.GlobalMode : binding.HasValue ? EffectiveReason.Binding : EffectiveReason.Default;

    /// <summary>页面展示复用本轮账号和全局状态，实际认证仍使用实时解析入口。</summary>
    public DisplaySnapshot CaptureDisplaySnapshot(IReadOnlyList<Account> accounts)
    {
        var enabled = _globalModeState.IsEnabled;
        return new DisplaySnapshot(enabled, enabled ? _globalModeState.GlobalAccountId : null, accounts);
    }

    public sealed class DisplaySnapshot
    {
        private readonly bool _global;
        private readonly Guid? _globalId;
        private readonly DisplayAccounts _accounts;
        internal DisplaySnapshot(bool enabled, Guid? globalId, IReadOnlyList<Account> accounts)
        {
            _global = enabled;
            _globalId = globalId;
            _accounts = new DisplayAccounts(accounts);
        }

        public Account? GetBoundAccount(Guid? accountId) => accountId is Guid id ? _accounts.GetById(id) : null;

        public (Account? Account, EffectiveReason Reason) Resolve(Guid? boundAccountId)
            => (ResolveEnabled(_accounts, _global ? _globalId : boundAccountId), Reason(_global, boundAccountId));
    }

    private sealed class DisplayAccounts(IReadOnlyList<Account> accounts) : IAccountReader
    {
        private readonly Dictionary<Guid, Account> _byId = accounts.ToDictionary(account => account.Id);
        private readonly Account? _default = accounts.FirstOrDefault(account => account.IsDefault && account.Enabled);
        public Account? GetById(Guid id) => _byId.GetValueOrDefault(id);
        public Account? GetDefault() => _default;
    }
}

/// <summary>有效账号来源。</summary>
public enum EffectiveReason
{
    GlobalMode,
    Binding,
    Default,
}

/// <summary>Global Mode 状态读取。</summary>
public interface IGlobalModeState
{
    bool IsEnabled { get; }
    Guid? GlobalAccountId { get; }
}

/// <summary>绑定关系读取。</summary>
public interface IBindingReader
{
    Guid? GetAccountIdByProject(Guid projectId);
}

/// <summary>账号读取。</summary>
public interface IAccountReader
{
    Account? GetById(Guid id);
    Account? GetDefault();
}
