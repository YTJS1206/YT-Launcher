using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>启动器本地设置，保存在 %APPDATA%\YTLauncher\settings.json。</summary>
public sealed class LauncherSettings
{
    public string GameRoot { get; set; } = DefaultGameRoot;
    public string? JavaPath { get; set; }
    public int MaxMemoryMb { get; set; } = 4096;
    public int MinMemoryMb { get; set; } = 512;
    public bool UseMirror { get; set; } = true;
    public string? MicrosoftClientId { get; set; }
    public string? LastVersionId { get; set; }
    public int WindowWidth { get; set; } = 1280;
    public int WindowHeight { get; set; } = 720;
    public bool Fullscreen { get; set; }
    public string JvmArgs { get; set; } = "";
    public string GameArgs { get; set; } = "";
    public bool AutoDownloadJava { get; set; } = true;
    public string AccentColor { get; set; } = "#1370F3";
    public string ThemeMode { get; set; } = "light";

    /// <summary>设置结构版本，用来做一次性迁移。</summary>
    public int SchemeVersion { get; set; } = 4;
    public string? BackgroundImagePath { get; set; }
    public string? CurseForgeApiKey { get; set; }
    public bool VerifyBeforeLaunch { get; set; } = true;

    public static string DefaultGameRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YTLauncher", "game");

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YTLauncher", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static LauncherSettings Load(string? path = null)
    {
        path ??= SettingsPath;
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), JsonOptions)
                             ?? new LauncherSettings();

                // 老配置默认是暗色，v1 起改用 PCL 风格的浅色
                if (loaded.SchemeVersion < 1)
                {
                    loaded.ThemeMode = "light";
                    loaded.SchemeVersion = 2;
                }

                // v2：默认蓝改成 PCL 的蓝（只改还在用旧默认值的）
                if (loaded.AccentColor == "#3B82F6")
                {
                    loaded.AccentColor = "#1370F3";
                    loaded.SchemeVersion = 2;
                }

                // v3：新界面曾短暂默认暗色
                if (loaded.SchemeVersion < 3)
                {
                    loaded.ThemeMode = "dark";
                    loaded.SchemeVersion = 3;
                }

                // v4：默认改回亮色（浅色玻璃界面），暗色仍可在设置里选
                if (loaded.SchemeVersion < 4)
                {
                    loaded.ThemeMode = "light";
                    loaded.SchemeVersion = 4;
                }

                return loaded;
            }
        }
        catch (JsonException) { }
        catch (IOException) { }

        return new LauncherSettings();
    }

    public void Save(string? path = null)
    {
        path ??= SettingsPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}

/// <summary>把版本信息、账号、Java 组合成可执行的启动参数。</summary>
public sealed class MinecraftLauncher
{
    private readonly VersionInstaller _installer;

    public MinecraftLauncher(VersionInstaller installer) => _installer = installer;

    public LaunchOptions CreateOptions(
        VersionDetail version,
        AuthResult auth,
        JavaInfo java,
        string gameDir,
        int maxMemoryMb = 4096,
        int minMemoryMb = 512)
    {
        var classpath = BuildClassPath(version);
        var logConfig = FindLogConfig(version);

        var options = new LaunchOptions
        {
            VersionId = version.Id,
            GameDir = gameDir,
            AssetsDir = _installer.AssetsDir,
            NativesDir = _installer.NativesDir(version.ClientVersionId ?? version.Id),
            ClassPath = classpath,
            MainClass = version.MainClass ?? "",
            JavaPath = java.Path,
            MaxMemoryMb = maxMemoryMb,
            MinMemoryMb = minMemoryMb,
            LogConfigPath = logConfig,
            VersionType = version.Type ?? "release"
        };

        var vars = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_player_name"] = auth.PlayerName,
            ["auth_uuid"] = auth.Uuid,
            ["auth_access_token"] = auth.AccessToken,
            ["auth_xuid"] = auth.Xuid ?? "",
            // 1.6 及更早用 --session token:<token>:<uuid>
            ["auth_session"] = $"token:{auth.AccessToken}:{auth.Uuid}",
            ["user_type"] = auth.UserType,
            ["clientid"] = "",
            ["user_properties"] = "{}",
            ["version_name"] = version.Id,
            ["version_type"] = options.VersionType,
            ["game_directory"] = gameDir,
            ["assets_root"] = _installer.AssetsDir,
            ["game_assets"] = _installer.GetGameAssetsDir(version, gameDir),
            ["assets_index_name"] = version.AssetIndex?.Id ?? "legacy",
            ["natives_directory"] = options.NativesDir,
            ["launcher_name"] = options.LauncherName,
            ["launcher_version"] = options.LauncherVersion,
            ["classpath"] = classpath,
            ["classpath_separator"] = Path.PathSeparator.ToString(),
            ["library_directory"] = _installer.LibrariesDir
        };

        options.Variables = vars;
        return options;
    }

    /// <summary>libraries 里当前系统可用的 jar + 客户端 jar 拼成 classpath。</summary>
    public string BuildClassPath(VersionDetail version)
    {
        var entries = new List<string>();

        foreach (var lib in version.Libraries)
        {
            var file = _installer.ResolveLibrary(lib);
            if (file is null) continue;
            entries.Add(file.Path);
        }

        entries.Add(_installer.ClientJarPath(version.ClientVersionId ?? version.Id));
        return string.Join(Path.PathSeparator, entries);
    }

    private string? FindLogConfig(VersionDetail version)
    {
        var file = version.Logging?.Client?.File;
        if (file?.Url is null) return null;

        var path = Path.Combine(_installer.AssetsDir, "log_configs", Path.GetFileName(new Uri(file.Url).LocalPath));
        return File.Exists(path) ? path : null;
    }

    /// <summary>根据本地已保存的版本 json 生成命令行参数。</summary>
    public List<string> BuildArguments(LaunchOptions options)
    {
        // 惰性合并：哪怕磁盘上是没合并的加载器 json，也不会去找不存在的 jar
        var version = _installer.LoadMerged(options.VersionId)
                      ?? throw new InvalidOperationException($"版本 json 缺失：{options.VersionId}");

        return ArgumentBuilder.Build(version, options);
    }
}
