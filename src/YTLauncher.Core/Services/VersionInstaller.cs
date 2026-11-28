using System.IO.Compression;
using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

public sealed record InstallProgress(string Phase, int Done, int Total, string Message)
{
    public double Percent => Total <= 0 ? 0 : Math.Clamp(Done * 100.0 / Total, 0, 100);
}

/// <summary>
/// 把一个版本的原版文件完整下载到本地：客户端 jar、libraries、assets、natives。
/// 只处理原版，不含 Mod 加载器。
/// </summary>
public sealed class VersionInstaller
{
    public string Root { get; }
    private readonly FileDownloader _downloader;
    private readonly ManifestClient _manifest;

    public bool UseMirror
    {
        get => _manifest.UseMirror;
        set => _manifest.UseMirror = value;
    }

    /// <summary>开了镜像就把官方下载地址换成镜像地址（对镜像地址幂等，重复调用无副作用）。</summary>
    private string Mirror(string url) => UseMirror ? Endpoints.ToMirror(url) : url;

    public VersionInstaller(string root, FileDownloader downloader, ManifestClient manifest)
    {
        Root = Path.GetFullPath(root);
        _downloader = downloader;
        _manifest = manifest;
    }

    public string VersionsDir => Path.Combine(Root, "versions");
    public string LibrariesDir => Path.Combine(Root, "libraries");
    public string AssetsDir => Path.Combine(Root, "assets");
    public string VersionDir(string id) => Path.Combine(VersionsDir, id);
    public string VersionJsonPath(string id) => Path.Combine(VersionDir(id), id + ".json");
    public string ClientJarPath(string id) => Path.Combine(VersionDir(id), id + ".jar");
    public string NativesDir(string id) => Path.Combine(VersionDir(id), "natives");

