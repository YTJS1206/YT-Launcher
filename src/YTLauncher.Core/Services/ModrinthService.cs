using System.Text.Json;
using System.Text.Json.Serialization;

namespace YTLauncher.Core.Services;

public sealed record ModrinthProject(
    string Id, string Slug, string Title, string Description,
    string Author, long Downloads, string? IconUrl,
    string? Updated = null, List<string>? Versions = null, List<string>? Categories = null);

public sealed record ModrinthFile(string Url, string FileName, long Size, string? Sha1, string? Sha512 = null)
{
    /// <summary>远端给的文件名只取最后一段，防止 ../ 越界。</summary>
    public string SafeFileName => Path.GetFileName(FileName.Replace('\\', '/'));
}

public sealed record ModrinthDependency(string? ProjectId, string? VersionId, string DependencyType);

public sealed record ModrinthVersion(
    string Id, string VersionNumber, string VersionType,
    List<string> GameVersions, List<string> Loaders,
    List<ModrinthFile> Files, List<ModrinthDependency> Dependencies);

/// <summary>Modrinth 的 sha1 藏在 hashes 对象里，模型是平铺的，需要手动映射。</summary>
internal sealed class ModrinthFileConverter : JsonConverter<ModrinthFile>
{
    public override ModrinthFile Read(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;

        var url = root.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
        var name = root.TryGetProperty("filename", out var f) ? f.GetString() ?? "" : "";
        var size = root.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number
            ? s.GetInt64()
            : 0;

        string? sha1 = null;
        string? sha512 = null;

        if (root.TryGetProperty("hashes", out var hashes))
        {
            if (hashes.TryGetProperty("sha1", out var sha) && sha.ValueKind != JsonValueKind.Null)
                sha1 = sha.GetString();

            if (hashes.TryGetProperty("sha512", out var sha2) && sha2.ValueKind != JsonValueKind.Null)
                sha512 = sha2.GetString();
        }

        return new ModrinthFile(url, name, size, sha1, sha512);
    }

    public override void Write(Utf8JsonWriter writer, ModrinthFile value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("url", value.Url);
        writer.WriteString("filename", value.FileName);
        writer.WriteNumber("size", value.Size);

        writer.WriteStartObject("hashes");
        if (value.Sha1 is not null) writer.WriteString("sha1", value.Sha1);
        if (value.Sha512 is not null) writer.WriteString("sha512", value.Sha512);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }
}

/// <summary>Modrinth 公开 API（不需要 key，按官方要求带 User-Agent）。</summary>
public sealed class ModrinthService
{
    private const string BaseUrl = "https://api.modrinth.com/v2";

    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new ModrinthFileConverter());
        return options;
    }
    private readonly HttpClient _http;

    public ModrinthService(HttpClient? http = null) => _http = http ?? HttpClientProvider.Shared;

    public async Task<(List<ModrinthProject> Hits, int Total)> SearchAsync(
        string query, string? gameVersion, string? loader, string projectType = "mod",
        int limit = 20, int offset = 0, string index = "relevance", CancellationToken ct = default)
    {
        var facets = new List<List<string>> { new() { $"project_type:{projectType}" } };
        if (!string.IsNullOrEmpty(gameVersion)) facets.Add(new() { $"versions:{gameVersion}" });
        if (!string.IsNullOrEmpty(loader)) facets.Add(new() { $"categories:{loader}" });

        var url = $"{BaseUrl}/search?query={Uri.EscapeDataString(query)}" +
                  $"&facets={Uri.EscapeDataString(JsonSerializer.Serialize(facets))}" +
                  $"&limit={limit}&offset={offset}&index={index}";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        var json = await _http.GetStringAsync(url, timeout.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var hits = new List<ModrinthProject>();
        if (doc.RootElement.TryGetProperty("hits", out var hitArray))
        {
            foreach (var hit in hitArray.EnumerateArray())
            {
                hits.Add(new ModrinthProject(
                    Str(hit, "project_id"),
                    Str(hit, "slug"),
                    Str(hit, "title"),
                    Str(hit, "description"),
                    Str(hit, "author"),
                    hit.TryGetProperty("downloads", out var d) ? d.GetInt64() : 0,
                    hit.TryGetProperty("icon_url", out var icon) ? icon.GetString() : null,
                    hit.TryGetProperty("date_modified", out var upd) ? upd.GetString() : null,
                    StrList(hit, "versions"),
                    StrList(hit, "display_categories")));
            }
        }

        var total = doc.RootElement.TryGetProperty("total_hits", out var t) ? t.GetInt32() : hits.Count;
        return (hits, total);
    }

    public async Task<ModrinthVersion?> GetVersionAsync(string versionId, CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetStringAsync($"{BaseUrl}/version/{versionId}", ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<ModrinthVersion>(json, JsonOptions);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return null;
        }
    }

    public async Task<List<ModrinthVersion>> GetVersionsAsync(string projectId, string? gameVersion,
        string? loader, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrEmpty(gameVersion))
            query.Add("game_versions=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { gameVersion })));
        if (!string.IsNullOrEmpty(loader))
            query.Add("loaders=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loader })));

        var url = $"{BaseUrl}/project/{Uri.EscapeDataString(projectId)}/version";
        if (query.Count > 0) url += "?" + string.Join("&", query);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        var json = await _http.GetStringAsync(url, timeout.Token).ConfigureAwait(false);
        var versions = JsonSerializer.Deserialize<List<VersionDto>>(json, JsonOptions) ?? new List<VersionDto>();

        return versions.Select(v => new ModrinthVersion(
            v.Id,
            v.VersionNumber,
            v.VersionType,
            v.GameVersions,
            v.Loaders,
            v.Files.Where(f => !string.IsNullOrEmpty(f.Url)).Select(f => new ModrinthFile(
                f.Url, f.Filename, f.Size, f.Hashes?.Sha1)).ToList(),
            v.Dependencies.Select(d => new ModrinthDependency(
                d.ProjectId, d.VersionId, d.DependencyType)).ToList()
        )).ToList();
    }

    private static List<string> StrList(JsonElement element, string key)
    {
        var list = new List<string>();
        if (!element.TryGetProperty(key, out var array) || array.ValueKind != JsonValueKind.Array) return list;

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString() ?? "");
        }

        return list;
    }

    private static string Str(JsonElement element, string key) =>
        element.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";

    // ---- 反序列化用的 DTO ----

    private sealed class VersionDto
    {
        public string Id { get; set; } = "";

        [JsonPropertyName("version_number")] public string VersionNumber { get; set; } = "";
        [JsonPropertyName("version_type")] public string VersionType { get; set; } = "";
        [JsonPropertyName("game_versions")] public List<string> GameVersions { get; set; } = new();
        public List<string> Loaders { get; set; } = new();
        public List<FileDto> Files { get; set; } = new();
        public List<DependencyDto> Dependencies { get; set; } = new();
    }

    private sealed class FileDto
    {
        public string Url { get; set; } = "";
        public string Filename { get; set; } = "";
        public long Size { get; set; }
        public HashDto? Hashes { get; set; }
    }

    private sealed class HashDto
    {
        public string? Sha1 { get; set; }
    }

    private sealed class DependencyDto
    {
        [JsonPropertyName("project_id")] public string? ProjectId { get; set; }
        [JsonPropertyName("version_id")] public string? VersionId { get; set; }
        [JsonPropertyName("dependency_type")] public string DependencyType { get; set; } = "";
    }
}
