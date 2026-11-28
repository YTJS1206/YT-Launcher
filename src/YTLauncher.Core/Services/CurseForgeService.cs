using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record CurseForgeProject(
    long Id, string Name, string Summary, long Downloads, string Author);

public sealed record CurseForgeFile(
    long Id, string DisplayName, string FileName, string? DownloadUrl, long Length);

/// <summary>
/// CurseForge 官方 API：需要申请 API Key（console.curseforge.com），放在设置里。
/// 没有 key 时所有请求都会 403。
/// </summary>
public sealed class CurseForgeService
{
    private const string BaseUrl = "https://api.curseforge.com/v1";
    private const int MinecraftGameId = 432;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly string _apiKey;

    public CurseForgeService(string apiKey, HttpClient? http = null)
    {
        _apiKey = apiKey;
        _http = http ?? HttpClientProvider.Shared;
    }

    public static int ClassIdFor(string type) => type switch
    {
        "resourcepack" => 12,
        "shader" => 6552,
        "world" => 17,
        "modpack" => 4471,
        _ => 6
    };

    /// <summary>mod 加载器编号：1 Forge / 4 Fabric / 5 Quilt / 6 NeoForge。</summary>
    public static int? LoaderIdFor(string? loader) => loader?.ToLowerInvariant() switch
    {
        "forge" => 1,
        "fabric" => 4,
        "quilt" => 5,
        "neoforge" => 6,
        _ => null
    };

    public async Task<List<CurseForgeProject>> SearchAsync(string query, string type,
        string? gameVersion, string? loader, int pageSize = 20, CancellationToken ct = default)
    {
        var url = $"{BaseUrl}/mods/search?gameId={MinecraftGameId}&classId={ClassIdFor(type)}" +
                  $"&searchFilter={Uri.EscapeDataString(query)}&sortField=2&sortOrder=desc&pageSize={pageSize}";

        if (!string.IsNullOrEmpty(gameVersion))
            url += "&gameVersion=" + Uri.EscapeDataString(gameVersion);

        var loaderId = LoaderIdFor(loader);
        if (loaderId is not null) url += "&modLoaderType=" + loaderId;

        var json = await GetAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var result = new List<CurseForgeProject>();
        if (!doc.RootElement.TryGetProperty("data", out var data)) return result;

        foreach (var item in data.EnumerateArray())
        {
            var author = "";
            if (item.TryGetProperty("authors", out var authors) && authors.GetArrayLength() > 0)
                author = authors[0].TryGetProperty("name", out var name) ? name.GetString() ?? "" : "";

            result.Add(new CurseForgeProject(
                item.GetProperty("id").GetInt64(),
                item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                item.TryGetProperty("summary", out var s) ? s.GetString() ?? "" : "",
                item.TryGetProperty("downloadCount", out var d) ? d.GetInt64() : 0,
                author));
        }

        return result;
    }

    public async Task<List<CurseForgeFile>> GetFilesAsync(long modId, string? gameVersion,
        string? loader, CancellationToken ct = default)
    {
        var url = $"{BaseUrl}/mods/{modId}/files?pageSize=20";

        if (!string.IsNullOrEmpty(gameVersion))
            url += "&gameVersion=" + Uri.EscapeDataString(gameVersion);

        var loaderId = LoaderIdFor(loader);
        if (loaderId is not null) url += "&modLoaderType=" + loaderId;

        var json = await GetAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var result = new List<CurseForgeFile>();
        if (!doc.RootElement.TryGetProperty("data", out var data)) return result;

        foreach (var item in data.EnumerateArray())
        {
            result.Add(new CurseForgeFile(
                item.GetProperty("id").GetInt64(),
                item.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : "",
                item.TryGetProperty("fileName", out var fn) ? fn.GetString() ?? "" : "",
                item.TryGetProperty("downloadUrl", out var du) && du.ValueKind == JsonValueKind.String
                    ? du.GetString()
                    : null,
                item.TryGetProperty("fileLength", out var fl) ? fl.GetInt64() : 0));
        }

        return result;
    }

    /// <summary>作者禁止直链时，用这个接口换一个带签名的下载地址。</summary>
    public async Task<string?> GetDownloadUrlAsync(long modId, long fileId, CancellationToken ct = default)
    {
        var json = await GetAsync($"{BaseUrl}/mods/{modId}/files/{fileId}/download-url", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        return doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String
            ? data.GetString()
            : null;
    }

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Accept.ParseAdd("application/json");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);

        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            throw new InvalidOperationException("CurseForge 拒绝了请求，检查设置里的 API Key 是否正确");

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }
}
