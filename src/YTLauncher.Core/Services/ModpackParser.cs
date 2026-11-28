using System.IO.Compression;
using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record ModpackFile(string Path, string Url, string? Sha1, long Size, string ClientEnv);

public sealed record ModpackInfo(
    string Name,
    string VersionId,
    string GameVersion,
    Dictionary<string, string> Dependencies,
    List<ModpackFile> Files,
    string? Summary);

/// <summary>
/// 解析 Modrinth 整合包（.mrpack）：zip 里的 modrinth.index.json。
/// </summary>
public static class ModpackParser
{
    public static ModpackInfo? TryParseMrpack(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var entry = zip.GetEntry("modrinth.index.json");
            if (entry is null) return null;

            using var stream = entry.Open();
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;

            var files = new List<ModpackFile>();
            if (root.TryGetProperty("files", out var fileArray))
            {
                foreach (var file in fileArray.EnumerateArray())
                {
                    var path = Str(file, "path");
                    var url = "";
                    if (file.TryGetProperty("downloads", out var urls) && urls.GetArrayLength() > 0)
                        url = urls[0].GetString() ?? "";

                    if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(url)) continue;

                    var env = "required";
                    if (file.TryGetProperty("env", out var envObj) &&
                        envObj.TryGetProperty("client", out var client))
                        env = client.GetString() ?? "required";

                    files.Add(new ModpackFile(
                        path, url,
                        file.TryGetProperty("hashes", out var hashes) && hashes.TryGetProperty("sha1", out var sha)
                            ? sha.GetString()
                            : null,
                        file.TryGetProperty("fileSize", out var size) ? size.GetInt64() : 0,
                        env));
                }
            }

            var deps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("dependencies", out var depObj))
            {
                foreach (var dep in depObj.EnumerateObject())
                    deps[dep.Name] = dep.Value.GetString() ?? "";
            }

            return new ModpackInfo(
                Str(root, "name"),
                Str(root, "versionId"),
                deps.TryGetValue("minecraft", out var mc) ? mc : "",
                deps,
                files,
                Str(root, "summary"));
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            return null;
        }
    }

    private static string Str(JsonElement element, string key) =>
        element.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";
}
