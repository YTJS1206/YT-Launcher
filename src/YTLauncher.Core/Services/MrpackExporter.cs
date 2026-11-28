using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>
/// 把实例导出成 Modrinth 的 .mrpack：
/// 能从 Modrinth 找到来源的模组写进 files（带下载地址和 sha1），
/// 其余文件和 config / 资源包 / 光影放进 overrides。
/// </summary>
public sealed record MrpackResult(string Path, int LinkedFiles, int OverrideMods, long OverrideModBytes);

public static class MrpackExporter
{
    private static readonly string[] OverrideDirs = { "config", "resourcepacks", "shaderpacks" };

    /// <summary>导出前先看有多少模组要进 overrides（用于提示授权/体积）。</summary>
    public static (int Mods, long Bytes) CountOverrideMods(string gameRoot, string instanceId)
    {
        var modsDir = Path.Combine(gameRoot, "instances", instanceId, "mods");
        if (!Directory.Exists(modsDir)) return (0, 0);

        var index = new ModIndex(modsDir).Load();
        var count = 0;
        long bytes = 0;

        foreach (var path in Directory.EnumerateFiles(modsDir, "*.jar", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(path);
            if (index.TryGetValue(name, out var record) && record.Source == "modrinth") continue;

            count++;
            bytes += new FileInfo(path).Length;
        }

        return (count, bytes);
    }

    public static async Task<MrpackResult> ExportAsync(string gameRoot, string instanceId, string outputPath,
        VersionDetail version, ModrinthService modrinth, CancellationToken ct = default)
    {
        var instanceDir = Path.Combine(gameRoot, "instances", instanceId);
        var modsDir = Path.Combine(instanceDir, "mods");
        var index = new ModIndex(modsDir).Load();

        var files = new JsonArray();
        var overrides = new List<(string Source, string Relative)>();
        var overrideMods = 0;
        long overrideModBytes = 0;

        if (Directory.Exists(modsDir))
        {
            foreach (var path in Directory.EnumerateFiles(modsDir, "*.jar", SearchOption.TopDirectoryOnly))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);

                if (index.TryGetValue(name, out var record) && record.Source == "modrinth")
                {
                    var detail = await modrinth.GetVersionAsync(record.VersionId, ct).ConfigureAwait(false);
                    var file = detail?.Files.FirstOrDefault(f =>
                        string.Equals(f.FileName, name, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(f.SafeFileName, name, StringComparison.OrdinalIgnoreCase));

                    if (file?.Sha1 is not null && !string.IsNullOrEmpty(file.Url))
                    {
                        // Modrinth 规范要求 sha1 + sha512 都在
                        var sha512 = file.Sha512;
                        if (string.IsNullOrEmpty(sha512))
                        {
                            using var stream = File.OpenRead(path);
                            sha512 = Convert.ToHexString(System.Security.Cryptography.SHA512.HashData(stream))
                                .ToLowerInvariant();
                        }

                        files.Add(new JsonObject
                        {
                            ["path"] = "mods/" + name,
                            ["hashes"] = new JsonObject
                            {
                                ["sha1"] = file.Sha1,
                                ["sha512"] = sha512
                            },
                            ["env"] = new JsonObject { ["client"] = "required", ["server"] = "optional" },
                            ["downloads"] = new JsonArray(file.Url),
                            ["fileSize"] = file.Size
                        });
                        continue;
                    }
                }

                overrides.Add((path, "mods/" + name));
                overrideMods++;
                overrideModBytes += new FileInfo(path).Length;
            }
        }

        foreach (var dirName in OverrideDirs)
        {
            var dir = Path.Combine(instanceDir, dirName);
            if (!Directory.Exists(dir)) continue;

            foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                var relative = Path.Combine(dirName, Path.GetRelativePath(dir, path));
                overrides.Add((path, relative));
            }
        }

        var dependencies = new JsonObject
        {
            ["minecraft"] = version.ClientVersionId ?? version.InheritsFrom ?? version.Id
        };

        AddLoaderDependency(dependencies, version.Id, version.Loader);

        var manifest = new JsonObject
        {
            ["formatVersion"] = 1,
            ["game"] = "minecraft",
            ["versionId"] = "1.0.0",
            ["name"] = instanceId,
            ["summary"] = "由 YT Launcher 导出",
            ["files"] = files,
            ["dependencies"] = dependencies
        };

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using (var zip = ZipFile.Open(outputPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("modrinth.index.json");
            using (var stream = entry.Open())
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest,
                    new JsonSerializerOptions { WriteIndented = true });
                stream.Write(bytes);
            }

            foreach (var (source, relative) in overrides)
            {
                ct.ThrowIfCancellationRequested();
                zip.CreateEntryFromFile(source, "overrides/" + relative.Replace('\\', '/'),
                    CompressionLevel.Optimal);
            }
        }

        return new MrpackResult(outputPath, files.Count, overrideMods, overrideModBytes);
    }

    private static void AddLoaderDependency(JsonObject dependencies, string versionId, string? loader)
    {
        var family = loader?.ToLowerInvariant() ?? "";

        if (family.Contains("fabric") || versionId.Contains("fabric-loader"))
        {
            var version = ExtractBetween(versionId, "fabric-loader-");
            if (!string.IsNullOrEmpty(version)) dependencies["fabric-loader"] = version;
        }
        else if (family.Contains("quilt") || versionId.Contains("quilt-loader"))
        {
            var version = ExtractBetween(versionId, "quilt-loader-");
            if (!string.IsNullOrEmpty(version)) dependencies["quilt-loader"] = version;
        }
        else if (family.Contains("neoforge") || versionId.Contains("neoforge"))
        {
            var version = ExtractAfter(versionId, "neoforge-");
            if (!string.IsNullOrEmpty(version)) dependencies["neoforge"] = version;
        }
        else if (family.Contains("forge") || versionId.Contains("forge"))
        {
            var version = ExtractAfter(versionId, "forge-");
            if (!string.IsNullOrEmpty(version)) dependencies["forge"] = version;
        }
    }

    /// <summary>fabric-loader-0.16.9-1.21.1 → 0.16.9</summary>
    private static string ExtractBetween(string id, string prefix)
    {
        var start = id.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return "";

        start += prefix.Length;
        var rest = id[start..];
        var dash = rest.LastIndexOf('-');
        return dash <= 0 ? rest : rest[..dash];
    }

    private static string ExtractAfter(string id, string marker)
    {
        var start = id.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return start < 0 ? "" : id[(start + marker.Length)..];
    }
}
