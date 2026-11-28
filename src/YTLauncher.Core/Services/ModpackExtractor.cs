using System.IO.Compression;

namespace YTLauncher.Core.Services;

/// <summary>整合包里的覆盖文件（overrides / client-overrides）解压到实例目录。</summary>
public static class ModpackExtractor
{
    public static int ExtractOverrides(string packPath, string targetDir)
    {
        var root = Path.GetFullPath(targetDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        var count = 0;

        using var zip = ZipFile.OpenRead(packPath);

        // overrides 先解，client-overrides 后解，后者覆盖前者
        foreach (var prefix in new[] { "overrides/", "client-overrides/" })
        {
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (prefix == "overrides/" &&
                    entry.FullName.StartsWith("client-overrides/", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrEmpty(entry.Name)) continue;

                var relative = entry.FullName[prefix.Length..];
                var dest = Path.GetFullPath(Path.Combine(targetDir,
                    relative.Replace('/', Path.DirectorySeparatorChar)));

                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
                count++;
            }
        }

        return count;
    }
}
