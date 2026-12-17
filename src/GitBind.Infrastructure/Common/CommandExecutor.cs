using System.Diagnostics;
using System.Buffers;
using System.Text;
using GitBind.Application.Common;

namespace GitBind.Infrastructure.Common;

/// <summary>
/// 命令执行器实现，使用参数数组避免 Shell 注入，统一处理 stdout/stderr/exit code/超时。
/// </summary>
public sealed class CommandExecutor : ICommandExecutor
{
    private readonly TimeSpan _defaultTimeout;

    public CommandExecutor(TimeSpan? defaultTimeout = null)
    {
        _defaultTimeout = defaultTimeout ?? TimeSpan.FromSeconds(60);
    }

    public Task<CommandResult> ExecuteAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        CancellationToken cancellationToken = default)
        => ExecuteCoreAsync(executable, arguments, workingDirectory, null, cancellationToken);

    public Task<CommandResult> ExecuteWithOptionsAsync(string executable, IReadOnlyList<string> arguments,
        string? workingDirectory, CommandExecutionOptions options, CancellationToken cancellationToken = default)
        => ExecuteCoreAsync(executable, arguments, workingDirectory, options, cancellationToken);

    private async Task<CommandResult> ExecuteCoreAsync(string executable, IReadOnlyList<string> arguments,
        string? workingDirectory, CommandExecutionOptions? options, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDirectory ?? string.Empty,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }
        if (options is not null)
        {
            foreach (var pair in options.Environment)
            {
                if (pair.Value is null) startInfo.Environment.Remove(pair.Key);
                else startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        var started = false;
        Task<string>? stdout = null;
        Task<string>? stderr = null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!process.Start())
            {
                return new CommandResult
                {
                    ExitCode = -1,
                    StdErr = "Failed to start process.",
                };
            }
            started = true;

            // 并发读取原始文本，不按行重写换行符，保留 Git 配置的 NUL 分隔和多行值
            stdout = options?.DiscardStandardOutput == true
                ? DrainOutputAsync(process.StandardOutput.BaseStream)
                : process.StandardOutput.ReadToEndAsync();
            stderr = options?.DiscardStandardOutput == true
                ? ReadTransferDiagnosticsAsync(process.StandardError)
                : process.StandardError.ReadToEndAsync();
            process.StandardInput.Close();

            await Task.WhenAll(process.WaitForExitAsync(), stdout, stderr)
                .WaitAsync(options?.Timeout ?? _defaultTimeout, cancellationToken).ConfigureAwait(false);

            return new CommandResult
            {
                ExitCode = process.ExitCode,
                StdOut = await stdout,
                StdErr = await stderr,
            };
        }
        catch (Exception ex)
        {
            // 启动后的读写异常同样要结束本次进程，不能把仍在写仓库的任务遗留在后台
            var stopped = !started || await StopAndWaitAsync(process, stdout, stderr).ConfigureAwait(false);
            return new CommandResult
            {
                ExitCode = -1,
                TerminationUnconfirmed = !stopped,
                StdErr = !stopped ? "Command termination could not be confirmed." : ex switch
                {
                    OperationCanceledException or TimeoutException =>
                        cancellationToken.IsCancellationRequested ? "Command cancelled." : "Command timed out.",
                    _ => ex.Message,
                },
            };
        }
        finally
        {
            // 手动读取的管道在进程及取消清理收尾后释放，不能在 Kill 前关闭。
            if (stdout is not null) process.StandardOutput.Dispose();
            if (stderr is not null) process.StandardError.Dispose();
        }
    }

    private static async Task<string> DrainOutputAsync(Stream stream)
    {
        // 只需要退出状态时也要持续读取，避免子进程写满管道而阻塞。
        await stream.CopyToAsync(Stream.Null, 8192).ConfigureAwait(false);
        return string.Empty;
    }

    private static async Task<string> ReadTransferDiagnosticsAsync(StreamReader reader)
    {
        // 保留最初的连接诊断和最终失败原因。后半段循环写入，持续排空进度输出，不按行分配。
        const int half = 8192;
        const int limit = 2 * half;
        var buffer = ArrayPool<char>.Shared.Rent(limit);
        try
        {
            var end = 0;
            var wrapped = false;
            while (true)
            {
                var start = end == limit ? half : end;
                var count = await reader.ReadAsync(buffer.AsMemory(start, limit - start)).ConfigureAwait(false);
                if (count == 0) break;
                if (start != end) wrapped = true;
                end = start + count;
            }

            if (!wrapped) return new string(buffer, 0, end);
            return string.Concat(buffer.AsSpan(0, half), "\n...\n",
                buffer.AsSpan(end, limit - end), buffer.AsSpan(half, end - half));
        }
        finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
    }

    private static async Task<bool> StopAndWaitAsync(Process process, Task? stdout, Task? stderr)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            // Kill 是异步终止请求，等待退出和输出收尾后调用方才能释放仓库占用与临时配置
            await Task.WhenAll(process.WaitForExitAsync(), stdout ?? Task.CompletedTask,
                stderr ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            return true;
        }
        catch
        {
            // 清理异常不能覆盖原异常，但必须明确标记未确认退出，避免误报已正常取消
            return false;
        }
    }
}
