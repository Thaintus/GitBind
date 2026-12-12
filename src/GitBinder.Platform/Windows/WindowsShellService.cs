using System.Diagnostics;
using GitBinder.Application.Common;

namespace GitBinder.Platform.Windows;

/// <summary>
/// Windows Shell 服务实现。
/// </summary>
public sealed class WindowsShellService : IShellService
{
    public void OpenDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true,
            };
            startInfo.ArgumentList.Add(Path.GetFullPath(path));
            Process.Start(startInfo)?.Dispose();
        }
    }

    public void OpenTerminal(string path)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            WorkingDirectory = Directory.Exists(path) ? path : string.Empty,
            UseShellExecute = true,
        };
        Process.Start(startInfo)?.Dispose();
    }

    // 选择器由 Avalonia 提供。
    public Task<string?> PickDirectoryAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
    public Task<string?> PickFileAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
}
