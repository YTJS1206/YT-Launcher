using System.Runtime.InteropServices;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>按 rules 判断库/参数是否适用于当前系统。</summary>
public static class RuleEvaluator
{
    public static string CurrentOsName =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" :
        RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "osx" : "linux";

    public static string CurrentArch
    {
        get
        {
            // Windows on ARM 上多数版本没有 arm64 natives，统一按 x64 兼容栈处理，
            // 由系统仿真执行，避免下到不存在的架构包（404）
            if (OperatingSystem.IsWindows())
                return Environment.Is64BitOperatingSystem ? "x86_64" : "x86";

            return RuntimeInformation.OSArchitecture switch
            {
                Architecture.Arm64 => "arm64",
                Architecture.X64 => "x86_64",
                Architecture.X86 => "x86",
                _ => "x86_64"
            };
        }
    }

    /// <summary>
    /// 与 Mojang 官方启动器一致的语义：默认拒绝（allowed=false），
    /// 按顺序匹配规则，允许则置 true、拒绝则置 false；rules 为空才默认允许。
    /// 实测 26.3 / 1.20.1 / 1.12.2 / 1.8.9 / 1.6.4 / 1.2.5 的版本 json，
    /// 只出现过 无规则、只有 allow、allow+disallow 三种组合，没有"只有 disallow"的写法。
    /// </summary>
    /// <summary>规则求值环境；默认取当前机器，契约测试可以传别的。</summary>
    public sealed record RuleEnvironment(string OsName, string Arch, IReadOnlyDictionary<string, bool> Features)
    {
        public static RuleEnvironment Current { get; } = new(CurrentOsName, CurrentArch,
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase));
    }

    public static bool IsAllowed(IReadOnlyList<Rule>? rules, RuleEnvironment? environment = null)
    {
        if (rules is null || rules.Count == 0) return true;

        var env = environment ?? RuleEnvironment.Current;
        var allowed = false;

        foreach (var rule in rules)
        {
            if (!Matches(rule, env)) continue;
            allowed = string.Equals(rule.Action, "allow", StringComparison.OrdinalIgnoreCase);
        }

        return allowed;
    }

    /// <summary>启动器支持的 feature：目前一个都不支持（不做 demo、不做自定义分辨率参数注入）。</summary>
    private static readonly Dictionary<string, bool> SupportedFeatures = new(StringComparer.OrdinalIgnoreCase);

    private static bool Matches(Rule rule, RuleEnvironment environment)
    {
        if (rule.Features is not null)
        {
            foreach (var (name, value) in rule.Features)
            {
                if (!environment.Features.TryGetValue(name, out var supported) || supported != value)
                    return false;
            }
        }

        var os = rule.Os;
        if (os is null) return true;

        if (!string.IsNullOrEmpty(os.Name) &&
            !string.Equals(os.Name, environment.OsName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(os.Arch) && !ArchMatches(os.Arch, environment.Arch))
            return false;

        if (!string.IsNullOrEmpty(os.Version) &&
            !Environment.OSVersion.VersionString.Contains(os.Version, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    private static bool ArchMatches(string arch, string actual) => arch switch
    {
        "x86" => actual == "x86",
        "x86_64" or "amd64" => actual == "x86_64",
        "arm64" or "aarch64" => actual == "arm64",
        _ => true
    };
}
