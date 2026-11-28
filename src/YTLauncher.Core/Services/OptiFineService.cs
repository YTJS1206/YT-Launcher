using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YTLauncher.Core.Services;

public sealed record OptiFineBuild(string McVersion, string Type, string Patch, string FileName)
{
    public string VersionId => $"{McVersion}-OptiFine_{Type}_{Patch}";
}

/// <summary>
/// OptiFine：官网有反爬，走 BMCLAPI 镜像拿 jar；
/// 再用官方自带的 optifine.Patcher 在无界面模式下打补丁，不需要运行图形安装器。
/// </summary>
public sealed class OptiFineService
{
    private const string Mirror = "https://bmclapi2.bangbang93.com";

    private readonly VersionInstaller _installer;
    private readonly HttpClient _http;

    public OptiFineService(VersionInstaller installer, HttpClient? http = null)
    {
        _installer = installer;
        _http = http ?? HttpClientProvider.Shared;
    }

    public async Task<List<OptiFineBuild>> GetBuildsAsync(string mcVersion, CancellationToken ct = default)
    {
        var json = await _http.GetStringAsync($"{Mirror}/optifine/versionList", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var result = new List<OptiFineBuild>();

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var version = item.TryGetProperty("mcversion", out var v) ? v.GetString() : null;
            if (!string.Equals(version, mcVersion, StringComparison.OrdinalIgnoreCase)) continue;

            var type = item.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            var patch = item.TryGetProperty("patch", out var p) ? p.GetString() ?? "" : "";
            var file = item.TryGetProperty("filename", out var f) ? f.GetString() ?? "" : "";

            if (type != "HD_U" || string.IsNullOrEmpty(patch)) continue; // 只要正式版
            result.Add(new OptiFineBuild(version!, type, patch, file));
        }

        return result.OrderByDescending(b => b.Patch, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>下载 OptiFine jar、打补丁、生成可启动的版本。</summary>
    public async Task<string> InstallAsync(string mcVersion, string javaPath,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        var builds = await GetBuildsAsync(mcVersion, ct).ConfigureAwait(false);
        var build = builds.FirstOrDefault()
            ?? throw new InvalidOperationException($"OptiFine 没有 {mcVersion} 的正式版");

        progress?.Report(new InstallProgress("OptiFine", 0, 0, $"下载 {build.FileName}"));

        var cache = Path.Combine(_installer.Root, "cache", "optifine");
        Directory.CreateDirectory(cache);

        var optifineJar = Path.Combine(cache, build.FileName);
        if (!File.Exists(optifineJar))
        {
            var bytes = await _http.GetByteArrayAsync(
                $"{Mirror}/optifine/{mcVersion}/{build.Type}/{build.Patch}", ct).ConfigureAwait(false);

            await File.WriteAllBytesAsync(optifineJar, bytes, ct).ConfigureAwait(false);
        }

        // 原版客户端 jar 必须在
        var vanillaJar = Path.Combine(_installer.VersionsDir, mcVersion, mcVersion + ".jar");
        if (!File.Exists(vanillaJar))
            throw new InvalidOperationException($"先安装原版 {mcVersion}，OptiFine 要基于它的客户端 jar 打补丁");

        var versionDir = Path.Combine(_installer.VersionsDir, build.VersionId);
        Directory.CreateDirectory(versionDir);
        var patchedJar = Path.Combine(versionDir, build.VersionId + ".jar");

        progress?.Report(new InstallProgress("OptiFine", 0, 0, "打补丁（可能需要一两分钟）"));

        var code = await ProcessRunner.RunAsync(javaPath, new[]
        {
            "-cp", optifineJar,
            "optifine.Patcher",
            vanillaJar, optifineJar, patchedJar
        }, _installer.Root, null, ct).ConfigureAwait(false);

        if (code != 0 || !File.Exists(patchedJar))
            throw new InvalidOperationException($"OptiFine 打补丁失败（退出码 {code}）");

        progress?.Report(new InstallProgress("OptiFine", 0, 0, "生成版本配置"));
        await WriteVersionJsonAsync(build, versionDir, ct).ConfigureAwait(false);

        return build.VersionId;
    }

    private async Task WriteVersionJsonAsync(OptiFineBuild build, string versionDir, CancellationToken ct)
    {
        var vanillaJson = Path.Combine(_installer.VersionsDir, build.McVersion, build.McVersion + ".json");
        string releaseTime = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz");

        if (File.Exists(vanillaJson))
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(vanillaJson, ct).ConfigureAwait(false));
            if (doc.RootElement.TryGetProperty("releaseTime", out var rt)) releaseTime = rt.GetString() ?? releaseTime;
        }

        var json = new JsonObject
        {
            ["id"] = build.VersionId,
            ["inheritsFrom"] = build.McVersion,
            ["type"] = "release",
            ["mainClass"] = "net.minecraft.launchwrapper.Launch",
            ["time"] = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz"),
            ["releaseTime"] = releaseTime,
            ["libraries"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "net.minecraft:launchwrapper:1.12",
                    ["url"] = "https://bmclapi2.bangbang93.com/libraries/"
                }
            },
            ["arguments"] = new JsonObject
            {
                ["game"] = new JsonArray("--tweakClass", "optifine.OptiFineTweaker")
            }
        };

        var path = Path.Combine(versionDir, build.VersionId + ".json");
        await File.WriteAllTextAsync(path, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), ct)
            .ConfigureAwait(false);
    }
}
