namespace YTLauncher.Core.Models;

/// <summary>version_manifest_v2.json 的根对象。</summary>
public sealed class VersionManifest
{
    public LatestVersions? Latest { get; set; }
    public List<VersionEntry> Versions { get; set; } = new();
}

public sealed class LatestVersions
{
    public string? Release { get; set; }
    public string? Snapshot { get; set; }
}

/// <summary>版本清单里的一条记录，Url 指向完整的版本 json。</summary>
public sealed class VersionEntry
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset ReleaseTime { get; set; }

    public bool IsRelease => string.Equals(Type, "release", StringComparison.OrdinalIgnoreCase);
}
