using System.Text.Json;

namespace YTLauncher.Core.Models;

/// <summary>单个版本的完整描述（versions/&lt;id&gt;/&lt;id&gt;.json）。</summary>
public sealed class VersionDetail
{
    public string Id { get; set; } = "";

    /// <summary>Mod 加载器（Forge/Fabric）的版本 json 会继承原版版本。</summary>
    public string? InheritsFrom { get; set; }

    /// <summary>客户端 jar / natives / 资源实际来自哪个版本（合并版本指向父版本）。</summary>
    public string? ClientVersionId { get; set; }

    /// <summary>实际加载器（fabric/quilt/forge/neoforge），与展示用的 Type 分开。</summary>
    public string? Loader { get; set; }

    public string? MainClass { get; set; }

    /// <summary>1.13 之前的版本文本参数，例如 "--username ${auth_player_name} ..."。</summary>
    public string? MinecraftArguments { get; set; }

    /// <summary>1.13+ 的参数对象（game / jvm 两个数组）。</summary>
    public VersionArguments? Arguments { get; set; }

    public List<Library> Libraries { get; set; } = new();
    public AssetIndexRef? AssetIndex { get; set; }
    public VersionDownloads? Downloads { get; set; }
    public JavaVersionInfo? JavaVersion { get; set; }
    public LoggingInfo? Logging { get; set; }
    public string? Type { get; set; }
    public int? ComplianceLevel { get; set; }
    public string? ReleaseTime { get; set; }
}

public sealed class VersionArguments
{
    /// <summary>元素是字符串，或是 { "rules": [...], "value": "x" | ["x","y"] }。</summary>
    public List<JsonElement>? Game { get; set; }
    public List<JsonElement>? Jvm { get; set; }
}

public sealed class Library
{
    /// <summary>Maven 坐标：group:artifact:version[:classifier]。</summary>
    public string Name { get; set; } = "";

    public LibraryDownloads? Downloads { get; set; }
    public List<Rule>? Rules { get; set; }

    /// <summary>操作系统 -> natives 分类器名，例如 { "windows": "natives-windows" }。</summary>
    public Dictionary<string, string>? Natives { get; set; }

    public ExtractRule? Extract { get; set; }

    /// <summary>Fabric 这类库只给 maven 仓库根地址，没有 downloads 直链。</summary>
    public string? Url { get; set; }
}

public sealed class LibraryDownloads
{
    public Artifact? Artifact { get; set; }
    public Dictionary<string, Artifact>? Classifiers { get; set; }
}

public sealed class Artifact
{
    public string? Path { get; set; }
    public string? Sha1 { get; set; }
    public long Size { get; set; }
    public string? Url { get; set; }
}

public sealed class Rule
{
    public string Action { get; set; } = "allow";
    public RuleOs? Os { get; set; }

    /// <summary>例如 has_custom_resolution、is_demo_user，只有我们真支持的才算命中。</summary>
    public Dictionary<string, bool>? Features { get; set; }
}

public sealed class RuleOs
{
    public string? Name { get; set; }
    public string? Arch { get; set; }
    public string? Version { get; set; }
}

public sealed class ExtractRule
{
    public List<string>? Exclude { get; set; }
}

public sealed class AssetIndexRef
{
    public string Id { get; set; } = "";
    public string? Sha1 { get; set; }
    public long Size { get; set; }
    public long TotalSize { get; set; }
    public string? Url { get; set; }
}

public sealed class VersionDownloads
{
    public Artifact? Client { get; set; }
    public Artifact? Server { get; set; }
}

public sealed class JavaVersionInfo
{
    public string? Component { get; set; }
    public int MajorVersion { get; set; }
}

public sealed class LoggingInfo
{
    public LoggingClient? Client { get; set; }
}

public sealed class LoggingClient
{
    /// <summary>例如 "-Dlog4j.configurationFile=${path}"。</summary>
    public string? Argument { get; set; }
    public Artifact? File { get; set; }
    public string? Type { get; set; }
}
