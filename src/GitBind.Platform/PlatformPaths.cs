using GitBind.Application.Common;
using GitBind.Platform.MacOS;
using GitBind.Platform.Linux;
using GitBind.Platform.Windows;

namespace GitBind.Platform;

/// <summary>桌面程序和独立 Credential Helper 使用相同的数据根目录。</summary>
public static class PlatformPaths
{
    /// <summary>新用户使用 GitBind。旧用户继续使用原库及其同目录的密钥和凭据，不搬移或合并数据。</summary>
    public static (string DataDirectory, string DatabasePath) ResolveDataPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var directory = Path.Combine(root, "GitBind");
        var database = Path.Combine(directory, "gitbind.db");
        if (!DatabaseExists(database))
        {
            var legacyDirectory = Path.Combine(root, "GitBinder");
            var legacyDatabase = Path.Combine(legacyDirectory, "gitbinder.db");
            if (DatabaseExists(legacyDatabase))
            {
                return (legacyDirectory, legacyDatabase);
            }
        }

        return (directory, database);
    }

    // 仅在文件确实不存在时切换路径。访问被拒绝等错误不能被当成首次启动。
    private static bool DatabaseExists(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    public static IApplicationDataPath CreateApplicationDataPath()
    {
        if (OperatingSystem.IsWindows()) return new WindowsApplicationDataPath();
        if (OperatingSystem.IsMacOS()) return new MacApplicationDataPath();
        if (OperatingSystem.IsLinux()) return new LinuxApplicationDataPath();
        throw new PlatformNotSupportedException("GitBind currently supports Windows, macOS and Linux.");
    }
}
