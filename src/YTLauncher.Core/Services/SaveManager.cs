using System.IO.Compression;

namespace YTLauncher.Core.Services;

public sealed record SaveEntry(string Name, string Path, DateTime LastWrite, long SizeBytes,
    string GameVersion = "", bool Hardcore = false);

/// <summary>存档扫描与备份（打包成 zip 放到实例的 backups 目录）。</summary>
public static class SaveManager
{
    public static List<SaveEntry> Scan(string savesDir)
    {
        var result = new List<SaveEntry>();
        if (!Directory.Exists(savesDir)) return result;

        foreach (var dir in Directory.EnumerateDirectories(savesDir))
        {
            var info = new DirectoryInfo(dir);
            var levelDat = Path.Combine(dir, "level.dat");
            var summary = File.Exists(levelDat) ? NbtReader.ReadSaveInfo(levelDat) : null;

            result.Add(new SaveEntry(
                summary?.LevelName ?? info.Name,
                dir,
                summary?.LastPlayed.LocalDateTime ?? info.LastWriteTime,
                DirectorySize(dir),
                summary?.Version ?? "",
                summary?.Hardcore ?? false));
        }

        return result.OrderByDescending(s => s.LastWrite).ToList();
    }

    public static string Backup(string savePath, string backupsDir)
    {
        Directory.CreateDirectory(backupsDir);

        var name = Path.GetFileName(savePath.TrimEnd(Path.DirectorySeparatorChar));
        var file = Path.Combine(backupsDir, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

        // 同一秒内点两次会撞名，加序号避开
        var index = 1;
        while (File.Exists(file))
            file = Path.Combine(backupsDir, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}-{index++}.zip");

        ZipFile.CreateFromDirectory(savePath, file, CompressionLevel.Optimal, includeBaseDirectory: true);
        return file;
    }

    private static long DirectorySize(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Sum(f =>
                {
                    try
                    {
                        return new FileInfo(f).Length;
                    }
                    catch (IOException)
                    {
                        return 0L;
                    }
                });
        }
        catch (IOException)
        {
            return 0;
        }
    }
}

public sealed record BackupEntry(string FileName, string Path, DateTime Time, long Size);

public static class BackupArchive
{
    public static List<BackupEntry> List(string backupsDir)
    {
        if (!Directory.Exists(backupsDir)) return new List<BackupEntry>();

        return Directory.EnumerateFiles(backupsDir, "*.zip")
            .Select(p =>
            {
                var info = new FileInfo(p);
                return new BackupEntry(info.Name, p, info.LastWriteTime, info.Length);
            })
            .OrderByDescending(b => b.Time)
            .ToList();
    }

    /// <summary>把备份 zip 还原到 saves 目录，返回还原后的存档名。</summary>
    public static string Restore(string backupZip, string savesDir)
    {
        Directory.CreateDirectory(savesDir);

        var temp = Path.Combine(Path.GetTempPath(), "yt-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);

        try
        {
            ZipFile.ExtractToDirectory(backupZip, temp);

            var roots = Directory.GetDirectories(temp);
            var rootFiles = Directory.GetFiles(temp);
            var source = roots.Length == 1 && rootFiles.Length == 0 ? roots[0] : temp;
            var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));

            if (string.IsNullOrEmpty(name) || name == Path.GetFileName(temp))
                name = Path.GetFileNameWithoutExtension(backupZip);

            var target = Path.Combine(savesDir, name);
            if (Directory.Exists(target))
                target = Path.Combine(savesDir, $"{name}-restored-{DateTime.Now:yyyyMMdd-HHmmss}");

            MoveOrCopy(source, target);
            return Path.GetFileName(target);
        }
        finally
        {
            try
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>同盘直接 Move，跨盘（临时目录在 C:、游戏在 D:）退回复制。</summary>
    private static void MoveOrCopy(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
        }
        catch (IOException)
        {
            Directory.CreateDirectory(target);

            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var dest = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, overwrite: true);
            }
        }
    }
}
