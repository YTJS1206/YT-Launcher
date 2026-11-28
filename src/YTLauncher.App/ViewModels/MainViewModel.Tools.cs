using System.IO;
using System.IO.Compression;
using System.Windows;

namespace YTLauncher.App.ViewModels;

public sealed partial class MainViewModel
{
    private string _toolsOutput = "这里会显示工具执行的结果。";
    public string ToolsOutput
    {
        get => _toolsOutput;
        set => Set(ref _toolsOutput, value);
    }

    private bool _toolsBusy;
    public bool ToolsBusy
    {
        get => _toolsBusy;
        set => Set(ref _toolsBusy, value);
    }

    public string ToolsGameRoot => _installer.Root;

    private static string LauncherDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YTLauncher");

    private string InstanceDir(string name) => Path.Combine(_installer.Root, "instances",
        SelectedVersion?.Id ?? "", name);

    private string SavesDir => SelectedVersion is null
        ? Path.Combine(_installer.Root, "saves")
        : InstanceDir("saves");

    private Task OpenLogsFolderAsync()
    {
        try
        {
            Directory.CreateDirectory(LauncherDir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", LauncherDir)
            {
                UseShellExecute = true
            });
            ToolsOutput = "已打开启动器目录：" + LauncherDir;
        }
        catch (Exception ex)
        {
            ToolsOutput = "打开目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    private Task OpenScreenshotsAsync()
    {
        var dir = SelectedVersion is null
            ? Path.Combine(_installer.Root, "screenshots")
            : InstanceDir("screenshots");

        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", dir)
            {
                UseShellExecute = true
            });
            ToolsOutput = "已打开截图目录：" + dir;
        }
        catch (Exception ex)
        {
            ToolsOutput = "打开截图目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    /// <summary>把当前实例的存档打包成 zip 放到 backups 目录。</summary>
    private async Task BackupSavesAsync()
    {
        if (ToolsBusy) return;

        var saves = SavesDir;
        if (!Directory.Exists(saves) || Directory.GetDirectories(saves).Length == 0)
        {
            ToolsOutput = "当前实例没有存档可备份：" + saves;
            return;
        }

        ToolsBusy = true;
        try
        {
            ToolsOutput = "正在打包存档…";
            var backups = Path.Combine(_installer.Root, "backups");
            Directory.CreateDirectory(backups);

            var name = $"saves-{SelectedVersion?.Id ?? "global"}-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            var target = Path.Combine(backups, name);

            await Task.Run(() => ZipFile.CreateFromDirectory(saves, target, CompressionLevel.Fastest, false));

            ToolsOutput = $"存档已备份：{target}（{new FileInfo(target).Length / 1024d / 1024d:0.0} MB）";
            AppendLog("备份存档：" + target);
        }
        catch (Exception ex)
        {
            ToolsOutput = "备份失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            ToolsBusy = false;
        }
    }

    /// <summary>清理游戏目录里的缓存与旧日志。</summary>
    private async Task CleanCacheAsync()
    {
        if (ToolsBusy) return;

        ToolsBusy = true;
        try
        {
            var removed = 0L;
            var count = 0;

            void CleanFolder(string dir, string pattern)
            {
                if (!Directory.Exists(dir)) return;
                foreach (var file in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
                {
                    try
                    {
                        var size = new FileInfo(file).Length;
                        File.Delete(file);
                        removed += size;
                        count++;
                    }
                    catch (Exception) { }
                }
            }

            await Task.Run(() =>
            {
                CleanFolder(Path.Combine(_installer.Root, "downloads"), "*");
                CleanFolder(LauncherDir, "*.log");
                CleanFolder(Path.Combine(_installer.Root, "logs"), "*.log.gz");
            });

            ToolsOutput = $"已清理 {count} 个文件，释放 {removed / 1024d / 1024d:0.0} MB";
            AppendLog(ToolsOutput);
        }
        catch (Exception ex)
        {
            ToolsOutput = "清理失败：" + ex.Message;
        }
        finally
        {
            ToolsBusy = false;
        }
    }

    /// <summary>扫描最新日志，找报错行做摘要。</summary>
    private async Task AnalyzeLogsAsync()
    {
        if (ToolsBusy) return;

        ToolsBusy = true;
        try
        {
            ToolsOutput = "正在分析日志…";

            var result = await Task.Run(() =>
            {
                var candidates = new List<string>();

                var logsDir = Path.Combine(_installer.Root, "logs");
                if (Directory.Exists(logsDir))
                {
                    candidates.AddRange(Directory.EnumerateFiles(logsDir, "*.log")
                        .OrderByDescending(File.GetLastWriteTime).Take(3));
                }

                var crashDir = Path.Combine(LauncherDir, "crash-reports");
                if (Directory.Exists(crashDir))
                    candidates.AddRange(Directory.EnumerateFiles(crashDir, "*.txt")
                        .OrderByDescending(File.GetLastWriteTime).Take(3));

                if (candidates.Count == 0) return "没有找到游戏日志（先启动一次游戏再来分析）。";

                var builder = new System.Text.StringBuilder();
                foreach (var file in candidates)
                {
                    var lines = File.ReadAllLines(file);
                    var errors = lines.Where(l =>
                        l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("Exception", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("Caused by", StringComparison.OrdinalIgnoreCase)).Take(6).ToList();

                    builder.AppendLine(Path.GetFileName(file) + $"（{lines.Length} 行，{errors.Count} 条可疑）");
                    foreach (var line in errors) builder.AppendLine("  " + line.Trim());
                    builder.AppendLine();
                }

                return builder.ToString().TrimEnd();
            });

            ToolsOutput = result;
        }
        catch (Exception ex)
        {
            ToolsOutput = "日志分析失败：" + ex.Message;
        }
        finally
        {
            ToolsBusy = false;
        }
    }
}