    /// <summary>下载版本 json 并把全部文件装好，返回版本详情。</summary>
    public async Task<VersionDetail> InstallAsync(VersionEntry entry, IProgress<InstallProgress>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(new InstallProgress("解析", 0, 1, $"正在获取 {entry.Id} 的版本信息"));

        var (version, json) = await _manifest.GetVersionWithJsonAsync(entry.Url, ct).ConfigureAwait(false);
        var id = version.Id;

        Directory.CreateDirectory(VersionDir(id));
        await File.WriteAllTextAsync(VersionJsonPath(id), json, ct).ConfigureAwait(false);

        // ---- 收集所有需要下载的文件 ----
        var jobs = new List<DownloadJob>();

        if (version.Downloads?.Client is { Url: not null } client)
            jobs.Add(new DownloadJob(Mirror(client.Url!), ClientJarPath(id), client.Sha1));

        if (version.Logging?.Client?.File is { Url: not null } logFile)
        {
            var fileName = Path.GetFileName(new Uri(logFile.Url).LocalPath);
            jobs.Add(new DownloadJob(Mirror(logFile.Url), Path.Combine(AssetsDir, "log_configs", fileName), logFile.Sha1));
        }

        var nativeZips = new List<(string ZipPath, List<string>? Exclude)>();

        foreach (var lib in version.Libraries)
        {
            if (!RuleEvaluator.IsAllowed(lib.Rules)) continue;

            // 普通 jar（Fabric 这类只给 maven 仓库地址的也在这里补上）
            var resolved = ResolveLibrary(lib);
            if (resolved?.Url is not null)
                jobs.Add(new DownloadJob(Mirror(resolved.Url), resolved.Path, resolved.Sha1));

            // natives 分类器：只取当前系统的
            if (lib.Natives is not null &&
                lib.Downloads?.Classifiers is not null &&
                lib.Natives.TryGetValue(RuleEvaluator.CurrentOsName, out var classifierTemplate))
            {
                var classifier = classifierTemplate
                    .Replace("${arch}", Environment.Is64BitOperatingSystem ? "64" : "32");

                if (lib.Downloads.Classifiers.TryGetValue(classifier, out var nativeArtifact) &&
                    nativeArtifact.Url is not null)
                {
                    var zipPath = ArtifactPath(nativeArtifact, lib.Name);
                    jobs.Add(new DownloadJob(Mirror(nativeArtifact.Url), zipPath, nativeArtifact.Sha1));
                    nativeZips.Add((zipPath, lib.Extract?.Exclude));
                }
            }
        }

        // ---- asset index ----
        string? assetIndexPath = null;
        if (version.AssetIndex is { Url: not null } indexRef)
        {
            assetIndexPath = Path.Combine(AssetsDir, "indexes", indexRef.Id + ".json");
            jobs.Add(new DownloadJob(Mirror(indexRef.Url), assetIndexPath, indexRef.Sha1));
        }

        // ---- 下载主文件 ----
        // 版本 json 偶尔会重复列同一个库，同路径只留一份，避免两个线程写同一个 .part
        jobs = jobs
            .GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var total = jobs.Count;
        var done = 0;
        progress?.Report(new InstallProgress("下载", 0, total, $"共 {total} 个文件待检查"));

        // 库和客户端 jar 也一起并发，实际并发度由下载器的信号量控制
        await Parallel.ForEachAsync(jobs,
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
            async (job, token) =>
            {
                await _downloader.DownloadAsync(job.Url, job.Path, job.Sha1, null, token)
                    .ConfigureAwait(false);

                var finished = Interlocked.Increment(ref done);
                if (finished % 5 == 0 || finished == total)
                    progress?.Report(new InstallProgress("下载", finished, total,
                        Path.GetFileName(job.Path)));
            }).ConfigureAwait(false);

        // ---- 下载资源对象 ----
        AssetIndexFile? assetIndex = null;
        if (assetIndexPath is not null && File.Exists(assetIndexPath))
        {
            assetIndex = JsonSerializer.Deserialize<AssetIndexFile>(
                await File.ReadAllTextAsync(assetIndexPath, ct).ConfigureAwait(false),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }

        if (assetIndex is not null)
        {
            var objects = assetIndex.Objects.Values.ToList();
            var assetDone = 0;

            // 资源文件动辄几千个，串行下载会被延迟拖死，这里并发跑（下载器自带并发上限）
            await Parallel.ForEachAsync(objects,
                new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
                async (obj, token) =>
                {
                    var path = AssetObjectPath(obj.Hash);

                    // 哈希即文件名，大小一致就视作完整，省掉几千次 SHA1 计算
                    if (!(File.Exists(path) && new FileInfo(path).Length == obj.Size))
                        await _downloader.DownloadAsync(AssetUrl(obj.Hash), path, obj.Hash, null, token)
                            .ConfigureAwait(false);

                    var done = Interlocked.Increment(ref assetDone);
                    if (done % 100 == 0 || done == objects.Count)
                        progress?.Report(new InstallProgress("资源", done, objects.Count,
                            $"assets {done}/{objects.Count}"));
                }).ConfigureAwait(false);

            // 只有 virtual:true 的索引（1.6.x 的 legacy）才摊平到 assets/virtual；
            // map_to_resources 的（1.5.x 及更早）要等拿到 gameDir 再展开到 <gameDir>/resources
            if (assetIndex.Virtual && version.AssetIndex is not null)
                BuildVirtualAssets(assetIndex, version.AssetIndex.Id, progress);
        }

        // ---- 解压 natives ----
        progress?.Report(new InstallProgress("解压", total, total, "正在解压本地库"));
        var nativesDir = NativesDir(id);
        if (Directory.Exists(nativesDir)) Directory.Delete(nativesDir, recursive: true);
        Directory.CreateDirectory(nativesDir);

        foreach (var (zipPath, exclude) in nativeZips)
        {
            if (File.Exists(zipPath))
                ExtractNatives(zipPath, nativesDir, exclude);
        }

        // 完成标记：中途取消/断网时，下次不会误判为已安装
        await File.WriteAllTextAsync(Path.Combine(VersionDir(id), ".complete"),
            DateTimeOffset.Now.ToString("O"), ct).ConfigureAwait(false);

        progress?.Report(new InstallProgress("完成", total, total, "安装完成"));
        return version;
    }

    public string VirtualAssetsDir(string assetIndexId) =>
        Path.Combine(AssetsDir, "virtual", assetIndexId);

    /// <summary>读取本地已下载的资源索引（带缓存）。</summary>
    public AssetIndexFile? ReadAssetIndex(string? assetIndexId)
    {
        if (string.IsNullOrEmpty(assetIndexId)) return null;
        if (_indexCache.TryGetValue(assetIndexId, out var cached)) return cached;

        var path = Path.Combine(AssetsDir, "indexes", assetIndexId + ".json");
        if (!File.Exists(path)) return null;

        try
        {
            var index = JsonSerializer.Deserialize<AssetIndexFile>(File.ReadAllText(path),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (index is not null) _indexCache[assetIndexId] = index;
            return index;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 启动前处理老版本的资源布局：map_to_resources 的版本要把资源摊到 &lt;gameDir&gt;/resources。
    /// 已经展开过就跳过（写入标记）。
    /// </summary>
    public void PrepareLegacyAssets(VersionDetail version, string gameDir,
        IProgress<InstallProgress>? progress = null)
    {
        var indexId = version.AssetIndex?.Id;
        var index = ReadAssetIndex(indexId);
        if (index is null || !index.MapToResources) return;

        var target = Path.Combine(gameDir, "resources");
        var marker = Path.Combine(target, ".yt-assets");
        if (File.Exists(marker) && File.ReadAllText(marker).Trim() == indexId) return;

        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        Directory.CreateDirectory(target);
        BuildResources(index, target, progress);

        File.WriteAllText(marker, indexId!);
    }

    /// <summary>
    /// game_assets 该指向哪：
    /// map_to_resources（1.5.x 及更早）→ &lt;gameDir&gt;/resources
    /// virtual（1.6.x）→ assets/virtual/&lt;id&gt;
    /// 其余 → assets 根
    /// </summary>
    public string GetGameAssetsDir(VersionDetail version, string gameDir)
    {
        var indexId = version.AssetIndex?.Id;
        var index = ReadAssetIndex(indexId);

        if (index is { MapToResources: true })
            return Path.Combine(gameDir, "resources");

        return index is { Virtual: true } ? VirtualAssetsDir(indexId!) : AssetsDir;
    }

    private readonly Dictionary<string, AssetIndexFile> _indexCache = new(StringComparer.OrdinalIgnoreCase);

    private void BuildResources(AssetIndexFile index, string target,
        IProgress<InstallProgress>? progress)
    {
        CopyAssets(index, target, "resources", progress);
    }

    private void BuildVirtualAssets(AssetIndexFile index, string indexId,
        IProgress<InstallProgress>? progress)
    {
        var target = VirtualAssetsDir(indexId);
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        CopyAssets(index, target, "legacy 资源", progress);
    }

    /// <summary>把资源对象按索引里的原始文件名摊平到目标目录（带越界防护）。</summary>
    private void CopyAssets(AssetIndexFile index, string targetDir, string label,
        IProgress<InstallProgress>? progress)
    {
        var root = Path.GetFullPath(targetDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        var done = 0;
        foreach (var (name, obj) in index.Objects)
        {
            var dest = Path.GetFullPath(Path.Combine(targetDir, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                continue; // 名字越界，跳过

            var source = AssetObjectPath(obj.Hash);
            if (!File.Exists(source)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, dest, overwrite: true);

            done++;
            if (done % 100 == 0)
                progress?.Report(new InstallProgress("展开", done, index.Objects.Count,
                    $"{label} {done}/{index.Objects.Count}"));
        }

        progress?.Report(new InstallProgress("展开", index.Objects.Count, index.Objects.Count,
            $"{label}已展开"));
    }

    private sealed record DownloadJob(string Url, string Path, string? Sha1);

    /// <summary>读本地版本 json，遇到 inheritsFrom 就地和父版本合并。</summary>
    public VersionDetail? LoadMerged(string id)
    {
        var path = VersionJsonPath(id);
        if (!File.Exists(path)) return null;

        var version = ManifestClient.ReadLocal(path);
        if (version.InheritsFrom is null) return version;

        var parentPath = VersionJsonPath(version.InheritsFrom);
        if (!File.Exists(parentPath)) return version;

        return VersionMerger.Merge(version, ManifestClient.ReadLocal(parentPath));
    }

    /// <summary>写入合并后的版本 json（Fabric/Forge 这类加载器版本）。</summary>
    public async Task SaveMergedVersionAsync(VersionDetail merged, CancellationToken ct = default)
    {
        Directory.CreateDirectory(VersionDir(merged.Id));
        var json = JsonSerializer.Serialize(merged,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        await File.WriteAllTextAsync(VersionJsonPath(merged.Id), json, ct).ConfigureAwait(false);
    }

    /// <summary>只下载合并版本新增的库（客户端 jar、资源、natives 都来自父版本）。</summary>
    public async Task InstallMergedLibrariesAsync(VersionDetail merged,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        var jobs = new List<DownloadJob>();
        foreach (var lib in merged.Libraries)
        {
            var resolved = ResolveLibrary(lib);
            if (resolved?.Url is null) continue;
            jobs.Add(new DownloadJob(Mirror(resolved.Url), resolved.Path, resolved.Sha1));
        }

        jobs = jobs.GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToList();

        var total = jobs.Count;
        var done = 0;

        await Parallel.ForEachAsync(jobs,
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
            async (job, token) =>
            {
                await _downloader.DownloadAsync(job.Url, job.Path, job.Sha1, null, token).ConfigureAwait(false);
                var finished = Interlocked.Increment(ref done);
                if (finished % 5 == 0 || finished == total)
                    progress?.Report(new InstallProgress("下载", finished, total, Path.GetFileName(job.Path)));
            }).ConfigureAwait(false);

        File.WriteAllText(Path.Combine(VersionDir(merged.Id), ".complete"),
            DateTimeOffset.Now.ToString("O"));
    }

    /// <summary>
    /// 是否已装好。有 .complete 直接判定；
    /// 老版本安装没这个标记，就检查库和 natives 是否齐全，齐了顺手补上标记。
    /// </summary>
    public bool IsInstalled(string id)
    {
        var marker = Path.Combine(VersionDir(id), ".complete");
        if (File.Exists(marker) && File.Exists(VersionJsonPath(id))) return true;

        if (!File.Exists(VersionJsonPath(id)) || !File.Exists(ClientJarPath(id)))
            return false;

        try
        {
            var version = ManifestClient.ReadLocal(VersionJsonPath(id));

            foreach (var lib in version.Libraries)
            {
                if (!RuleEvaluator.IsAllowed(lib.Rules)) continue;
                if (lib.Downloads?.Artifact is { } artifact &&
                    !File.Exists(ArtifactPath(artifact, lib.Name)))
                    return false;
            }

            var natives = NativesDir(id);
            if (!Directory.Exists(natives) || Directory.GetFiles(natives).Length == 0)
                return false;

            File.WriteAllText(marker, "compat");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>解析一个库的实际文件路径 / 下载地址（Fabric 只给仓库地址，没有直链）。</summary>
    public LibraryFile? ResolveLibrary(Library lib)
    {
        if (!RuleEvaluator.IsAllowed(lib.Rules)) return null;

        var artifact = lib.Downloads?.Artifact;

        // 像 org.lwjgl.lwjgl:lwjgl-platform 这种只有 natives 分类器的库，
        // 本体 jar 并不存在，不能进 classpath，也不该被自检判为缺失
        if (artifact is null && string.IsNullOrEmpty(lib.Url) && lib.Natives is not null)
            return null;

        var path = ArtifactPath(artifact ?? new Artifact(), lib.Name);

        var url = artifact?.Url;
        if (string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(lib.Url))
            url = lib.Url!.TrimEnd('/') + "/" + MavenToPath(lib.Name);

        return new LibraryFile(path, url, artifact?.Sha1);
    }

    public string ArtifactPath(Artifact artifact, string mavenName)
    {
        var relative = !string.IsNullOrEmpty(artifact.Path) ? artifact.Path! : MavenToPath(mavenName);
        var full = Path.GetFullPath(Path.Combine(LibrariesDir,
            relative.Replace('/', Path.DirectorySeparatorChar)));

        // 版本 json 来自网络，path 里可能带 ../，必须限制在 libraries 目录内
        var root = Path.GetFullPath(LibrariesDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.Combine(root, Path.GetFileName(relative));
    }

    public string AssetObjectPath(string hash) => Path.Combine(AssetsDir, "objects", hash[..2], hash);

    private string AssetUrl(string hash)
    {
        var url = $"{Endpoints.ResourceHost}/{hash[..2]}/{hash}";
        return UseMirror ? Endpoints.ToMirror(url) : url;
    }

    /// <summary>"org.lwjgl:lwjgl:3.3.1:natives-windows" -> "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-natives-windows.jar"</summary>
    public static string MavenToPath(string name)
    {
        var parts = name.Split(':');
        var group = parts[0];
        var artifact = parts[1];
        var version = parts[2];
        var classifier = parts.Length > 3 ? parts[3] : null;
        var ext = parts.Length > 4 ? parts[4] : "jar";

        var file = $"{artifact}-{version}" + (classifier is null ? "" : "-" + classifier) + "." + ext;
        return $"{group.Replace('.', '/')}/{artifact}/{version}/{file}";
    }

    private static void ExtractNatives(string zipPath, string targetDir, List<string>? exclude)
    {
        // 防 zip slip：解压后的绝对路径必须仍在目标目录内
        var root = Path.GetFullPath(targetDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var name = entry.FullName.Replace('\\', '/');
            if (name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) continue;
            if (exclude is not null && exclude.Any(e =>
                    name.StartsWith(e.TrimStart('/'), StringComparison.OrdinalIgnoreCase)))
                continue;

            var dest = Path.GetFullPath(Path.Combine(targetDir, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                continue; // 越界条目直接丢弃

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }

}

/// <summary>一个库对应的本地文件、下载地址和校验值。</summary>
public sealed record LibraryFile(string Path, string? Url, string? Sha1);
