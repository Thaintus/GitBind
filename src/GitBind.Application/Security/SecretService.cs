using GitBind.Application.Security;

namespace GitBind.Application.Security;

/// <summary>
/// Secret 应用服务：为账号 HTTPS Credential / SSH Passphrase 生成 Secret Id 并读写机密。
/// </summary>
public sealed class SecretService
{
    private readonly ISecretStore _secretStore;

    public SecretService(ISecretStore secretStore)
    {
        _secretStore = secretStore;
    }

    /// <summary>持久化标识与已存账号及系统凭据关联，产品更名后保持不变。</summary>
    public static string BuildSecretId(Guid accountId, string kind)
        => $"gitbinder/account/{accountId}/{kind}";

    public Task SetAsync(string secretId, string value, CancellationToken ct = default)
        => _secretStore.SetAsync(secretId, value, ct);

    public Task<string?> GetAsync(string secretId, CancellationToken ct = default)
        => _secretStore.GetAsync(secretId, ct);

    public Task DeleteAsync(string secretId, CancellationToken ct = default)
        => _secretStore.DeleteAsync(secretId, ct);
}
