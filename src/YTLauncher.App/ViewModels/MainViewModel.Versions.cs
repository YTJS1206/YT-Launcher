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
    // Versions 相关（partial：字段和属性仍在 MainViewModel.cs）
    private bool _versionsLoading;
    private bool _manifestRefreshing;
    public bool IsVersionsLoading
    {
        get => _versionsLoading;
        private set => Set(ref _versionsLoading, value);
    }

    private string? _versionsError;
    public bool HasVersionError => !string.IsNullOrEmpty(_versionsError);
    public string VersionsErrorText => _versionsError ?? "";

    public bool HasNoVersionResults => !_versionsLoading && !HasVersionError && Versions.Count == 0;

    public ICommand RetryVersionsCommand { get; private set; } = null!;

    private async Task LoadVersionsAsync() => await LoadVersionsCoreAsync(forceRefresh: false);

    /// <summary>用户点「刷新 / 重试」时强制联网。</summary>
    private async Task ForceRefreshVersionsAsync() => await LoadVersionsCoreAsync(forceRefresh: true);

    private async Task LoadVersionsCoreAsync(bool forceRefresh)
    {
        // 注意：IsBusy 的判断必须在 IsVersionsLoading 置位之前，否则早退会把加载态永久留在界面上
        if (IsBusy) return;

        IsVersionsLoading = true;
        SetVersionsError(null);
        IsBusy = true;
        Status = "正在获取版本清单…";
        try
        {
            VersionManifest? manifest = null;

            if (!forceRefresh)
                manifest = await Task.Run(TryReadManifestCache);

            if (manifest is null)
            {
                manifest = await LoadManifestWithRetryAsync();
                SaveManifestCache(manifest);
            }
            else
            {
                AppendLog("版本清单：使用本地缓存（后台会尝试更新）");
                _ = RefreshManifestInBackgroundAsync(manifest);
            }

            FillVersions(manifest);

            Status = $"版本清单已加载（最新正式版 {manifest.Latest?.Release}）";
            AppendLog($"版本清单：{Versions.Count} 个版本");
        }
        catch (Exception ex)
        {
            Status = "获取版本清单失败：" + ex.Message;
            SetVersionsError("连不上版本清单服务器，检查网络后重试。\n" + ex.Message);
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            IsVersionsLoading = false;
            OnPropertyChanged(nameof(HasNoVersionResults));
        }
    }

    /// <summary>把清单填进列表。批量填充时挂起视图刷新，避免 925 次分组重排。</summary>
    private bool VersionFilter(object o) => o is VersionItem item && Matches(item);

    /// <summary>下载页「版本」下拉：全部 + 最近 80 个正式版/预览版。</summary>
    private void FillGameVersionOptions()
    {
        GameVersionOptions.Clear();
        GameVersionOptions.Add("全部");

        foreach (var item in Versions.Take(80))
            GameVersionOptions.Add(item.Id);

        if (!GameVersionOptions.Contains(SelectedGameVersion)) SelectedGameVersion = "全部";
    }

    private void FillVersions(VersionManifest manifest)
    {
        var localIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var completeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (Directory.Exists(_installer.VersionsDir))
            {
                foreach (var dir in Directory.EnumerateDirectories(_installer.VersionsDir))
                {
                    var id = Path.GetFileName(dir);
                    localIds.Add(id);
                    if (File.Exists(Path.Combine(dir, ".complete"))) completeIds.Add(id);
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        // 填充期间先摘掉过滤与分组，避免 925 次 Add 每次都触发分组重排；
        // 不能用 DeferRefresh：Clear 会移除当前项，CollectionView 在延迟刷新期间改当前项会抛异常
        VersionsView.Filter = null;
        VersionsView.GroupDescriptions.Clear();
        VersionsView.SortDescriptions.Clear();

        try
        {
            Versions.Clear();

            foreach (var entry in manifest.Versions)
            {
                // 目录不存在 = 一定没装；有 .complete 标记直接算装好；
                // 只有“目录在但缺标记”的老版本才做完整检查，避免对 925 项逐个探测文件
                var installed = completeIds.Contains(entry.Id) ||
                                (localIds.Contains(entry.Id) && _installer.IsInstalled(entry.Id));

                Versions.Add(new VersionItem(entry, installed));
            }
        }
        finally
        {
            VersionsView.Filter = VersionFilter;
        }

        LoadLocalVersions();
        RefreshRecentVersions();
        ApplyVersionGrouping();

        NotifyHomeChanged();
        SelectedVersion ??= Versions.FirstOrDefault(v => v.Id == _settings.LastVersionId)
                            ?? Versions.FirstOrDefault(v => v.Id == manifest.Latest?.Release);

        LatestRelease = Versions.FirstOrDefault(v => v.Entry.Type == "release");
        LatestSnapshot = Versions.FirstOrDefault(v => v.Entry.Type == "snapshot");

        FillGameVersionOptions();
        InstalledVersionsView.Refresh();

        UpdateCounts();
    }

    /// <summary>后台静默拉一次新清单，和缓存不同才重填列表；失败不影响首屏。</summary>
    private async Task RefreshManifestInBackgroundAsync(VersionManifest cached)
    {
        if (_manifestRefreshing) return;
        _manifestRefreshing = true;

        try
        {
            var fresh = await LoadManifestWithRetryAsync();
            SaveManifestCache(fresh);

            if (!string.Equals(fresh.Latest?.Release, cached.Latest?.Release, StringComparison.OrdinalIgnoreCase)
                || fresh.Versions.Count != cached.Versions.Count)
            {
                AppendLog($"版本清单已更新：最新正式版 {fresh.Latest?.Release}");
                if (!IsBusy) FillVersions(fresh);
            }
        }
        catch (Exception)
        {
            // 后台刷新失败就继续用缓存，不打扰用户
        }
        finally
        {
            _manifestRefreshing = false;
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions ManifestJsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web);

    private static string ManifestCachePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YTLauncher");
            return Path.Combine(dir, "manifest-cache.json");
        }
    }

    private static VersionManifest? TryReadManifestCache()
    {
        try
        {
            var path = ManifestCachePath;
            if (!File.Exists(path)) return null;
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromDays(7)) return null;

            var json = File.ReadAllText(path);
            return System.Text.Json.JsonSerializer.Deserialize<VersionManifest>(json, ManifestJsonOptions);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void SaveManifestCache(VersionManifest manifest)
    {
        try
        {
            var path = ManifestCachePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                System.Text.Json.JsonSerializer.Serialize(manifest, ManifestJsonOptions));
        }
        catch (Exception)
        {
            // 缓存写不进去不影响使用
        }
    }

    private void SetVersionsError(string? message)
    {
        _versionsError = message;
        OnPropertyChanged(nameof(HasVersionError));
        OnPropertyChanged(nameof(VersionsErrorText));
        OnPropertyChanged(nameof(HasNoVersionResults));
    }

    /// <summary>清单请求重试 3 次；整个流程总预算 15 秒，断网时快速给出提示。</summary>
    private async Task<VersionManifest> LoadManifestWithRetryAsync()
    {
        Exception? last = null;
        var originalMirror = _manifest.UseMirror;

        // 镜像和官方源交替重试：镜像挂了不能直接把首屏弄空
        var plan = new[] { true, false, true, false, true, false };

        using var total = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            for (var attempt = 0; attempt < plan.Length; attempt++)
            {
                if (total.IsCancellationRequested) break;

                _manifest.UseMirror = plan[attempt];

                try
                {
                    using var attemptCts =
                        CancellationTokenSource.CreateLinkedTokenSource(total.Token);
                    attemptCts.CancelAfter(TimeSpan.FromSeconds(6));

                    var manifest = await _manifest.GetManifestAsync(attemptCts.Token);
                    AppendLog($"版本清单来自{(plan[attempt] ? "镜像" : "官方源")}");
                    return manifest;
                }
                catch (Exception ex)
                {
                    last = ex;
                    AppendLog($"获取版本清单失败（{(plan[attempt] ? "镜像" : "官方源")}）：{ex.Message}");

                    if (attempt < plan.Length - 1 && !total.IsCancellationRequested)
                        await Task.Delay(400).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _manifest.UseMirror = originalMirror;
        }

        throw new InvalidOperationException(
            "获取版本清单多次失败（15 秒内没连上），检查网络后点「刷新」重试：" + last?.Message, last);
    }

    private void ApplyVersionGrouping()
    {
        VersionsView.GroupDescriptions.Clear();
        VersionsView.SortDescriptions.Clear();

        VersionsView.SortDescriptions.Add(
            new SortDescription(nameof(VersionItem.GroupOrder), ListSortDirection.Ascending));
        VersionsView.SortDescriptions.Add(
            new SortDescription(nameof(VersionItem.ReleaseTime), ListSortDirection.Descending));

        VersionsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(VersionItem.GroupName)));
    }

    private bool Matches(VersionItem item)
    {
        if (!_showSnapshots && !item.Entry.IsRelease) return false;
        if (string.IsNullOrWhiteSpace(_searchText)) return true;
        return item.Id.Contains(_searchText.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void LoadLocalVersions()
    {
        if (!Directory.Exists(_installer.VersionsDir)) return;

        foreach (var dir in Directory.EnumerateDirectories(_installer.VersionsDir))
        {
            var id = Path.GetFileName(dir);
            if (Versions.Any(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase))) continue;

            var jsonPath = Path.Combine(dir, id + ".json");
            if (!File.Exists(jsonPath)) continue;

            var type = id.StartsWith("fabric", StringComparison.OrdinalIgnoreCase) ? "fabric"
                : id.StartsWith("quilt", StringComparison.OrdinalIgnoreCase) ? "quilt"
                : id.StartsWith("forge", StringComparison.OrdinalIgnoreCase) ? "forge"
                : "modded";
            var entry = new VersionEntry
            {
                Id = id,
                Type = type,
                Url = "",
                ReleaseTime = File.GetLastWriteTime(jsonPath)
            };

            Versions.Insert(0, new VersionItem(entry, _installer.IsInstalled(id)));
        }
    }

    private void UpdateCounts()
    {
        var installed = Versions.Count(v => v.Installed);
        VersionCountText = $"{Versions.Count} 个版本 · 已安装 {installed} 个";
    }

    private async Task LaunchAsync()
    {
        if (IsBusy) return;
        if (SelectedVersion is null)
        {
            Status = "请先选择一个版本";
            ShowVersionsPage();
            return;
        }

        IsBusy = true;
        Progress = 0;
        CrashHint = "";
        _cts = new CancellationTokenSource();

        try
        {
            if (_auth is null)
            {
                var ok = await LoginFlowAsync();
                if (!ok) return;
            }

            var entry = SelectedVersion.Entry;
            VersionDetail version;

            if (_installer.IsInstalled(entry.Id))
            {
                version = ManifestClient.ReadLocal(_installer.VersionJsonPath(entry.Id));
                Status = "游戏文件已就绪";

                // 安装器可能把 json 写回 inheritsFrom 形态，这里兜底合并
                if (version.InheritsFrom is not null)
                {
                    var parentPath = _installer.VersionJsonPath(version.InheritsFrom);
                    if (File.Exists(parentPath))
                    {
                        version = VersionMerger.Merge(version, ManifestClient.ReadLocal(parentPath));
                        await _installer.SaveMergedVersionAsync(version, _cts.Token);
                        AppendLog($"版本 {entry.Id} 已补合并父版本 {entry.Id}");
                    }
                }
            }
            else if (string.IsNullOrEmpty(entry.Url))
            {
                throw new InvalidOperationException("这个本地版本文件不完整，请重新安装");
            }
            else
            {
                var progress = new Progress<InstallProgress>(p =>
                {
                    Progress = p.Percent;
                    Status = $"{p.Phase}：{p.Message}";
                });

                version = await _installer.InstallAsync(entry, progress, _cts.Token);
                SelectedVersion.Installed = true;
                UpdateCounts();
                NotifyHomeChanged();
            }

            if (_settings.VerifyBeforeLaunch)
            {
                Status = "启动前检查文件…";
                var verifier = new FileVerifier(_installer);
                var token = _cts.Token;
                var check = await Task.Run(() => verifier.Verify(version, null, token, includeAssets: false), token);

                if (!check.IsHealthy)
                {
                    AppendLog($"启动前自检：缺失 {check.Missing.Count}、损坏 {check.Corrupt.Count}");

                    if (!string.IsNullOrEmpty(entry.Url))
                    {
                        Status = "文件缺失，正在修复…";
                        var repair = new Progress<InstallProgress>(p2 => Status = $"{p2.Phase}：{p2.Message}");
                        version = await _installer.InstallAsync(entry, repair, _cts.Token);
                    }
                    else
                    {
                        AppendLog("这是本地加载器版本，没法自动修复，建议重新安装加载器");
                    }
                }
            }

            var requiredMajor = JavaLocator.RequiredMajor(version);
            var java = ResolveJava(requiredMajor, out var exactMatch);

            // 老版本对 Java 很挑：1.6.4 用 21 必崩，必须拿到精确版本
            if (!exactMatch && _settings.AutoDownloadJava)
            {
                Status = $"缺少 Java {requiredMajor}，正在下载…";
                _javaInstaller = new JavaInstaller(Path.Combine(_installer.Root, "runtime"));
        _instances = new InstanceService(_installer.Root);
        _serverStore = new ServerStore(_installer.Root);
                var jdkProgress = new Progress<JavaDownloadProgress>(p =>
                {
                    Progress = p.Percent;
                    Status = $"下载 Java {requiredMajor}：{p.Percent:0}%";
                });

                try
                {
                    java = await _javaInstaller.EnsureAsync(requiredMajor, jdkProgress, _cts.Token);
                    exactMatch = true;
                    AppendLog($"Java {java.MajorVersion} 已就绪：{java.Path}");
                    DetectJava();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    AppendLog($"自动下载 Java {requiredMajor} 失败：{ex.Message}");
                }
            }

            if (java is null)
                throw new InvalidOperationException(
                    $"这个版本需要 Java {requiredMajor}，没有找到可用的 Java。请在设置里指定 java.exe，或打开自动下载。");

            var gameDir = Path.Combine(_installer.Root, "instances", entry.Id);
            Directory.CreateDirectory(gameDir);

            // 1.5.x 及更早：资源必须摊到 <gameDir>/resources，游戏才读得到
            await Task.Run(() => _installer.PrepareLegacyAssets(version, gameDir,
                new Progress<InstallProgress>(p => Status = $"{p.Phase}：{p.Message}")), _cts.Token);

            var instanceSettings = _instances.Load(entry.Id);
            _instances.EnsureLayout(entry.Id);

            var memory = instanceSettings.MaxMemoryMb ?? _settings.MaxMemoryMb;
            var options = _launcher.CreateOptions(version, _auth!, java, gameDir, memory, _settings.MinMemoryMb);

            options.WindowWidth = instanceSettings.WindowWidth ?? _settings.WindowWidth;
            options.WindowHeight = instanceSettings.WindowHeight ?? _settings.WindowHeight;
            options.Fullscreen = instanceSettings.Fullscreen ?? _settings.Fullscreen;
            options.ExtraJvmArgs = SplitArgs(instanceSettings.JvmArgs ?? _settings.JvmArgs);
            options.ExtraGameArgs = SplitArgs(instanceSettings.GameArgs ?? _settings.GameArgs);
            options.ExtraGameArgs.AddRange(_pendingServerArgs);

            var args = _launcher.BuildArguments(options);
            AppendLog($"启动参数 {args.Count} 项，Java {java.MajorVersion}（{java.Path}）");
            AppendLog("java " + string.Join(" ", args.Take(12)) + " …");

            Status = "正在启动游戏…";
            _session?.Dispose();
            _session = new GameSession();
            _session.OutputReceived += AppendLog;
            _session.Exited += code => Application.Current?.Dispatcher.Invoke(() =>
            {
                var analysis = CrashAnalyzer.Analyze(code, _logLines.TakeLast(300).ToList());
                AppendLog($"—— 游戏进程结束，退出码 {code} ——");
                AppendLog(analysis.Summary);
                if (analysis.Advice is not null) AppendLog("建议：" + analysis.Advice);

                if (analysis.IsProblem)
                {
                    CrashHint = analysis.Summary + (analysis.Advice is null ? "" : "  " + analysis.Advice);
                    Status = "游戏异常退出，请看下方提示";
                }
                else
                {
                    Status = $"游戏已退出（退出码 {code}）";
                }
            });

            _session.Start(java.Path, args, gameDir);
            _settings.LastVersionId = entry.Id;
            _settings.Save();
            NotifyHomeChanged();

            Status = "游戏已启动";
            Progress = 100;
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = "启动失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>下载页「原版游戏」：只安装，不启动。</summary>
    public async Task InstallVersionAsync(VersionItem item)
    {
        if (IsBusy)
        {
            Status = "正在忙，稍后再试";
            return;
        }

        IsBusy = true;

        try
        {
            Status = $"正在安装 {item.Id}…";
            var progress = new Progress<InstallProgress>(p => Status = $"{p.Phase}：{p.Message}");
            await _installer.InstallAsync(item.Entry, progress, _cts?.Token ?? default);

            item.Installed = true;
            UpdateCounts();
            Status = $"{item.Id} 已安装";
            AppendLog($"安装版本：{item.Id}");
        }
        catch (Exception ex)
        {
            Status = "安装失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>给当前选中的原版版本装 OptiFine（打补丁，不需要图形安装器）。</summary>
    public async Task InstallOptiFineAsync()
    {
        if (IsBusy)
        {
            Status = "正在忙，稍后再试";
            return;
        }

        if (SelectedVersion is null)
        {
            Status = "先选一个原版版本，再装 OptiFine";
            return;
        }

        var type = SelectedVersion.Entry.Type.ToLowerInvariant();
        if (type is not ("release" or "snapshot" or "old_beta" or "old_alpha"))
        {
            Status = "OptiFine 只能装在原版版本上，请先在版本页选一个原版";
            return;
        }

        var mc = SelectedVersion.Entry.Id;
        var java = ResolveJava(8, out _);
        if (java is null)
        {
            Status = "没找到可用的 Java，先在设置里下载或指定";
            return;
        }

        IsBusy = true;

        try
        {
            if (!_installer.IsInstalled(mc))
            {
                Status = $"先安装原版 {mc}…";
                await _installer.InstallAsync(SelectedVersion.Entry,
                    new Progress<InstallProgress>(p => Status = $"{p.Phase}：{p.Message}"), _cts?.Token ?? default);
            }

            var service = new OptiFineService(_installer);
            var progress = new Progress<InstallProgress>(p => Status = $"OptiFine：{p.Message}");

            var id = await service.InstallAsync(mc, java.Path, progress, _cts?.Token ?? default);

            LoadLocalVersions();
            RefreshRecentVersions();
            var item = Versions.FirstOrDefault(v => v.Id == id);
            if (item is not null) SelectedVersion = item;

            Status = $"OptiFine 已装好：{id}";
            AppendLog($"OptiFine 安装完成：{id}");
        }
        catch (Exception ex)
        {
            Status = "安装 OptiFine 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
        }
    }

    private JavaInfo? ResolveJava(int required, out bool exact)
    {
        exact = false;

        if (!string.IsNullOrWhiteSpace(_settings.JavaPath))
        {
            var manual = JavaLocator.Probe(_settings.JavaPath!);
            if (manual is not null && manual.MajorVersion >= required)
            {
                exact = manual.MajorVersion == required;
                return manual;
            }
        }

        var all = _javaInstaller.Installed().Concat(JavaLocator.Scan())
            .GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var match = all.FirstOrDefault(j => j.MajorVersion == required);
        if (match is not null)
        {
            exact = true;
            return match;
        }

        // 没有精确版本时先用更高的顶着，调用方会尝试补下载
        return all.Where(j => j.MajorVersion > required).OrderBy(j => j.MajorVersion).FirstOrDefault();
    }

    private Task CancelAsync()
    {
        _cts?.Cancel();
        _session?.Kill();
        return Task.CompletedTask;
    }

    private async Task CheckFilesAsync()
    {
        if (IsBusy) return;
        if (SelectedVersion is null)
        {
            Status = "先选一个版本";
            return;
        }

        var id = SelectedVersion.Id;
        if (!_installer.IsInstalled(id))
        {
            Status = "这个版本还没装，直接点启动会自动下载";
            return;
        }

        IsBusy = true;
        Progress = 0;
        _cts = new CancellationTokenSource();

        try
        {
            var version = _installer.LoadMerged(id)
                          ?? throw new InvalidOperationException("版本 json 读取失败");
            var verifier = new FileVerifier(_installer);

            var progress = new Progress<InstallProgress>(p =>
            {
                Progress = p.Percent;
                Status = $"{p.Phase}：{p.Message}";
            });

            var token = _cts.Token;
            var result = await Task.Run(() => verifier.Verify(version, progress, token), token);

            if (result.IsHealthy)
            {
                Status = $"文件完整（检查了 {result.Checked} 项）";
                AppendLog($"自检 {id}：{result.Checked} 项全部正常");
            }
            else
            {
                var item = Versions.FirstOrDefault(v => v.Id == id);
                if (item is not null) item.Installed = false;
                UpdateCounts();

                Status = $"缺 {result.Missing.Count} 个、损坏 {result.Corrupt.Count} 个，再点启动会自动补全";
                AppendLog($"自检 {id}：缺失 {result.Missing.Count}，损坏 {result.Corrupt.Count}");

                foreach (var path in result.Missing.Take(10)) AppendLog("  缺失：" + path);
                foreach (var path in result.Corrupt.Take(10)) AppendLog("  损坏：" + path);
            }
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = "自检失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task InstallForgeAsync()
    {
        var gameId = SelectedVersion?.Id;
        if (gameId is null || IsBusy) return;

        var build = await new ForgeService().GetBuildAsync(gameId);
        if (build is null)
        {
            Status = $"{gameId} 没有可用的 Forge 版本";
            return;
        }

        await InstallWithInstallerAsync("Forge", build.InstallerUrl, build.Id);
    }

    private async Task InstallNeoForgeAsync()
    {
        var gameId = SelectedVersion?.Id;
        if (gameId is null || IsBusy) return;

        var build = await new NeoForgeService().GetBuildAsync(gameId);
        if (build is null)
        {
            Status = $"{gameId} 没有可用的 NeoForge 版本";
            return;
        }

        await InstallWithInstallerAsync("NeoForge", build.InstallerUrl, build.Id);
    }

    private async Task InstallWithInstallerAsync(string name, string installerUrl, string expectedId)
    {
        if (IsBusy) return;
        if (SelectedVersion is null)
        {
            Status = $"先选一个原版版本，再装 {name}";
            return;
        }

        var gameId = SelectedVersion.Id;
        if (string.IsNullOrEmpty(SelectedVersion.Entry.Url))
        {
            Status = $"加载器版本不能再套 {name}，请选一个原版";
            return;
        }

        IsBusy = true;
        Progress = 0;
        _cts = new CancellationTokenSource();

        try
        {
            Status = $"准备 {name}…";

            var progress = new Progress<InstallProgress>(p =>
            {
                Progress = p.Percent;
                Status = $"{p.Phase}：{p.Message}";
            });

            VersionDetail parent;
            if (_installer.IsInstalled(gameId))
            {
                parent = ManifestClient.ReadLocal(_installer.VersionJsonPath(gameId));
            }
            else
            {
                var parentEntry = Versions.FirstOrDefault(v => v.Id == gameId)?.Entry
                                  ?? throw new InvalidOperationException("找不到原版清单信息");
                parent = await _installer.InstallAsync(parentEntry, progress, _cts.Token);
                var item = Versions.FirstOrDefault(v => v.Id == gameId);
                if (item is not null) item.Installed = true;
            }

            var java = ResolveJava(JavaLocator.RequiredMajor(parent), out _)
                       ?? throw new InvalidOperationException($"安装 {name} 需要一个可用的 Java");

            var profiles = Path.Combine(_installer.Root, "launcher_profiles.json");
            if (!File.Exists(profiles))
                await File.WriteAllTextAsync(profiles,
                    "{\"profiles\":{},\"settings\":{},\"version\":3}", _cts.Token);

            var installerDir = Path.Combine(_installer.Root, "installers");
            Directory.CreateDirectory(installerDir);
            var installerPath = Path.Combine(installerDir, Path.GetFileName(new Uri(installerUrl).LocalPath));

            Status = $"正在下载 {name} 安装器…";
            using (var downloader = new FileDownloader())
            {
                await downloader.DownloadAsync(installerUrl, installerPath, null,
                    new Progress<long>(v => Progress = v), _cts.Token);
            }

            Status = $"正在运行 {name} 安装器（会下载依赖，稍等）…";
            AppendLog($"{name} installer：{installerPath}");

            var exitCode = await ProcessRunner.RunAsync(java.Path,
                new[] { "-jar", installerPath, "--installClient", _installer.Root },
                _installer.Root, AppendLog, _cts.Token);

            if (exitCode != 0)
                throw new InvalidOperationException($"{name} 安装器退出码 {exitCode}，看日志末尾");

            var jsonPath = _installer.VersionJsonPath(expectedId);
            if (!File.Exists(jsonPath))
            {
                var candidate = Directory.Exists(_installer.VersionsDir)
                    ? Directory.EnumerateDirectories(_installer.VersionsDir)
                        .FirstOrDefault(d => Path.GetFileName(d).Contains(name, StringComparison.OrdinalIgnoreCase))
                    : null;

                if (candidate is null)
                    throw new InvalidOperationException("安装器没有生成版本 json");

                jsonPath = Path.Combine(candidate, Path.GetFileName(candidate) + ".json");
            }

            var child = ManifestClient.ReadLocal(jsonPath);
            var merged = VersionMerger.Merge(child, parent);
            merged.Type = name.ToLowerInvariant();
            merged.Loader = name.ToLowerInvariant();

            await _installer.SaveMergedVersionAsync(merged, _cts.Token);
            await _installer.InstallMergedLibrariesAsync(merged, progress, _cts.Token);

            var existing = Versions.FirstOrDefault(v => v.Id == merged.Id);
            if (existing is null)
            {
                Versions.Insert(0, new VersionItem(new VersionEntry
                {
                    Id = merged.Id,
                    Type = name.ToLowerInvariant(),
                    Url = "",
                    ReleaseTime = DateTimeOffset.Now
                }, true));
                SelectedVersion = Versions[0];
            }
            else
            {
                existing.Installed = true;
                SelectedVersion = existing;
            }

            UpdateCounts();
            NotifyHomeChanged();
            Status = $"{name} 已装好";
            AppendLog($"已安装 {merged.Id}（{merged.Libraries.Count} 个库）");
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = $"安装 {name} 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task InstallLoaderAsync(LoaderMetaService loaderMeta)
    {
        if (IsBusy) return;
        if (SelectedVersion is null)
        {
            Status = $"先选一个原版版本，再装 {loaderMeta.Name}";
            return;
        }

        var gameId = SelectedVersion.Id;
        IsBusy = true;
        Progress = 0;
        _cts = new CancellationTokenSource();

        try
        {
            Status = $"正在查询 {loaderMeta.Name} 版本…";

            var loaders = await loaderMeta.GetLoadersAsync(gameId, _cts.Token);
            if (loaders.Count == 0)
                throw new InvalidOperationException($"{gameId} 没有可用的 {loaderMeta.Name} 版本");

            var loader = loaders.FirstOrDefault(l => l.Stable)
                         ?? loaders.FirstOrDefault(l => !l.Version.Contains("beta", StringComparison.OrdinalIgnoreCase))
                         ?? loaders[0];

            Status = $"正在获取 {loaderMeta.Name} {loader.Version}…";
            var profile = await loaderMeta.GetProfileAsync(gameId, loader.Version, _cts.Token);

            var progress = new Progress<InstallProgress>(p =>
            {
                Progress = p.Percent;
                Status = $"{p.Phase}：{p.Message}";
            });

            // 先把原版装好，合并版本要用它的 jar / 资源
            VersionDetail parent;
            if (_installer.IsInstalled(gameId))
            {
                parent = ManifestClient.ReadLocal(_installer.VersionJsonPath(gameId));
            }
            else
            {
                var parentEntry = Versions.FirstOrDefault(v => v.Id == gameId)?.Entry;
                if (parentEntry is null || string.IsNullOrEmpty(parentEntry.Url))
                    throw new InvalidOperationException("找不到这个原版版本的清单信息");

                parent = await _installer.InstallAsync(parentEntry, progress, _cts.Token);
                var item = Versions.FirstOrDefault(v => v.Id == gameId);
                if (item is not null) item.Installed = true;
            }

            var merged = VersionMerger.Merge(profile, parent);
            merged.Type = loaderMeta.Name.ToLowerInvariant();
            merged.Loader = loaderMeta.Name.ToLowerInvariant();
            await _installer.SaveMergedVersionAsync(merged, _cts.Token);
            await _installer.InstallMergedLibrariesAsync(merged, progress, _cts.Token);

            var entry = new VersionEntry
            {
                Id = merged.Id,
                Type = loaderMeta.Name.ToLowerInvariant(),
                Url = "",
                ReleaseTime = DateTimeOffset.Now
            };

            var existing = Versions.FirstOrDefault(v => v.Id == merged.Id);
            if (existing is null)
            {
                Versions.Insert(0, new VersionItem(entry, true));
                SelectedVersion = Versions[0];
            }
            else
            {
                existing.Installed = true;
                SelectedVersion = existing;
            }

            UpdateCounts();
            NotifyHomeChanged();
            Status = $"{loaderMeta.Name} {loader.Version} 已装好";
            AppendLog($"已安装 {merged.Id}（{merged.Libraries.Count} 个库）");
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = $"安装 {loaderMeta.Name} 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }
}
