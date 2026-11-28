using System.IO;
using System.Windows;
using YTLauncher.Core.Services;
using System.Windows.Threading;

namespace YTLauncher.App;

public partial class App : Application
{
    /// <summary>
    /// 崩溃日志优先写在启动器 exe 同目录（引导器通过 YT_LAUNCHER_HOME 传入）；
    /// 目录不可写时退回 %APPDATA%\YTLauncher。
    /// </summary>
    private static readonly string LogDir = ResolveLogDir();

    private static readonly string CrashLogPath = Path.Combine(LogDir, "crash.log");

    private static string ResolveLogDir()
    {
        var home = Environment.GetEnvironmentVariable("YT_LAUNCHER_HOME");

        if (!string.IsNullOrWhiteSpace(home))
        {
            try
            {
                var probe = Path.Combine(home, ".yt-write-test");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return home;
            }
            catch (Exception)
            {
                // 只读目录（比如 Program Files）就退回 AppData
            }
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YTLauncher");
    }

    private static bool _reported;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var settings = LauncherSettings.Load();
            UI.ThemeManager.Apply(settings.AccentColor, settings.ThemeMode);
        }
        catch (Exception)
        {
            // 主题加载失败就用默认
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            WriteLog("AppDomain", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteLog("Task", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("UI", e.Exception);

        // 只弹一次，避免异常风暴刷屏
        if (!_reported)
        {
            _reported = true;

            var detail = e.Exception.Message;
            var inner = e.Exception.InnerException;

            while (inner != null)
            {
                detail += "\n→ " + inner.Message;
                inner = inner.InnerException;
            }

            var full = e.Exception.ToString();

            try
            {
                System.Windows.Clipboard.SetText(full);
            }
            catch (Exception)
            {
                // 剪贴板偶尔会失败，不影响记录
            }

            MessageBox.Show(
                $"启动器遇到一个错误，已经记到日志里：\n{CrashLogPath}\n\n{detail}\n\n" +
                "完整错误信息已复制到剪贴板（含堆栈），可以直接粘贴发给开发者。",
                "YT Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        e.Handled = true;

        // 主窗口没起来（比如 XAML 解析失败）就退出，避免进程一直挂着占住 exe
        if (MainWindow is null || !MainWindow.IsLoaded)
            Shutdown(1);
    }

    private static void WriteLog(string source, Exception? ex)
    {
        if (ex is null) return;

        try
        {
            Directory.CreateDirectory(LogDir);
            File.AppendAllText(CrashLogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // 写日志失败就算了，不能让异常处理本身再抛
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
