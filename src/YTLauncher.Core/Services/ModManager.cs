namespace YTLauncher.Core.Services;

/// <summary>mods 目录的启停/删除操作（改名 .disabled 实现，不破坏 jar）。</summary>
public static class ModManager
{
    /// <summary>启用/禁用，返回操作后的文件路径。</summary>
    public static string Toggle(string path)
    {
        const string suffix = ".disabled";

        if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            var enabledPath = path[..^suffix.Length];
            if (File.Exists(enabledPath))
                throw new IOException("已经有一个同名且启用的文件");

            File.Move(path, enabledPath);
            return enabledPath;
        }

        var disabledPath = path + suffix;
        if (File.Exists(disabledPath))
            throw new IOException("已经有一个同名且禁用的文件");

        File.Move(path, disabledPath);
        return disabledPath;
    }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
