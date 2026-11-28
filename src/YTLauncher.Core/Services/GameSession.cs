using System.Diagnostics;
using System.Text;

namespace YTLauncher.Core.Services;

/// <summary>一次游戏进程的封装：转发输出、监听退出、支持强杀。</summary>
public sealed class GameSession : IDisposable
{
    private Process? _process;

    public event Action<string>? OutputReceived;
    public event Action<int>? Exited;

    public bool IsRunning => _process is { HasExited: false };
    public int ProcessId => _process?.Id ?? -1;

    public void Start(string javaPath, IEnumerable<string> arguments, string workingDirectory)
    {
        if (IsRunning) throw new InvalidOperationException("游戏已经在运行");

        var psi = new ProcessStartInfo(javaPath)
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

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) OutputReceived?.Invoke(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) OutputReceived?.Invoke(e.Data); };
        process.Exited += (_, _) =>
        {
            // Exited 触发时异步输出可能还没读完，WaitForExit 会把缓冲区刷干净，
            // 否则崩溃分析会漏掉最后几行（往往正是根因）
            try
            {
                process.WaitForExit();
            }
            catch (InvalidOperationException)
            {
                // 进程已被释放
            }

            Exited?.Invoke(process.ExitCode);
        };

        if (!process.Start()) throw new InvalidOperationException("无法启动 Java 进程");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;
    }

    public void Kill()
    {
        try
        {
            if (IsRunning) _process!.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        _process?.Dispose();
        _process = null;
    }
}
