using System.Diagnostics;
using System.Text;

namespace YTLauncher.Core.Services;

/// <summary>跑一个外部进程并转发输出，用于 Forge/NeoForge 安装器这类命令行工具。</summary>
public static class ProcessRunner
{
    public static async Task<int> RunAsync(string fileName, IEnumerable<string> arguments,
        string workingDirectory, Action<string>? onOutput = null, CancellationToken ct = default,
        TimeSpan? timeout = null)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in arguments) psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onOutput?.Invoke(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onOutput?.Invoke(e.Data); };

        if (!process.Start())
            throw new InvalidOperationException($"无法启动进程：{fileName}");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // 取消或超时都要真的把子进程杀掉，否则 java 安装器会在后台继续写版本目录
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout is { } t && t > TimeSpan.Zero) cts.CancelAfter(t);

        using var registration = cts.Token.Register(() =>
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // 进程可能刚好自己退出，忽略
            }
        });

        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (Exception) { }

            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException($"进程运行超过 {timeout?.TotalSeconds:0} 秒：{fileName}");
        }

        // WaitForExitAsync 不保证异步输出回调都跑完，补一次同步等待把最后几行刷出来
        process.WaitForExit();
        return process.ExitCode;
    }
}
