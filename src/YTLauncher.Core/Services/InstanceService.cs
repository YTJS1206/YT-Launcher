using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record InstanceSettings(
    int? MaxMemoryMb,
    int? WindowWidth,
    int? WindowHeight,
    bool? Fullscreen,
    string? JvmArgs,
    string? GameArgs)
{
    public static InstanceSettings Empty { get; } = new(null, null, null, null, null, null);

    public bool IsEmpty =>
        MaxMemoryMb is null && WindowWidth is null && WindowHeight is null &&
        Fullscreen is null && string.IsNullOrEmpty(JvmArgs) && string.IsNullOrEmpty(GameArgs);
}

public sealed record InstanceInfo(
    string Id,
    string Dir,
    string Name,
    string GameVersion,
    string Loader,
    int Mods,
    int Saves,
    int ResourcePacks,
    int ShaderPacks,
    bool Installed);

/// <summary>
/// 实例目录管理：每个版本 id 对应 instances/&lt;id&gt;，实例设置存 instance.json。
/// </summary>
public sealed class InstanceService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _gameRoot;

    public InstanceService(string gameRoot) => _gameRoot = Path.GetFullPath(gameRoot);

    public string InstancesDir => Path.Combine(_gameRoot, "instances");

    public string DirOf(string id) => Path.Combine(InstancesDir, id);

    public List<InstanceInfo> List()
    {
        var result = new List<InstanceInfo>();
        if (!Directory.Exists(InstancesDir)) return result;

        foreach (var dir in Directory.EnumerateDirectories(InstancesDir))
        {
            var id = Path.GetFileName(dir);

            var name = id;
            var gameVersion = id;
            var loader = "";

            var jsonPath = Path.Combine(_gameRoot, "versions", id, id + ".json");
            if (File.Exists(jsonPath))
            {
                try
                {
                    var version = ManifestClient.ReadLocal(jsonPath);
                    gameVersion = version.ClientVersionId ?? version.Id;
                    loader = version.Type ?? "";
                    if (loader is "release" or "snapshot" or "old_beta" or "old_alpha") loader = "";
                }
                catch (Exception)
                {
                    // json 坏了就按目录名兜底
                }
            }

            result.Add(new InstanceInfo(
                id, dir, name, gameVersion, loader,
                Count(Path.Combine(dir, "mods"), ".jar", ".jar.disabled"),
                Count(Path.Combine(dir, "saves")),
                Count(Path.Combine(dir, "resourcepacks"), ".zip", ".zip.disabled"),
                Count(Path.Combine(dir, "shaderpacks"), ".zip", ".zip.disabled"),
                File.Exists(Path.Combine(_gameRoot, "versions", id, ".complete"))));
        }

        return result.OrderBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static int Count(string dir, params string[] patterns)
    {
        if (!Directory.Exists(dir)) return 0;
        if (patterns.Length == 0) return Directory.GetDirectories(dir).Length;

        return Directory.EnumerateFiles(dir)
            .Count(f => patterns.Any(p => f.EndsWith(p, StringComparison.OrdinalIgnoreCase)));
    }

    public InstanceSettings Load(string id)
    {
        var path = Path.Combine(DirOf(id), "instance.json");
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<InstanceSettings>(File.ReadAllText(path), JsonOptions)
                       ?? InstanceSettings.Empty;
        }
        catch (JsonException)
        {
        }
        catch (IOException)
        {
        }

        return InstanceSettings.Empty;
    }

    public void Save(string id, InstanceSettings settings)
    {
        var dir = DirOf(id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "instance.json"), JsonSerializer.Serialize(settings, JsonOptions));
    }

    /// <summary>确保实例的常用子目录存在。</summary>
    public void EnsureLayout(string id)
    {
        var dir = DirOf(id);
        foreach (var sub in new[] { "mods", "resourcepacks", "shaderpacks", "saves" })
            Directory.CreateDirectory(Path.Combine(dir, sub));
    }
}
