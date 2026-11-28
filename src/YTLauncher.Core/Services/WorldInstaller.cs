using System.IO.Compression;

namespace YTLauncher.Core.Services;

/// <summary>世界压缩包解压到 saves/，带路径越界防护。</summary>
public static class WorldInstaller
{
    public static string Install(string zipPath, string savesDir, string? name = null)
    {
        Directory.CreateDirectory(savesDir);

        var folder = name ?? Path.GetFileNameWithoutExtension(zipPath);
        folder = string.Concat(folder.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));

        var target = Path.Combine(savesDir, folder);
        if (Directory.Exists(target))
            target = Path.Combine(savesDir, $"{folder}-{DateTime.Now:yyyyMMdd-HHmmss}");

        var root = Path.GetFullPath(target);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        Directory.CreateDirectory(target);

        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var dest = Path.GetFullPath(Path.Combine(target,
                entry.FullName.Replace('/', Path.DirectorySeparatorChar)));

            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }

        return Path.GetFileName(target);
    }
}
