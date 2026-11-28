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
    // Modpacks 相关（partial：字段和属性仍在 MainViewModel.cs）
    public async Task ImportModpackFromFileAsync(string path)
    {
        if (IsBusy)
        {
            Status = "正在忙，稍后再导入";
            return;
        }

        if (!path.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
        {
            Status = "目前只支持 Modrinth 的 .mrpack 整合包";
            return;
        }

        IsBusy = true;
        Progress = 0;
        _cts = new CancellationTokenSource();

        try
        {
            Status = "正在解析整合包…";
            var info = ModpackParser.TryParseMrpack(path)
                       ?? throw new InvalidDataException("不是有效的 .mrpack");

            if (string.IsNullOrEmpty(info.GameVersion))
                throw new InvalidDataException("整合包没有写游戏版本");

            var parentEntry = Versions.FirstOrDefault(v => v.Id == info.GameVersion)?.Entry
                              ?? throw new InvalidOperationException($"找不到原版 {info.GameVersion}");

            var progress = new Progress<InstallProgress>(p2 =>
            {
                Progress = p2.Percent;
                Status = $"{p2.Phase}：{p2.Message}";
            });

            VersionDetail parent;
            if (_installer.IsInstalled(info.GameVersion))
            {
                parent = ManifestClient.ReadLocal(_installer.VersionJsonPath(info.GameVersion));
            }
            else
            {
                parent = await _installer.InstallAsync(parentEntry, progress, _cts.Token);
                var item2 = Versions.FirstOrDefault(v => v.Id == info.GameVersion);
                if (item2 is not null) item2.Installed = true;
            }

            LoaderMetaService? loaderService = null;
            string? loaderVersion = null;

            if (info.Dependencies.TryGetValue("fabric-loader", out var fabricVersion))
            {
                loaderService = LoaderMetaService.Fabric;
                loaderVersion = fabricVersion;
            }
            else if (info.Dependencies.TryGetValue("quilt-loader", out var quiltVersion))
            {
                loaderService = LoaderMetaService.Quilt;
                loaderVersion = quiltVersion;
            }
            else if (info.Dependencies.ContainsKey("forge") || info.Dependencies.ContainsKey("neoforge"))
            {
                throw new NotSupportedException("Forge / NeoForge 整合包暂不支持，先支持 Fabric / Quilt 包");
            }

            if (loaderService is null || string.IsNullOrEmpty(loaderVersion))
                throw new InvalidOperationException("整合包没有写加载器版本");

            Status = $"正在准备 {loaderService.Name} {loaderVersion}…";
            var profile = await loaderService.GetProfileAsync(info.GameVersion, loaderVersion, _cts.Token);

            var merged = VersionMerger.Merge(profile, parent);
            merged.Id = MakeInstanceId(info);
            merged.Type = "modpack";
            merged.Loader = loaderService.Name.ToLowerInvariant();

            await _installer.SaveMergedVersionAsync(merged, _cts.Token);
            await _installer.InstallMergedLibrariesAsync(merged, progress, _cts.Token);

            var instanceDir = Path.Combine(_installer.Root, "instances", merged.Id);
            foreach (var sub in new[] { "mods", "resourcepacks", "shaderpacks", "saves" })
                Directory.CreateDirectory(Path.Combine(instanceDir, sub));

            var files = info.Files.Where(f => f.ClientEnv != "unsupported").ToList();
            var done = 0;

            using (var downloader = new FileDownloader())
            {
                foreach (var file in files)
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    var dest = SafeJoin(instanceDir, file.Path);
                    if (dest is null) continue;

                    await downloader.DownloadAsync(file.Url, dest, file.Sha1, null, _cts.Token);
                    done++;
                    Progress = files.Count == 0 ? 100 : done * 100.0 / files.Count;
                    Status = $"下载整合包文件 {done}/{files.Count}";
                }
            }

            // 覆盖文件：client-overrides 优先于 overrides
            var overrides = ModpackExtractor.ExtractOverrides(path, instanceDir);
            AppendLog($"覆盖文件 {overrides} 个");

            // 补完成标记
            await File.WriteAllTextAsync(
                Path.Combine(_installer.VersionDir(merged.Id), ".complete"),
                DateTimeOffset.Now.ToString("O"), _cts.Token);

            var entry = new VersionEntry
            {
                Id = merged.Id,
                Type = "modpack",
                Url = "",
                ReleaseTime = DateTimeOffset.Now
            };

            var duplicate = Versions.FirstOrDefault(v => v.Id == merged.Id);
            if (duplicate is not null)
            {
                duplicate.Installed = true;
                SelectedVersion = duplicate;
            }
            else
            {
                Versions.Insert(0, new VersionItem(entry, true));
                SelectedVersion = Versions[0];
            }
            UpdateCounts();
            NotifyHomeChanged();

            Status = $"整合包「{info.Name}」已导入（{done} 个文件）";
            AppendLog($"导入整合包 {info.Name} {info.VersionId} → {merged.Id}");
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = "导入整合包失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private static string MakeInstanceId(ModpackInfo info)
    {
        var raw = $"{info.Name}-{info.VersionId}".Trim();
        var chars = raw.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-').ToArray();
        var id = new string(chars).Trim('-');

        if (string.IsNullOrWhiteSpace(id)) id = "modpack-" + DateTime.Now.ToString("yyyyMMddHHmm");
        return id.Length > 48 ? id[..48] : id;
    }

    private static string? SafeJoin(string root, string relative)
    {
        var fullRoot = Path.GetFullPath(root);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar)) fullRoot += Path.DirectorySeparatorChar;

        var dest = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        return dest.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) ? dest : null;
    }
}
