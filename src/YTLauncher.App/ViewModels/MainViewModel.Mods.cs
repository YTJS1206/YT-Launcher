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
    // Mods 相关（partial：字段和属性仍在 MainViewModel.cs）
    private async Task LoadModsAsync()
    {
        if (SelectedVersion is null)
        {
            Mods.Clear();
            ModsHeader = "先在「版本」页选一个版本";
            return;
        }

        var dir = ModsDir;
        List<ModInfo> items;
        try
        {
            items = await Task.Run(() => ModScanner.Scan(dir));
        }
        catch (Exception ex)
        {
            Status = "扫描模组失败：" + ex.Message;
            AppendLog(ex.ToString());
            return;
        }

        Mods.Clear();
        foreach (var info in items)
            Mods.Add(new ModItem(info, ToggleModAsync, RemoveModAsync));

        // 同一个 modId 出现多个文件，标出来避免玩家装重
        var duplicates = items
            .Where(i => !string.IsNullOrEmpty(i.Id))
            .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var mod in Mods)
            mod.IsDuplicate = duplicates.Contains(mod.Info.Id);

        var state = Directory.Exists(dir) ? "" : "（目录还没创建，启动一次会自动建）";
        ModsHeader = $"{SelectedVersion.Id} · {items.Count} 个模组{state}";
    }

    private async Task ToggleModAsync(ModItem item)
    {
        try
        {
            ModManager.Toggle(item.Info.FilePath);
        }
        catch (Exception ex)
        {
            Status = "操作失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await LoadModsAsync();
    }

    private Task OpenModsFolderAsync()
    {
        try
        {
            Directory.CreateDirectory(ModsDir);
            Process.Start(new ProcessStartInfo("explorer.exe", ModsDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = "打开 mods 目录失败：" + ex.Message;
        }

        return Task.CompletedTask;
    }

    private void ClearSearch()
    {
        SearchResults.Clear();
        HasSearchResults = false;
    }

    /// <summary>切换分类/来源后自动刷一页内容，页面不会空着。</summary>
    private void RefreshContent()
    {
        if (!IsContentCategory) return;
        _ = LoadDefaultContentAsync();
    }

    /// <summary>拉一页热门内容（不输关键词也能下载）。</summary>
    private async Task LoadDefaultContentAsync()
    {
        if (IsBusy) return;

        if (_downloadType == "world" && _downloadSource != "curseforge" && !SearchBothSources)
        {
            ClearSearch();
            ContentHint = "世界内容只有 CurseForge 提供：先切到 CurseForge，并在设置里填好 API Key";
            return;
        }

        if (_downloadSource == "curseforge" && string.IsNullOrWhiteSpace(_settings.CurseForgeApiKey))
        {
            ClearSearch();
            ContentHint = "CurseForge 需要 API Key：设置 → 下载与账号里填写（console.curseforge.com 免费申请）";
            return;
        }

        IsBusy = true;
        ContentHint = "正在加载热门内容…";

        try
        {
            var (game, loader, index) = DownloadFilters();

            SearchResults.Clear();
            _searchOffset = 0;

            var useCurseForge = _downloadSource == "curseforge" || SearchBothSources;
            var useModrinth = _downloadSource != "curseforge";
            var query = string.IsNullOrWhiteSpace(ModrinthQuery) ? "" : ModrinthQuery;

            if (useModrinth)
            {
                var (hits, total) = await _modrinth.SearchAsync(query, game, loader, _downloadType, 20, 0, index);
                FillModrinthResults(hits);
                _searchTotal = total;
                ContentHint = total > 0 ? $"Modrinth 共 {total} 个结果 · 已显示 {SearchResults.Count} 个" : "Modrinth 没有拿到内容";
            }

            if (useCurseForge && !string.IsNullOrWhiteSpace(_settings.CurseForgeApiKey))
            {
                var cf = new CurseForgeService(_settings.CurseForgeApiKey!);
                var projects = await cf.SearchAsync(query, _downloadType, game, loader);

                foreach (var project in projects.Take(20))
                {
                    SearchResults.Add(new DownloadItem("curseforge", project.Id.ToString(),
                        project.Name,
                        $"{project.Author} · {project.Downloads / 1000d:0}k 下载",
                        project.Summary, InstallDownloadAsync));
                }

                if (SearchBothSources)
                    ContentHint = SearchResults.Count > 0
                        ? $"全部来源 · 已显示 {SearchResults.Count} 个（Modrinth {_searchTotal} 个 / CurseForge {projects.Count} 个）"
                        : "两个来源都没有拿到内容";
            }
            else if (useCurseForge && SearchBothSources)
            {
                ContentHint += "（没填 CurseForge API Key，只显示了 Modrinth）";
            }

            HasSearchResults = SearchResults.Count > 0;
        }
        catch (Exception ex)
        {
            ContentHint = "加载失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void FillModrinthResults(IEnumerable<ModrinthProject> hits)
    {
        foreach (var hit in hits)
        {
            var stats = hit.Downloads >= 1_000_000
                ? $"{hit.Author} · {hit.Downloads / 1_000_000d:0.0}M 下载"
                : $"{hit.Author} · {hit.Downloads / 1000d:0}k 下载";

            var updated = FormatUpdated(hit.Updated);
            if (updated.Length > 0) stats += " · " + updated;

            var tag = hit.Versions is { Count: > 0 }
                ? hit.Versions[0] + (hit.Versions.Count > 1 ? " 等" : "")
                : "Modrinth";

            SearchResults.Add(new DownloadItem("modrinth", hit.Id, hit.Title, stats,
                hit.Description, InstallDownloadAsync, hit.IconUrl, tag));
        }
    }

    private static string FormatUpdated(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso) || !DateTimeOffset.TryParse(iso, out var time)) return "";

        var days = (DateTimeOffset.Now - time.ToLocalTime()).TotalDays;
        if (days < 1) return "今天更新";
        if (days < 30) return $"{(int)days} 天前更新";
        if (days < 365) return $"{(int)(days / 30)} 个月前更新";
        return $"{(int)(days / 365)} 年前更新";
    }

    /// <summary>加载更多（追加下一页）。</summary>
    private async Task LoadMoreAsync()
    {
        if (IsBusy || SearchResults.Count >= _searchTotal) return;

        IsBusy = true;
        try
        {
            var (game, loader, index) = DownloadFilters();
            var query = string.IsNullOrWhiteSpace(ModrinthQuery) ? "" : ModrinthQuery;
            _searchOffset += 20;

            var (hits, total) = await _modrinth.SearchAsync(query, game, loader, _downloadType, 20, _searchOffset, index);
            FillModrinthResults(hits);
            _searchTotal = total;
            ContentHint = $"共 {total} 个结果 · 已显示 {SearchResults.Count} 个";
        }
        catch (Exception ex)
        {
            ContentHint = "加载更多失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SearchModsAsync()
    {
        if (string.IsNullOrWhiteSpace(ModrinthQuery))
        {
            await LoadDefaultContentAsync();
            return;
        }

        var (game, loader, index) = DownloadFilters();

        if (_downloadType == "world" && _downloadSource != "curseforge" && !SearchBothSources)
        {
            Status = "世界下载只有 CurseForge 有，请先切到 CurseForge";
            return;
        }

        IsBusy = true;
        Status = _downloadSource == "curseforge" ? "正在搜索 CurseForge…" : "正在搜索 Modrinth…";

        try
        {
            SearchResults.Clear();

            var useCurseForge = _downloadSource == "curseforge" || SearchBothSources;
            var useModrinth = _downloadSource != "curseforge";

            if (useCurseForge && !string.IsNullOrWhiteSpace(_settings.CurseForgeApiKey))
            {
                var cf = new CurseForgeService(_settings.CurseForgeApiKey!);
                var projects = await cf.SearchAsync(ModrinthQuery, _downloadType, game, loader);

                foreach (var project in projects.Take(20))
                {
                    SearchResults.Add(new DownloadItem("curseforge", project.Id.ToString(),
                        project.Name,
                        $"{project.Author} · {project.Downloads / 1000d:0}k 下载",
                        project.Summary, InstallDownloadAsync));
                }
            }

            if (!useModrinth) return;

            SearchResults.Clear();
            _searchOffset = 0;
            var (hits, total) = await _modrinth.SearchAsync(ModrinthQuery, game, loader, _downloadType, 20, 0, index);
            FillModrinthResults(hits);
            _searchTotal = total;

            HasSearchResults = SearchResults.Count > 0;
            ContentHint = SearchResults.Count == 0
                ? $"没有找到匹配 {game ?? "当前版本"} 的内容"
                : $"搜索「{ModrinthQuery}」· 找到 {total} 个，显示前 {SearchResults.Count} 个";
            Status = ContentHint;
        }
        catch (Exception ex)
        {
            Status = "搜索失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task InstallDownloadAsync(DownloadItem item)
    {
        if (_downloadType == "modpack")
        {
            await InstallModpackFromDownloadAsync(item);
            return;
        }

        if (SelectedVersion is null)
        {
            Status = "先在「版本」页选一个版本，再安装内容";
            ContentHint = "先在「版本」页选一个版本，内容会装到该版本的目录里";
            return;
        }

        if (_downloadType == "mod")
        {
            var existing = new ModIndex(ModsDir).FilesOfProject(item.ProjectId);
            if (existing.Count > 0)
            {
                var answer = MessageBox.Show(
                    $"这个模组已经装过（{existing[0]}），继续会再放一份进去。\n要继续吗？",
                    "重复模组", MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (answer != MessageBoxResult.Yes) return;
            }
        }

        var (game, loader) = InstanceTarget();
        IsBusy = true;

        try
        {
            Directory.CreateDirectory(ModsDir);

            if (item.Source == "curseforge")
            {
                await InstallCurseForgeAsync(item, game, loader);
                return;
            }

            Status = $"正在查询 {item.Title} 的版本…";

            if (_downloadType != "mod")
            {
                var packVersions = await _modrinth.GetVersionsAsync(item.ProjectId, game, null);
                var packVersion = packVersions.FirstOrDefault(v => v.VersionType == "release")
                                  ?? packVersions.FirstOrDefault()
                                  ?? throw new InvalidOperationException($"这个项目没有适合 {game} 的版本");

                var dest = Path.Combine(ContentDir(_downloadType), packVersion.Files[0].SafeFileName);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

                using var downloader = new FileDownloader();
                await downloader.DownloadAsync(packVersion.Files[0].Url, dest, packVersion.Files[0].Sha1);

                Status = $"已下载 {item.Title} {packVersion.VersionNumber}";
                AppendLog($"下载到 {dest}");
                return;
            }

            var versions = await _modrinth.GetVersionsAsync(item.ProjectId, game, loader);
            var version = versions.FirstOrDefault(v => v.VersionType == "release") ?? versions.FirstOrDefault();

            if (version is null)
                throw new InvalidOperationException($"这个模组没有适合 {game} 的版本");

            // 声明为 incompatible 的前置如果本地已装，直接拦下
            var installedIndex = new ModIndex(ModsDir);
            foreach (var dep in version.Dependencies.Where(d =>
                         d.DependencyType == "incompatible" && !string.IsNullOrEmpty(d.ProjectId)))
            {
                var clash = installedIndex.FilesOfProject(dep.ProjectId!);
                if (clash.Count == 0) continue;

                MessageBox.Show(
                    $"{item.Title} 与已安装的模组冲突（项目 {dep.ProjectId}，文件 {clash[0]}）。\n已取消安装。",
                    "模组冲突", MessageBoxButton.OK, MessageBoxImage.Warning);

                Status = $"检测到冲突，已取消安装 {item.Title}";
                return;
            }

            var downloaded = await DownloadModVersionAsync(version, item.ProjectId, new HashSet<string>(), 0);
            await LoadModsAsync();

            Status = $"已安装 {item.Title} {version.VersionNumber}（{downloaded} 个文件）";
            AppendLog($"modrinth 安装 {version.Id}：{downloaded} 个文件");
        }
        catch (Exception ex)
        {
            Status = "安装模组失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<int> DownloadModVersionAsync(ModrinthVersion version, string projectId,
        HashSet<string> visited, int depth)
    {
        var count = 0;

        using var downloader = new FileDownloader();
        var index = new ModIndex(ModsDir);

        foreach (var file in version.Files)
        {
            var dest = Path.Combine(ModsDir, file.SafeFileName);
            await downloader.DownloadAsync(file.Url, dest, file.Sha1, null);
            index.Record(file.SafeFileName, new ModRef("modrinth", projectId, version.Id));
            count++;
        }

        if (depth >= 2) return count;

        var (game, loader) = InstanceTarget();
        foreach (var dep in version.Dependencies.Where(d =>
                     d.DependencyType == "required" && !string.IsNullOrEmpty(d.ProjectId)))
        {
            if (!visited.Add(dep.ProjectId!)) continue;

            try
            {
                var versions = await _modrinth.GetVersionsAsync(dep.ProjectId!, game, loader);
                var depVersion = versions.FirstOrDefault(v => v.VersionType == "release") ?? versions.FirstOrDefault();
                if (depVersion is null) continue;

                AppendLog($"安装前置：{dep.ProjectId}");
                count += await DownloadModVersionAsync(depVersion, dep.ProjectId!, visited, depth + 1);
            }
            catch (Exception ex)
            {
                AppendLog($"前置 {dep.ProjectId} 安装失败：{ex.Message}");
            }
        }

        return count;
    }

    private (string? Game, string? Loader) InstanceTarget()
    {
        if (SelectedVersion is null) return (null, null);

        var id = SelectedVersion.Id;
        var jsonPath = _installer.VersionJsonPath(id);
        if (File.Exists(jsonPath))
        {
            var version = ManifestClient.ReadLocal(jsonPath);
            var game = version.ClientVersionId ?? version.Id;
            var loader = version.Loader?.ToLowerInvariant();

            if (string.IsNullOrEmpty(loader))
            {
                var type = version.Type?.ToLowerInvariant();
                loader = type is "release" or "snapshot" or "old_beta" or "old_alpha" or "modpack"
                    ? null
                    : type;
            }

            return (game, loader);
        }

        return (id, null);
    }

    private async Task RemoveModAsync(ModItem item)
    {
        var answer = MessageBox.Show(
            $"删除 {item.Info.FileName}？\n删掉之后要重新下载才能恢复。",
            "删除模组", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        try
        {
            ModManager.Delete(item.Info.FilePath);

            new ModIndex(ModsDir).Forget(item.Info.FileName);
            Status = $"已删除 {item.Info.FileName}";
            AppendLog($"删除模组：{item.Info.FilePath}");
        }
        catch (Exception ex)
        {
            Status = "删除失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await LoadModsAsync();
    }
    /// <summary>从 Modrinth 下载 .mrpack 并导入成新实例。</summary>
    private async Task InstallModpackFromDownloadAsync(DownloadItem item)
    {
        if (item.Source == "curseforge")
        {
            Status = "CurseForge 整合包暂不支持一键安装，请到网页下载 .mrpack 后拖进启动器";
            ContentHint = Status;
            return;
        }

        string? temp = null;
        try
        {
            IsBusy = true;
            Status = $"正在准备 {item.Title}…";
            ContentHint = "正在获取整合包版本…";

            var versions = await _modrinth.GetVersionsAsync(item.ProjectId, null, null);
            var version = versions.FirstOrDefault(v => v.VersionType == "release") ?? versions.FirstOrDefault()
                          ?? throw new InvalidOperationException("这个整合包没有可下载的版本");
            var file = version.Files.FirstOrDefault()
                       ?? throw new InvalidOperationException("整合包缺少下载文件");

            temp = Path.Combine(Path.GetTempPath(), "YTLauncher-" + file.SafeFileName);
            Status = $"正在下载整合包 {version.VersionNumber}（{file.Size / 1024d / 1024d:0.0} MB）…";

            using (var downloader = new FileDownloader())
                await downloader.DownloadAsync(file.Url, temp, file.Sha1);
        }
        catch (Exception ex)
        {
            Status = "整合包下载失败：" + ex.Message;
            ContentHint = Status;
            AppendLog(ex.ToString());
            return;
        }
        finally
        {
            IsBusy = false;
        }

        try
        {
            ContentHint = "正在导入整合包…";
            await ImportModpackFromFileAsync(temp);
        }
        catch (Exception ex)
        {
            Status = "整合包导入失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            try { if (temp is not null) File.Delete(temp); } catch (Exception) { }
        }
    }
}