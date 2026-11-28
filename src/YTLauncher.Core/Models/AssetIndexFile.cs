namespace YTLauncher.Core.Models;

/// <summary>assets/indexes/&lt;id&gt;.json 的内容。</summary>
public sealed class AssetIndexFile
{
    public Dictionary<string, AssetObject> Objects { get; set; } = new();

    /// <summary>1.6.x：资源要摊平到 assets/virtual/&lt;id&gt;。</summary>
    public bool Virtual { get; set; }

    /// <summary>1.5.x 及更早：资源要摊平到 &lt;gameDir&gt;/resources。</summary>
    [System.Text.Json.Serialization.JsonPropertyName("map_to_resources")]
    public bool MapToResources { get; set; }
}

public sealed class AssetObject
{
    public string Hash { get; set; } = "";
    public long Size { get; set; }
}
