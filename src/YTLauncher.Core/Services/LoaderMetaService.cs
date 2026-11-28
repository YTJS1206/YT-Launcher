using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

public sealed record LoaderVersion(string Version, bool Stable);

/// <summary>
/// Fabric / Quilt 的 meta 接口（两者结构一致，只有域名和版本号不同）。
/// 返回的 profile 是 inheritsFrom 版本，需要和原版合并。
/// </summary>
public sealed class LoaderMetaService
{
    public static LoaderMetaService Fabric { get; } =
        new("Fabric", "https://meta.fabricmc.net/v2/versions/loader");

    public static LoaderMetaService Quilt { get; } =
        new("Quilt", "https://meta.quiltmc.org/v3/versions/loader");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _baseUrl;
    private readonly HttpClient _http;

    public string Name { get; }

    private LoaderMetaService(string name, string baseUrl, HttpClient? http = null)
    {
        Name = name;
        _baseUrl = baseUrl;
        _http = http ?? HttpClientProvider.Shared;
    }

    public async Task<List<LoaderVersion>> GetLoadersAsync(string gameVersion, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var json = await _http.GetStringAsync($"{_baseUrl}/{gameVersion}", timeout.Token).ConfigureAwait(false);
        var items = JsonSerializer.Deserialize<List<LoaderEntry>>(json, JsonOptions) ?? new List<LoaderEntry>();

        return items.Select(i => new LoaderVersion(i.Loader.Version, i.Loader.Stable)).ToList();
    }

    public async Task<VersionDetail> GetProfileAsync(string gameVersion, string loaderVersion,
        CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var json = await _http
            .GetStringAsync($"{_baseUrl}/{gameVersion}/{loaderVersion}/profile/json", timeout.Token)
            .ConfigureAwait(false);

        return JsonSerializer.Deserialize<VersionDetail>(json, JsonOptions)
               ?? throw new InvalidDataException($"{Name} profile 解析失败");
    }

    private sealed class LoaderEntry
    {
        public LoaderInfo Loader { get; set; } = new();
    }

    private sealed class LoaderInfo
    {
        public string Version { get; set; } = "";
        public bool Stable { get; set; }
    }
}
