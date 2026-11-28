using System.Xml.Linq;

namespace YTLauncher.Core.Services;

public sealed record NeoForgeBuild(string McVersion, string NeoVersion)
{
    public string Id => $"neoforge-{NeoVersion}";

    public string InstallerUrl =>
        $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{NeoVersion}/" +
        $"neoforge-{NeoVersion}-installer.jar";
}

/// <summary>
/// NeoForge 版本查询。版本号规则：MC 1.20.4 → 20.4.x，MC 1.21.1 → 21.1.x。
/// 安装同样交给官方 installer 的 --installClient 模式。
/// </summary>
public sealed class NeoForgeService
{
    private const string MetadataUrl =
        "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml";

    private readonly HttpClient _http;
    private List<string>? _versions;

    public NeoForgeService(HttpClient? http = null) => _http = http ?? HttpClientProvider.Shared;

    public async Task<NeoForgeBuild?> GetBuildAsync(string mcVersion, CancellationToken ct = default)
    {
        var prefix = PrefixOf(mcVersion);

        var versions = await GetVersionsAsync(ct).ConfigureAwait(false);
        var candidates = versions
            .Where(v => v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // 优先正式版，只有全是 beta 才退而求其次
        var releases = candidates.Where(v => !v.Contains('-')).ToList();
        if (releases.Count > 0) candidates = releases;

        var match = candidates.OrderByDescending(ParseVersion).FirstOrDefault();

        return match is null ? null : new NeoForgeBuild(mcVersion, match);
    }

    /// <summary>1.20.4 → 20.4.；26.3 → 26.3.</summary>
    private static string PrefixOf(string mcVersion)
    {
        var trimmed = mcVersion.StartsWith("1.", StringComparison.Ordinal) ? mcVersion[2..] : mcVersion;
        return trimmed + ".";
    }

    private static Version ParseVersion(string text)
    {
        var parts = text.Split('.');
        if (parts.Length >= 3 &&
            int.TryParse(parts[0], out var major) &&
            int.TryParse(parts[1], out var minor) &&
            int.TryParse(parts[2], out var patch))
            return new Version(major, minor, patch);

        return new Version(0, 0, 0);
    }

    private async Task<List<string>> GetVersionsAsync(CancellationToken ct)
    {
        if (_versions is not null) return _versions;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        var xml = await _http.GetStringAsync(MetadataUrl, timeout.Token).ConfigureAwait(false);
        var doc = XDocument.Parse(xml);

        _versions = doc.Descendants("version")
            .Select(e => e.Value.Trim())
            .Where(v => v.Length > 0)
            .ToList();

        return _versions;
    }
}
