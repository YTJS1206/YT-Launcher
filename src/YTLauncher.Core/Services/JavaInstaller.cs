using System.Formats.Tar;
using System.Net;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace YTLauncher.Core.Services;

public sealed record JavaDownloadProgress(long Bytes, long Total)
{
    public double Percent => Total <= 0 ? 0 : Math.Clamp(Bytes * 100.0 / Total, 0, 100);
}

/// <summary>
/// 从 Adoptium（Eclipse Temurin）下载 JRE 并解压到本地，
/// 用完后启动器自己管理，不依赖系统安装的 Java。
/// </summary>
public sealed class JavaInstaller : IDisposable
{
    private const string ApiBase = "https://api.adoptium.net/v3/binary/latest";

    private readonly HttpClient _http;

    public string RuntimeRoot { get; }

    public JavaInstaller(string runtimeRoot, HttpClient? http = null)
    {
        RuntimeRoot = Path.GetFullPath(runtimeRoot);
        // JRE 是几十到几百 MB 的归档，走下载专用 client（不解压、长超时）
        _http = http ?? HttpClientProvider.Download;
    }

    /// <summary>扫描启动器自己下载过的 JRE。</summary>
    public List<JavaInfo> Installed()
    {
        var result = new List<JavaInfo>();
        if (!Directory.Exists(RuntimeRoot)) return result;

        foreach (var dir in Directory.EnumerateDirectories(RuntimeRoot))
        {
            var exe = FindJavaExecutable(dir);
            if (exe is null) continue;

            var info = JavaLocator.Probe(exe);
            if (info is not null) result.Add(info);
        }

        return result.OrderBy(j => j.MajorVersion).ToList();
    }

    /// <summary>确保本地有指定主版本的 JRE，没有就下载。</summary>
    public async Task<JavaInfo> EnsureAsync(int major, IProgress<JavaDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var existing = Installed().FirstOrDefault(j => j.MajorVersion == major);
        if (existing is not null) return existing;

        var os = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "mac" : "linux";

        var targetDir = Path.Combine(RuntimeRoot, $"jre-{major}");
        var tempArchive = Path.Combine(Path.GetTempPath(), $"ytlauncher-jre-{major}.bin");

        // 不是每个平台都有 JRE / 原生架构：例如 Windows ARM64 只有 21 的 JRE，
        // Java 8 根本没有 aarch64 版本，这时退回 x64（Windows 会用仿真跑）。
        var candidates = BuildCandidates(os);

        try
        {
            foreach (var (arch, image) in candidates)
            {
                ct.ThrowIfCancellationRequested();

                var url = $"{ApiBase}/{major}/ga/{os}/{arch}/{image}/hotspot/normal/eclipse";
                try
                {
                    await DownloadAsync(url, tempArchive, progress, ct).ConfigureAwait(false);
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
                {
                    continue; // 这个组合没有产物，换下一个
                }

                if (Directory.Exists(targetDir)) Directory.Delete(targetDir, recursive: true);
                Directory.CreateDirectory(targetDir);

                // Windows 给 zip，Linux/macOS 给 tar.gz，按文件头判断
                ExtractArchive(tempArchive, targetDir);

                var exe = FindJavaExecutable(targetDir)
                          ?? throw new InvalidDataException($"下载的压缩包里找不到 java：{targetDir}");

                return JavaLocator.Probe(exe)
                       ?? throw new InvalidDataException($"JRE 无法运行：{exe}");
            }

            throw new InvalidOperationException($"Adoptium 上找不到 Java {major} 的可下载包（{os}）");
        }
        finally
        {
            try
            {
                if (File.Exists(tempArchive)) File.Delete(tempArchive);
            }
            catch (IOException)
            {
                // 临时文件删不掉不影响使用
            }
        }
    }

    private static List<(string Arch, string Image)> BuildCandidates(string os)
    {
        var list = new List<(string, string)>();
        var nativeArch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "aarch64" : "x64";

        // Windows 上统一用 x64 JRE：ARM 设备没有 Java 8 的原生产物，
        // 而且游戏库按 x64 选，JVM 架构必须跟着一致
        if (nativeArch == "aarch64" && !os.Equals("windows", StringComparison.OrdinalIgnoreCase))
        {
            list.Add(("aarch64", "jre"));
            list.Add(("aarch64", "jdk"));
        }

        // x64 兜底：ARM 设备上 Java 8/17 往往只有 x64 产物
        list.Add(("x64", "jre"));
        list.Add(("x64", "jdk"));
        return list;
    }

    private async Task DownloadAsync(string url, string destPath, IProgress<JavaDownloadProgress>? progress,
        CancellationToken ct)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("没有这个产物", null, HttpStatusCode.NotFound);

        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1;
        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var target = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None,
            81920, FileOptions.Asynchronous);

        var buffer = new byte[81920];
        long written = 0;
        long lastReported = -1;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            written += read;

            if (written - lastReported >= 1024 * 1024 || written == total)
            {
                progress?.Report(new JavaDownloadProgress(written, total));
                lastReported = written;
            }
        }
    }

    private static void ExtractArchive(string archivePath, string targetDir)
    {
        using var stream = File.OpenRead(archivePath);
        var magic = new byte[2];
        var read = stream.Read(magic, 0, 2);
        stream.Position = 0;

        if (read >= 2 && magic[0] == 0x50 && magic[1] == 0x4B) // "PK" → zip
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            zip.ExtractToDirectory(targetDir, overwriteFiles: true);
        }
        else if (read >= 2 && magic[0] == 0x1F && magic[1] == 0x8B) // gzip → tar.gz
        {
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, targetDir, overwriteFiles: true);
        }
        else
        {
            throw new InvalidDataException("下载到的 JRE 压缩包格式无法识别");
        }
    }

    private static string? FindJavaExecutable(string root)
    {
        var fileName = OperatingSystem.IsWindows() ? "java.exe" : "java";
        try
        {
            return Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        // HttpClient 由全局池管理，这里没有需要释放的资源
    }
}
