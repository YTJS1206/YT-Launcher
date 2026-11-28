using System.Text.Json;

namespace YTLauncher.Core.Services;

public sealed class SavedServer
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
}

/// <summary>服务器列表持久化（游戏根目录的 servers.json）。</summary>
public sealed class ServerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _path;

    public ServerStore(string gameRoot) => _path = Path.Combine(gameRoot, "servers.json");

    public List<SavedServer> Load()
    {
        try
        {
            if (!File.Exists(_path)) return new List<SavedServer>();
            return JsonSerializer.Deserialize<List<SavedServer>>(File.ReadAllText(_path), JsonOptions)
                   ?? new List<SavedServer>();
        }
        catch (JsonException)
        {
            return new List<SavedServer>();
        }
        catch (IOException)
        {
            return new List<SavedServer>();
        }
    }

    public void Save(IEnumerable<SavedServer> servers)
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            File.WriteAllText(_path, JsonSerializer.Serialize(servers.ToList(), JsonOptions));
        }
        catch (IOException)
        {
            // 存不下就算了，不影响使用
        }
    }
}
