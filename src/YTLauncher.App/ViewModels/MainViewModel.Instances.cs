using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using YTLauncher.App.UI;
using YTLauncher.Core;
using YTLauncher.Core.Models;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed partial class MainViewModel
{
    // Instances 相关（partial：字段和属性仍在 MainViewModel.cs）
    private async Task LoadInstancesAsync()
    {
        var keepId = SelectedInstance?.Info.Id;
        var list = await Task.Run(() => _instances.List());

        Instances.Clear();
        foreach (var info in list) Instances.Add(new InstanceItem(info));

        InstancesHeader = $"{list.Count} 个实例 · {_instances.InstancesDir}";
        SelectedInstance = Instances.FirstOrDefault(i => i.Info.Id == keepId)
                           ?? Instances.FirstOrDefault();
    }

    private void LoadInstanceSettings(InstanceItem? item)
    {
        if (item is null) return;

        var settings = _instances.Load(item.Info.Id);
        InstanceMemory = settings.MaxMemoryMb ?? _settings.MaxMemoryMb;
        InstanceWidth = settings.WindowWidth ?? _settings.WindowWidth;
        InstanceHeight = settings.WindowHeight ?? _settings.WindowHeight;
        InstanceFullscreen = settings.Fullscreen ?? _settings.Fullscreen;
        InstanceJvmArgs = settings.JvmArgs ?? "";
        InstanceGameArgs = settings.GameArgs ?? "";
    }

    private Task SaveInstanceSettingsAsync()
    {
        if (SelectedInstance is null)
        {
            Status = "先选一个实例";
            return Task.CompletedTask;
        }

        var settings = new InstanceSettings(
            InstanceMemory, InstanceWidth, InstanceHeight, InstanceFullscreen,
            string.IsNullOrWhiteSpace(InstanceJvmArgs) ? null : InstanceJvmArgs,
            string.IsNullOrWhiteSpace(InstanceGameArgs) ? null : InstanceGameArgs);

        _instances.Save(SelectedInstance.Info.Id, settings);
        _instances.EnsureLayout(SelectedInstance.Info.Id);
        _ = LoadInstancesAsync();

        Status = $"实例「{SelectedInstance.Info.Id}」的设置已保存";
        return Task.CompletedTask;
    }

    private async Task LoadInstanceContentAsync(InstanceItem? item)
    {
        try
        {
            await LoadInstanceContentCoreAsync(item);
        }
        catch (Exception ex)
        {
            Status = "读取实例内容失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    private async Task LoadInstanceContentCoreAsync(InstanceItem? item)
    {
        ResourcePacks.Clear();
        ShaderPacks.Clear();
        Saves.Clear();
        Backups.Clear();
        if (item is null) return;

        var dir = item.Info.Dir;

        var packs = await Task.Run(() => PackManager.Scan(Path.Combine(dir, "resourcepacks")));
        foreach (var pack in packs)
            ResourcePacks.Add(new PackEntryItem(pack, ToggleResourcePackAsync));

        var shaders = await Task.Run(() => PackManager.Scan(Path.Combine(dir, "shaderpacks")));
        foreach (var shader in shaders)
            ShaderPacks.Add(new PackEntryItem(shader, ToggleShaderPackAsync));

        var saves = await Task.Run(() => SaveManager.Scan(Path.Combine(dir, "saves")));
        foreach (var save in saves)
            Saves.Add(new SaveEntryItem(save, BackupSaveAsync, RemoveSaveAsync, OpenSaveNbtAsync));

        var backups = await Task.Run(() => BackupArchive.List(Path.Combine(dir, "backups")));
        foreach (var backup in backups)
            Backups.Add(new BackupEntryItem(backup, RestoreBackupAsync));
    }

    private async Task ToggleResourcePackAsync(PackEntryItem item)
    {
        try
        {
            PackManager.Toggle(item.Entry.Path);
        }
        catch (Exception ex)
        {
            Status = "操作失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await RefreshInstanceContentAsync();
    }

    private async Task RestoreBackupAsync(BackupEntryItem item)
    {
        if (SelectedInstance is null) return;

        var answer = MessageBox.Show(
            $"把 {item.FileName} 还原到存档目录？\n已有同名存档时会另存为带时间的名字。",
            "恢复存档", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        try
        {
            var savesDir = Path.Combine(SelectedInstance.Info.Dir, "saves");
            var name = await Task.Run(() => BackupArchive.Restore(item.Entry.Path, savesDir));
            Status = $"已还原存档 {name}";
            AppendLog($"恢复存档：{item.Entry.Path} → {name}");
        }
        catch (Exception ex)
        {
            Status = "恢复存档失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await RefreshInstanceContentAsync();
    }

    /// <summary>导出成 Modrinth 的 .mrpack（模组带下载地址和 sha1，其余进 overrides）。</summary>
    public async Task ExportMrpackAsync(string outputPath)
    {
        if (SelectedInstance is null)
        {
            Status = "先在左侧选一个实例";
            return;
        }

        try
        {
            var instanceId = SelectedInstance.Title;
            var (overrideMods, overrideBytes) = MrpackExporter.CountOverrideMods(_installer.Root, instanceId);

            if (overrideMods > 0)
            {
                var mb = overrideBytes / 1024d / 1024d;
                var answer = MessageBox.Show(
                    $"有 {overrideMods} 个模组无法追溯下载来源（例如来自 CurseForge 或手动放入），" +
                    $"将被原样打包进 overrides，约 {mb:0.0} MB。\n\n" +
                    "这样导出会把模组文件本体一起分发，分享前请确认符合这些模组的授权条款。\n\n继续导出吗？",
                    "导出 .mrpack", MessageBoxButton.YesNo, MessageBoxImage.Warning);

                if (answer != MessageBoxResult.Yes) return;
            }

            Status = "正在生成 .mrpack…";
            var version = _installer.LoadMerged(instanceId)
                          ?? throw new InvalidOperationException("实例的版本配置读不出来，先重新安装这个版本");
            var modrinth = new ModrinthService();

            var result = await MrpackExporter.ExportAsync(_installer.Root, instanceId, outputPath, version, modrinth);

            Status = result.OverrideMods == 0
                ? $"已导出 .mrpack：{Path.GetFileName(outputPath)}"
                : $"已导出：{result.LinkedFiles} 个模组带下载地址，{result.OverrideMods} 个打进 overrides";

            AppendLog($"导出 mrpack：{outputPath}（可追溯 {result.LinkedFiles}，overrides {result.OverrideMods}）");
        }
        catch (Exception ex)
        {
            Status = "导出 .mrpack 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    /// <summary>导入 .zip 实例包（配合「导出实例」使用）。</summary>
    public async Task ImportInstanceAsync(string path)
    {
        if (IsBusy)
        {
            Status = "正在忙，稍后再导入";
            return;
        }

        IsBusy = true;
        try
        {
            Status = "正在导入实例…";
            var result = await Task.Run(() => InstanceImporter.Import(path, _installer.Root));

            LoadLocalVersions();
            var item = Versions.FirstOrDefault(v => v.Id == result.Id);
            if (item is not null) SelectedVersion = item;

            await LoadInstancesAsync();
            Status = $"实例 {result.Id} 已导入（{result.Files} 个文件）";
            AppendLog($"导入实例：{path} → {result.Id}");
        }
        catch (Exception ex)
        {
            Status = "导入实例失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportInstanceAsync()
    {
        if (SelectedInstance is null)
        {
            Status = "先选一个实例";
            return;
        }

        if (IsBusy)
        {
            Status = "正在忙，稍后再导出";
            return;
        }

        IsBusy = true;
        try
        {
            Status = "正在导出实例…";
            var exports = Path.Combine(_installer.Root, "exports");
            var dir = SelectedInstance.Info.Dir;
            var name = SelectedInstance.Info.Id;

            var file = await Task.Run(() => InstanceExporter.Export(_installer.Root, name, exports));
            Status = "已导出：" + Path.GetFileName(file);
            AppendLog($"导出实例：{file}");

            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Status = "导出失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RemoveSaveAsync(SaveEntryItem item)
    {
        var answer = MessageBox.Show(
            $"删除存档「{item.Name}」？\n这个操作不能撤销，建议先备份。",
            "删除存档", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        try
        {
            Directory.Delete(item.Entry.Path, recursive: true);
            Status = $"已删除存档 {item.Name}";
            AppendLog($"删除存档：{item.Entry.Path}");
        }
        catch (Exception ex)
        {
            Status = "删除存档失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await RefreshInstanceContentAsync();
    }

    private async Task OpenSaveNbtAsync(SaveEntryItem item)
    {
        var level = Path.Combine(item.Entry.Path, "level.dat");
        if (!File.Exists(level))
        {
            Status = "这个存档没有 level.dat";
            return;
        }

        try
        {
            var text = await Task.Run(() => NbtReader.Describe(level));
            var window = new Views.NbtWindow(item.Name + " - level.dat", text)
            {
                Owner = Application.Current.MainWindow
            };
            window.Show();
        }
        catch (Exception ex)
        {
            Status = "读取 NBT 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    private async Task BackupSaveAsync(SaveEntryItem item)
    {
        if (SelectedInstance is null) return;

        try
        {
            var backups = Path.Combine(SelectedInstance.Info.Dir, "backups");
            var file = await Task.Run(() => SaveManager.Backup(item.Entry.Path, backups));
            Status = $"已备份到 {Path.GetFileName(file)}";
            AppendLog($"存档备份：{file}");
        }
        catch (Exception ex)
        {
            Status = "备份失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    private Task OpenSubDirAsync(string sub)
    {
        if (SelectedInstance is null)
        {
            Status = "先选一个实例";
            return Task.CompletedTask;
        }

        try
        {
            var dir = Path.Combine(SelectedInstance.Info.Dir, sub);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = "打开目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    private Task OpenInstanceDirAsync()
    {
        if (SelectedInstance is null)
        {
            Status = "先选一个实例";
            return Task.CompletedTask;
        }

        try
        {
            _instances.EnsureLayout(SelectedInstance.Info.Id);
            Process.Start(new ProcessStartInfo("explorer.exe", SelectedInstance.Info.Dir)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Status = "打开目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    private Task OpenInstanceFolderAsync()
    {
        if (SelectedVersion is null)
        {
            Status = "请先选择一个版本";
            return Task.CompletedTask;
        }

        try
        {
            var dir = Path.Combine(_installer.Root, "instances", SelectedVersion.Id);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = "打开实例目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    private async Task RefreshInstanceContentAsync()
    {
        await LoadInstanceContentAsync(SelectedInstance);
        await LoadInstancesAsync();
    }
}
