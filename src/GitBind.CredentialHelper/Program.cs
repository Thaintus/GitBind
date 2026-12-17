using GitBind.Infrastructure.Persistence;
using GitBind.Platform;

namespace GitBind.CredentialHelper;

/// <summary>
/// Git Credential Helper：实现 Git Credential Protocol，从 Secret Store 提供 HTTPS 认证数据。
/// 用法（由 GUI 写入仓库 config）：
///   credential.helper = "!&lt;绝对路径&gt;/gitbind-credential[.exe] --account-id &lt;账号 Id&gt;"
/// 指定账号时不按主机或默认账号回退，确保认证与当前选中的账号一致。
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // 凭据由 GUI 管理，Git 回调 store/erase 时无需初始化服务或触碰数据库。
        var operation = args.FirstOrDefault(arg => arg is "get" or "store" or "erase") ?? "get";
        if (operation != "get") return 0;

        try
        {
            var host = ReadHost();
            if (!TryGetAccountId(args, out var accountId)) return 0;

            var dataPath = PlatformPaths.CreateApplicationDataPath();
            if (!File.Exists(dataPath.DatabasePath)) return 0;
            var accounts = new AccountRepository(new DatabaseContext(dataPath.DatabasePath, readOnly: true));
            if (accounts.FindHttpsCredential(accountId, host) is not { } match) return 0;

            var secretStore = DependencyInjection.CreateSecretStore(dataPath);
            var credential = await secretStore.GetAsync(match.SecretId);
            // 协议按行传输。拒绝包含分隔符的值，避免意外输出额外字段。
            if (credential is null || match.Username.AsSpan().ContainsAny('\r', '\n', '\0')
                || credential.AsSpan().ContainsAny('\r', '\n', '\0')) return 0;
            Console.Write("username=");
            Console.WriteLine(match.Username);
            Console.Write("password=");
            Console.WriteLine(credential);
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("gitbind-credential: Unable to read credentials.");
            return 1;
        }
    }

    private static string ReadHost()
    {
        // 读到请求末尾，仅保留用于账号匹配的 host。
        var host = string.Empty;
        string? line;
        while ((line = Console.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                break;
            }

            var idx = line.IndexOf('=');
            if (idx > 0 && line.AsSpan(0, idx).Trim().Equals("host", StringComparison.OrdinalIgnoreCase))
            {
                host = line[(idx + 1)..].Trim();
            }
        }

        return host;
    }

    private static bool TryGetAccountId(IReadOnlyList<string> args, out Guid? accountId)
    {
        // 明确指定的 ID 即使无效也不回退到其他账号。兼容早期通过环境变量指定账号的配置。
        accountId = null;
        var raw = Environment.GetEnvironmentVariable("GITBIND_ACCOUNT_ID")
            ?? Environment.GetEnvironmentVariable("GITBINDER_ACCOUNT_ID");
        for (var index = 0; index < args.Count; index++)
        {
            if (!string.Equals(args[index], "--account-id", StringComparison.OrdinalIgnoreCase)) continue;
            if (index + 1 == args.Count) return false;
            raw = args[index + 1];
            break;
        }
        if (raw is null) return true;
        if (!Guid.TryParse(raw, out var id)) return false;
        accountId = id;
        return true;
    }
}
