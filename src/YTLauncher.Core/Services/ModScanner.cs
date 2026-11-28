using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YTLauncher.Core.Services;

public sealed record ModInfo(
    string FilePath,
    string FileName,
    string Id,
    string Name,
    string Version,
    string? Description,
    string Loader,
    bool Enabled,
    long Size);

/// <summary>
/// 扫描实例 mods 目录，从 jar 里读元数据：
/// fabric.mod.json / quilt.mod.json / META-INF/mods.toml / META-INF/neoforge.mods.toml。
/// </summary>
public static class ModScanner
{
    public static List<ModInfo> Scan(string modsDir)
    {
        var result = new List<ModInfo>();
        if (!Directory.Exists(modsDir)) return result;

        foreach (var path in Directory.EnumerateFiles(modsDir))
        {
            var name = Path.GetFileName(path);
            var enabled = name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
            var disabled = name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase);
            if (!enabled && !disabled) continue;

            result.Add(ReadMetadata(path, enabled));
        }

        return result
            .OrderByDescending(m => m.Enabled)
            .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static ModInfo ReadMetadata(string path, bool enabled)
    {
        var fileName = Path.GetFileName(path);
        var info = new ModInfo(path, fileName, "", "", "", null, "未知", enabled, new FileInfo(path).Length);

        try
        {
            using var zip = ZipFile.OpenRead(path);

            var fabric = FindEntry(zip, "fabric.mod.json");
            if (fabric is not null) return ParseFabric(zip, fabric, info);

            var quilt = FindEntry(zip, "quilt.mod.json");
            if (quilt is not null) return ParseQuilt(zip, quilt, info);

            var forge = FindEntry(zip, "META-INF/neoforge.mods.toml");
            var forgeOld = FindEntry(zip, "META-INF/mods.toml");
            if (forge is not null) return ParseToml(zip, forge, info, "NeoForge");
            if (forgeOld is not null) return ParseToml(zip, forgeOld, info, "Forge");
        }
        catch (InvalidDataException)
        {
            // 不是合法 zip（可能下载损坏）
        }
        catch (IOException)
        {
        }

        return info;
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive zip, string name) =>
        zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));

    private static ModInfo ParseFabric(ZipArchive zip, ZipArchiveEntry entry, ModInfo info)
    {
        using var stream = entry.Open();
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        return info with
        {
            Id = Str(root, "id"),
            Name = Str(root, "name"),
            Version = Str(root, "version"),
            Description = Str(root, "description"),
            Loader = "Fabric"
        };
    }

    private static ModInfo ParseQuilt(ZipArchive zip, ZipArchiveEntry entry, ModInfo info)
    {
        using var stream = entry.Open();
        using var doc = JsonDocument.Parse(stream);

        if (!doc.RootElement.TryGetProperty("quilt_loader", out var loader)) return info;

        var meta = loader.TryGetProperty("metadata", out var m) ? m : default;

        return info with
        {
            Id = Str(loader, "id"),
            Version = Str(loader, "version"),
            Name = meta.ValueKind == JsonValueKind.Object ? Str(meta, "name") : "",
            Description = meta.ValueKind == JsonValueKind.Object ? Str(meta, "description") : null,
            Loader = "Quilt"
        };
    }

    private static ModInfo ParseToml(ZipArchive zip, ZipArchiveEntry entry, ModInfo info, string loader)
    {
        using var reader = new StreamReader(entry.Open());
        var text = reader.ReadToEnd();

        return info with
        {
            Id = Match(text, "modId"),
            Name = Match(text, "displayName"),
            Version = Match(text, "version"),
            Description = Match(text, "description"),
            Loader = loader
        };
    }

    private static string Match(string text, string key)
    {
        var m = Regex.Match(text, $@"^\s*{key}\s*=\s*""([^""]*)""", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value : "";
    }

    private static string Str(JsonElement element, string key)
    {
        if (!element.TryGetProperty(key, out var value)) return "";

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Object => value.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "",
            JsonValueKind.Array => value.GetArrayLength() > 0 ? value[0].ToString() : "",
            _ => ""
        };
    }
}
