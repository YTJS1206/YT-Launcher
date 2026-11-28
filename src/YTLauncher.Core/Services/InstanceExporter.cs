using System.IO.Compression;
using System.Text.Json;

namespace YTLauncher.Core.Services;

/// <summary>把实例打成 zip：内容目录 + 版本 json + 实例设置 + ytpack.json 清单。</summary>
public static class InstanceExporter
{
    private static readonly string[] IncludeDirs = { "mods", "config", "resourcepacks", "shaderpacks", "saves" };

    public static string Export(string gameRoot, string instanceId, string exportsDir,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(exportsDir);

        var safeName = string.Concat(instanceId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var file = Path.Combine(exportsDir, $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

        var instanceDir = Path.Combine(gameRoot, "instances", instanceId);

        using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
        {
            // 清单
            var manifest = new
            {
                format = 1,
                id = instanceId,
                exportedAt = DateTimeOffset.Now
            };

            var entry = zip.CreateEntry("ytpack.json");
            using (var stream = entry.Open())
                JsonSerializer.Serialize(stream, manifest, new JsonSerializerOptions { WriteIndented = true });

            // 内容
            foreach (var dirName in IncludeDirs)
            {
                var dir = Path.Combine(instanceDir, dirName);
                if (!Directory.Exists(dir)) continue;

                foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    var relative = Path.Combine("instances", instanceId, dirName,
                        Path.GetRelativePath(dir, path));
                    zip.CreateEntryFromFile(path, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                }
            }

            // 版本 json 和实例设置，导入后要能直接启动
            var versionJson = Path.Combine(gameRoot, "versions", instanceId, instanceId + ".json");
            if (File.Exists(versionJson))
                zip.CreateEntryFromFile(versionJson, $"versions/{instanceId}/{instanceId}.json",
                    CompressionLevel.Optimal);

            var settings = Path.Combine(instanceDir, "instance.json");
            if (File.Exists(settings))
                zip.CreateEntryFromFile(settings, $"instances/{instanceId}/instance.json",
                    CompressionLevel.Optimal);
        }

        return file;
    }
}
