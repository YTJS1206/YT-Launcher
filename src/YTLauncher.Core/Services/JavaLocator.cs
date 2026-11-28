using System.Diagnostics;
using System.Text.RegularExpressions;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

public sealed record JavaInfo(string Path, int MajorVersion, string? Vendor = null)
{
    public override string ToString() => $"Java {MajorVersion} · {Path}";
}

/// <summary>查找本机 Java，并判断版本是否满足游戏要求。</summary>
public static class JavaLocator
{
    /// <summary>探测单个 java.exe 的超时（毫秒）。卡住的 java.exe 不能被无限等。</summary>
    private const int ProbeTimeoutMs = 3000;

    // 同一个 exe 且修改时间未变就不重复起子进程（启动流程会多次调用 Scan/Installed）
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Mtime, JavaInfo? Info)> ProbeCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>调用 java -version 解析主版本号。</summary>
    public static JavaInfo? Probe(string javaPath)
    {
        if (string.IsNullOrWhiteSpace(javaPath) || !File.Exists(javaPath)) return null;

        string fullPath;
        long mtime;

        try
        {
            fullPath = System.IO.Path.GetFullPath(javaPath);
            mtime = File.GetLastWriteTimeUtc(fullPath).Ticks;
        }
        catch (Exception)
        {
            return null;
        }

        if (ProbeCache.TryGetValue(fullPath, out var cached) && cached.Mtime == mtime)
            return cached.Info;

        var info = ProbeCore(fullPath);
        ProbeCache[fullPath] = (mtime, info);
        return info;
    }

    private static JavaInfo? ProbeCore(string fullPath)
    {
        try
        {
            // java -version 只写 stderr；只重定向一个流，避免顺序读双流死锁
            var psi = new ProcessStartInfo(fullPath, "-version")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = false,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null) return null;

            var stderrTask = process.StandardError.ReadToEndAsync();

            // 超时就强杀，别留僵尸进程；杀完管道会关闭，读取任务随之结束
            if (!process.WaitForExit(ProbeTimeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch (Exception) { }
            }

            string output;
            try
            {
                output = stderrTask.Wait(2000) ? stderrTask.Result : "";
            }
            catch (Exception)
            {
                output = "";
            }

            var match = Regex.Match(output, "version \"(\\d+)(?:\\.(\\d+))?");
            if (!match.Success) return null;

            var first = int.Parse(match.Groups[1].Value);
            var major = first == 1 && match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : first;

            var vendor = output.Contains("Adoptium", StringComparison.OrdinalIgnoreCase) ? "Adoptium"
                : output.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ? "Microsoft"
                : output.Contains("Temurin", StringComparison.OrdinalIgnoreCase) ? "Temurin"
                : output.Contains("Zulu", StringComparison.OrdinalIgnoreCase) ? "Zulu"
                : null;

            return new JavaInfo(fullPath, major, vendor);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>扫描 PATH 与常见安装目录，返回所有找到的 Java（按版本升序）。</summary>
    public static List<JavaInfo> Scan()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrEmpty(javaHome))
            candidates.Add(Path.Combine(javaHome, "bin", ExeName));

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            candidates.Add(Path.Combine(dir, ExeName));

        foreach (var root in CommonInstallRoots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                    candidates.Add(Path.Combine(dir, "bin", ExeName));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return candidates
            .Where(File.Exists)
            .Select(Probe)
            .OfType<JavaInfo>()
            .GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(j => j.MajorVersion)
            .ToList();
    }

    private static IEnumerable<string> CommonInstallRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zulu");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Eclipse Adoptium");
            yield return @"C:\Program Files\BellSoft";
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/Library/Java/JavaVirtualMachines";
            yield return "/opt/homebrew/opt";
        }
        else
        {
            yield return "/usr/lib/jvm";
        }
    }

    private static string ExeName => OperatingSystem.IsWindows() ? "java.exe" : "java";

    /// <summary>
    /// 该版本需要的最低 Java 主版本。prior 为 false 时宽松判断（只要求不低于）。
    /// </summary>
    public static int RequiredMajor(VersionDetail version)
    {
        if (version.JavaVersion?.MajorVersion > 0)
            return version.JavaVersion.MajorVersion;

        var id = version.Id;
        if (id.Contains("1.20.5") || id.Contains("1.20.6") || id.Contains("1.21"))
            return 21;
        if (id.StartsWith("1.17") || id.StartsWith("1.18") || id.StartsWith("1.19") || id.StartsWith("1.20"))
            return 17;

        return 8;
    }

    /// <summary>在候选列表里挑一个满足要求的，优先恰好匹配的版本。</summary>
    public static JavaInfo? PickFor(VersionDetail version, IReadOnlyList<JavaInfo> available)
    {
        var required = RequiredMajor(version);
        return available.Where(j => j.MajorVersion >= required)
                   .OrderBy(j => j.MajorVersion)
                   .FirstOrDefault();
    }
}
