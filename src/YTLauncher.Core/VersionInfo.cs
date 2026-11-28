using System.Reflection;

namespace YTLauncher.Core;

/// <summary>版本号唯一来源：优先读 InformationalVersion（能带 beta 后缀），读不到再退回程序集版本。</summary>
public static class VersionInfo
{
    public static string Version { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(VersionInfo).Assembly;

        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            // 去掉 SourceLink 追加的 +commit
            var plus = info.IndexOf('+');
            return plus > 0 ? info[..plus] : info;
        }

        var version = assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
