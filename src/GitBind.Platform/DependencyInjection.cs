using GitBind.Application.Common;
using GitBind.Application.Security;
using GitBind.Platform.Windows;
using GitBind.Platform.MacOS;
using GitBind.Platform.Linux;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.Versioning;

namespace GitBind.Platform;

/// <summary>
/// Platform 层依赖注入注册（Windows / macOS / Linux 按运行时选择）。
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPlatform(this IServiceCollection services, IApplicationDataPath? dataPath = null)
    {
        // 数据库和凭据必须使用同一次路径选择，不能在启动中途重新判断旧版目录。
        services.AddSingleton<IApplicationDataPath>(dataPath ?? PlatformPaths.CreateApplicationDataPath());
        services.AddSingleton<ISecretStore>(sp => CreateSecretStore(sp.GetRequiredService<IApplicationDataPath>()));
        if (OperatingSystem.IsWindows())
        {
            AddWindowsPlatformServices(services);
        }
        else if (OperatingSystem.IsMacOS())
        {
            AddMacPlatformServices(services);
        }
        else if (OperatingSystem.IsLinux())
        {
            AddLinuxPlatformServices(services);
        }
        else
        {
            throw new PlatformNotSupportedException("GitBind currently supports Windows, macOS and Linux.");
        }

        return services;
    }

    // 独立凭据助手直接使用与桌面端相同的工厂，不需要构建整个服务容器。
    public static ISecretStore CreateSecretStore(IApplicationDataPath dataPath)
    {
        if (OperatingSystem.IsWindows()) return new WindowsDpapiSecretStore(Path.Combine(dataPath.DataDirectory, "secrets"));
        if (OperatingSystem.IsMacOS()) return new MacKeychainSecretStore();
        if (OperatingSystem.IsLinux()) return new LinuxSecretServiceStore();
        throw new PlatformNotSupportedException("GitBind currently supports Windows, macOS and Linux.");
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsPlatformServices(IServiceCollection services)
    {
        services.AddSingleton<IPathNormalizer, WindowsPathNormalizer>();
        services.AddSingleton<IShellService, WindowsShellService>();
        services.AddSingleton<IPrivateKeyImporter, WindowsPrivateKeyImporter>();
    }

    [SupportedOSPlatform("macos")]
    private static void AddMacPlatformServices(IServiceCollection services)
    {
        services.AddSingleton<IPathNormalizer, MacPathNormalizer>();
        services.AddSingleton<IShellService, MacShellService>();
        services.AddSingleton<IPrivateKeyImporter, MacPrivateKeyImporter>();
    }

    [SupportedOSPlatform("linux")]
    private static void AddLinuxPlatformServices(IServiceCollection services)
    {
        services.AddSingleton<IPathNormalizer, LinuxPathNormalizer>();
        services.AddSingleton<IShellService, LinuxShellService>();
        services.AddSingleton<IPrivateKeyImporter, LinuxPrivateKeyImporter>();
    }
}
