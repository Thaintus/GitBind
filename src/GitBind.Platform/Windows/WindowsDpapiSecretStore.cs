using System.Security.Cryptography;
using System.Runtime.Versioning;
using System.Text;
using GitBind.Application.Security;

namespace GitBind.Platform.Windows;

/// <summary>
/// 基于 DPAPI (CurrentUser) 的机密存储。
/// 密文写入磁盘，明文永不落盘。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDpapiSecretStore : ISecretStore
{
    private readonly string _storageDirectory;

    public WindowsDpapiSecretStore(string storageDirectory)
    {
        _storageDirectory = storageDirectory;
    }

    public Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        var path = GetPath(key);
        // SecretId 包含账号层级，首次保存时必须创建密文文件的完整父目录。
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var plainBytes = Encoding.UTF8.GetBytes(value);
        byte[] protectedBytes;
        try { protectedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(plainBytes); }
        File.WriteAllBytes(path, protectedBytes);

        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        var path = GetPath(key);
        if (!File.Exists(path))
        {
            return Task.FromResult<string?>(null);
        }

        var protectedBytes = File.ReadAllBytes(path);
        var plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
        try { return Task.FromResult<string?>(Encoding.UTF8.GetString(plainBytes)); }
        finally { CryptographicOperations.ZeroMemory(plainBytes); }
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        var path = GetPath(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(string key)
    {
        // 兼容 gitbinder/account/<id>/https。数据库中的标识只能指向凭据目录下的子路径。
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Contains(':') || key.Split('/', '\\').Any(part =>
                part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ')))
            throw new ArgumentException("Invalid secret identifier.", nameof(key));
        return Path.Combine(_storageDirectory, key.Replace('/', Path.DirectorySeparatorChar) + ".bin");
    }
}
