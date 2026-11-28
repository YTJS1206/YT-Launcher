using System.IO.Compression;
using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record ImportedInstance(string Id, int Files);

/// <summary>导入实例 zip（配 InstanceExporter 使用）：解压到游戏根目录，路径做越界防护。</summary>
public static class InstanceImporter
{
    public static ImportedInstance Import(string zipPath, string gameRoot)
    {
        using var zip = ZipFile.OpenRead(zipPath);

        var manifest = zip.GetEntry("ytpack.json")
                       ?? throw new InvalidDataException("不是 YT Launcher 导出的实例包（缺 ytpack.json）");

        string id;
        using (var stream = manifest.Open())
        using (var doc = JsonDocument.Parse(stream))
        {
            id = doc.RootElement.TryGetProperty("id", out var v) ? v.GetString() ?? "" : "";
        }

        if (string.IsNullOrWhiteSpace(id))
            id = Path.GetFileNameWithoutExtension(zipPath);

        var root = Path.GetFullPath(gameRoot);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        var count = 0;

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            if (entry.FullName.Equals("ytpack.json", StringComparison.OrdinalIgnoreCase)) continue;

            var dest = Path.GetFullPath(Path.Combine(gameRoot,
                entry.FullName.Replace('/', Path.DirectorySeparatorChar)));

            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
            count++;
        }

        Directory.CreateDirectory(Path.Combine(gameRoot, "instances", id));
        return new ImportedInstance(id, count);
    }
}
