namespace YTLauncher.Core.Services;

public sealed record PackEntry(string FileName, string Path, bool Enabled, long Size);

/// <summary>资源包 / 光影包的扫描与启停（改名 .disabled，不破坏文件）。</summary>
public static class PackManager
{
    public static List<PackEntry> Scan(string dir)
    {
        var result = new List<PackEntry>();
        if (!Directory.Exists(dir)) return result;

        foreach (var path in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(path);
            var enabled = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            var disabled = name.EndsWith(".zip.disabled", StringComparison.OrdinalIgnoreCase);
            if (!enabled && !disabled) continue;

            result.Add(new PackEntry(name, path, enabled, new FileInfo(path).Length));
        }

        return result.OrderByDescending(p => p.Enabled)
            .ThenBy(p => p.FileName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static string Toggle(string path)
    {
        const string suffix = ".disabled";

        if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            var target = path[..^suffix.Length];
            if (File.Exists(target)) throw new IOException("已存在同名启用文件");
            File.Move(path, target);
            return target;
        }

        var disabledPath = path + suffix;
        if (File.Exists(disabledPath)) throw new IOException("已存在同名禁用文件");
        File.Move(path, disabledPath);
        return disabledPath;
    }
}
