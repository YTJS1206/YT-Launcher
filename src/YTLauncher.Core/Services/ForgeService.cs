using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record ForgeBuild(string McVersion, string ForgeVersion)
{
    /// <summary>Forge 安装器生成的版本目录名，例如 1.20.1-forge-47.4.28。</summary>
    public string Id => $"{McVersion}-forge-{ForgeVersion}";

    public string InstallerUrl =>
        $"https://maven.minecraftforge.net/net/minecraftforge/forge/{McVersion}-{ForgeVersion}/" +
        $"forge-{McVersion}-{ForgeVersion}-installer.jar";
}

/// <summary>
/// Forge 版本查询。安装本身交给官方 installer（headless: --installClient）。
/// </summary>
public sealed class ForgeService
{
    private const string PromotionsUrl = "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json";

    private readonly HttpClient _http;
    private Dictionary<string, string>? _promotions;

    public ForgeService(HttpClient? http = null) => _http = http ?? HttpClientProvider.Shared;

    /// <summary>优先推荐版，没有就用最新版。</summary>
    public async Task<ForgeBuild?> GetBuildAsync(string mcVersion, CancellationToken ct = default)
    {
        var promotions = await GetPromotionsAsync(ct).ConfigureAwait(false);

        var version = promotions.TryGetValue($"{mcVersion}-recommended", out var rec) ? rec
            : promotions.TryGetValue($"{mcVersion}-latest", out var latest) ? latest
            : null;

        return version is null ? null : new ForgeBuild(mcVersion, version);
    }

    private async Task<Dictionary<string, string>> GetPromotionsAsync(CancellationToken ct)
    {
        if (_promotions is not null) return _promotions;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var json = await _http.GetStringAsync(PromotionsUrl, timeout.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (doc.RootElement.TryGetProperty("promos", out var promos))
        {
            foreach (var property in promos.EnumerateObject())
                result[property.Name] = property.Value.GetString() ?? "";
        }

        _promotions = result;
        return result;
    }
}
