using System.Security.Cryptography;
using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

public sealed record VerifyResult(int Checked, List<string> Missing, List<string> Corrupt)
{
    public bool IsHealthy => Missing.Count == 0 && Corrupt.Count == 0;
}

/// <summary>
/// 启动前自检：客户端 jar、库、natives、资源是否齐全。
/// 库和 jar 做 SHA1，资源只比大小（几千个文件，哈希太慢；名字就是哈希本身）。
/// </summary>
public sealed class FileVerifier
{
    private readonly VersionInstaller _installer;

    public FileVerifier(VersionInstaller installer) => _installer = installer;

    /// <summary>同步执行，调用方放进后台线程跑（几千次文件 stat 不能占 UI 线程）。</summary>
    public VerifyResult Verify(VersionDetail version,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default,
        bool includeAssets = true)
    {
        var missing = new List<string>();
        var corrupt = new List<string>();
        var checkedCount = 0;

        // 1. 库
        var libs = version.Libraries
            .Select(_installer.ResolveLibrary)
            .Where(f => f is not null)
            .ToList();

        progress?.Report(new InstallProgress("校验", 0, libs.Count + 1, "检查库文件"));

        foreach (var file in libs)
        {
            ct.ThrowIfCancellationRequested();
            checkedCount++;

            if (!File.Exists(file!.Path))
            {
                missing.Add(file.Path);
            }
            else if (file.Sha1 is not null && !FileDownloader.FileMatches(file.Path, file.Sha1))
            {
                corrupt.Add(file.Path);
            }
        }

        // 2. 客户端 jar
        var clientId = version.ClientVersionId ?? version.Id;
        var jar = _installer.ClientJarPath(clientId);
        checkedCount++;

        if (!File.Exists(jar))
            missing.Add(jar);
        else if (version.Downloads?.Client?.Sha1 is { } sha1 && !FileDownloader.FileMatches(jar, sha1))
            corrupt.Add(jar);

        // 3. natives 目录（只有需要解压的老版本才检查；新版 natives 由 LWJGL 自己解）
        var needsNatives = version.Libraries.Any(l =>
            l.Natives is not null && RuleEvaluator.IsAllowed(l.Rules));

        if (needsNatives)
        {
            var nativesDir = _installer.NativesDir(version.ClientVersionId ?? version.Id);
            if (!Directory.Exists(nativesDir) || Directory.GetFiles(nativesDir).Length == 0)
                missing.Add(nativesDir + "（natives 未解压）");
        }

        // 4. 资源索引本身
        var index = _installer.ReadAssetIndex(version.AssetIndex?.Id);
        if (version.AssetIndex is not null && index is null)
            missing.Add(Path.Combine(_installer.AssetsDir, "indexes", version.AssetIndex.Id + ".json"));

        // 5. 资源（只比大小）
        if (includeAssets && index is not null)
        {
            progress?.Report(new InstallProgress("校验", 0, index.Objects.Count, "检查资源文件"));

            var done = 0;
            foreach (var obj in index.Objects.Values)
            {
                ct.ThrowIfCancellationRequested();
                done++;

                var path = _installer.AssetObjectPath(obj.Hash);
                if (!File.Exists(path))
                    missing.Add(path);
                else if (new FileInfo(path).Length != obj.Size)
                    corrupt.Add(path);

                if (done % 500 == 0)
                    progress?.Report(new InstallProgress("校验", done, index.Objects.Count, "检查资源文件"));
            }

            checkedCount += index.Objects.Count;
        }

        progress?.Report(new InstallProgress("完成", 1, 1, "校验结束"));
        return new VerifyResult(checkedCount, missing, corrupt);
    }
}
