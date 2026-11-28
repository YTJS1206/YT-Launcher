using System.Net.Http.Json;
using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>拉取版本清单和单个版本描述。</summary>
public sealed class ManifestClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public bool UseMirror { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ManifestClient(HttpClient? http = null)
    {
        _ownsHttp = false;
        _http = http ?? HttpClientProvider.Shared;
    }

    public async Task<VersionManifest> GetManifestAsync(CancellationToken ct = default)
    {
        var url = UseMirror ? Endpoints.MirrorManifest : Endpoints.OfficialManifest;
        var manifest = await _http.GetFromJsonAsync<VersionManifest>(url, JsonOptions, ct).ConfigureAwait(false);
        return manifest ?? throw new InvalidDataException("版本清单解析失败");
    }

    public async Task<VersionDetail> GetVersionAsync(string url, CancellationToken ct = default)
    {
        if (UseMirror) url = Endpoints.ToMirror(url);
        var json = await _http.GetStringAsync(url, ct).ConfigureAwait(false);
        var detail = JsonSerializer.Deserialize<VersionDetail>(json, JsonOptions);
        return detail ?? throw new InvalidDataException($"版本描述解析失败：{url}");
    }

    /// <summary>同时返回原始 json，便于保存到版本目录供下次离线启动。</summary>
    public async Task<(VersionDetail Detail, string Json)> GetVersionWithJsonAsync(string url, CancellationToken ct = default)
    {
        if (UseMirror) url = Endpoints.ToMirror(url);
        var json = await _http.GetStringAsync(url, ct).ConfigureAwait(false);
        var detail = JsonSerializer.Deserialize<VersionDetail>(json, JsonOptions)
                     ?? throw new InvalidDataException($"版本描述解析失败：{url}");
        return (detail, json);
    }

    /// <summary>读取磁盘上已保存的版本 json（实例启动时需要，避免每次联网）。</summary>
    public static VersionDetail ReadLocal(string jsonPath)
    {
        var json = File.ReadAllText(jsonPath);
        var detail = JsonSerializer.Deserialize<VersionDetail>(json, JsonOptions);
        return detail ?? throw new InvalidDataException($"本地版本描述损坏：{jsonPath}");
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
