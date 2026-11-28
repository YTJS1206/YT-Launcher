using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed record ModRef(string Source, string ProjectId, string VersionId);

/// <summary>
/// 记录「哪个文件是从哪个项目装的」，存在 mods/.yt-index.json。
/// 没有它就没法判断「这个项目是不是已经装过」——本地 jar 里只有 modId，没有平台项目 ID。
/// </summary>
public sealed class ModIndex
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _path;

    public ModIndex(string modsDir) => _path = Path.Combine(modsDir, ".yt-index.json");

    public Dictionary<string, ModRef> Load()
    {
        try
        {
            if (!File.Exists(_path)) return new Dictionary<string, ModRef>(StringComparer.OrdinalIgnoreCase);
            return JsonSerializer.Deserialize<Dictionary<string, ModRef>>(File.ReadAllText(_path), JsonOptions)
                   ?? new Dictionary<string, ModRef>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return new Dictionary<string, ModRef>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Save(Dictionary<string, ModRef> map)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(map, JsonOptions));
        }
        catch (Exception)
        {
            // 索引写不进去不影响玩
        }
    }

    public void Record(string fileName, ModRef reference)
    {
        var map = Load();
        map[fileName] = reference;
        Save(map);
    }

    public void Forget(string fileName)
    {
        var map = Load();
        if (map.Remove(fileName)) Save(map);
    }

    public IReadOnlyList<string> FilesOfProject(string projectId) =>
        Load().Where(kv => kv.Value.ProjectId == projectId).Select(kv => kv.Key).ToList();
}
