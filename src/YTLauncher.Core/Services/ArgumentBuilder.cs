using System.Text.Json;
using System.Text.RegularExpressions;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>启动一个游戏进程所需的全部信息。</summary>
public sealed class LaunchOptions
{
    public string VersionId { get; set; } = "";
    public string GameDir { get; set; } = "";
    public string AssetsDir { get; set; } = "";
    public string NativesDir { get; set; } = "";
    public string ClassPath { get; set; } = "";
    public string MainClass { get; set; } = "";
    public string JavaPath { get; set; } = "";
    public int MaxMemoryMb { get; set; } = 2048;
    public int MinMemoryMb { get; set; } = 512;
    public string? LogConfigPath { get; set; }
    public string LauncherName { get; set; } = "YTLauncher";
    public string LauncherVersion { get; set; } = VersionInfo.Version;
    public string VersionType { get; set; } = "release";
    public Dictionary<string, string> Variables { get; set; } = new(StringComparer.Ordinal);
    public List<string> ExtraJvmArgs { get; set; } = new();
    public List<string> ExtraGameArgs { get; set; } = new();
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool Fullscreen { get; set; }
}

/// <summary>把版本 json 的 arguments / minecraftArguments 变成真实的命令行参数。</summary>
public static class ArgumentBuilder
{
    public static List<string> Build(VersionDetail version, LaunchOptions options,
        RuleEvaluator.RuleEnvironment? environment = null)
    {
        var args = new List<string>();

        // ---- JVM 参数 ----
        args.Add($"-Xmx{options.MaxMemoryMb}M");
        args.Add($"-Xms{options.MinMemoryMb}M");
        args.Add("-Dfile.encoding=UTF-8");
        args.Add($"-Djava.library.path={options.NativesDir}");
        args.Add($"-Dminecraft.launcher.brand={options.LauncherName}");
        args.Add($"-Dminecraft.launcher.version={options.LauncherVersion}");

        if (!string.IsNullOrEmpty(options.LogConfigPath) && File.Exists(options.LogConfigPath))
            args.Add($"-Dlog4j.configurationFile={options.LogConfigPath}");

        args.AddRange(options.ExtraJvmArgs);

        // 1.13+ 的 arguments.jvm 自带 "-cp ${classpath}"；老版本需要我们自己拼
        if (version.Arguments?.Jvm is { Count: > 0 } jvm)
        {
            args.AddRange(Evaluate(jvm, options, environment));
        }
        else
        {
            args.Add("-cp");
            args.Add(options.ClassPath);
        }

        // ---- 主类 ----
        args.Add(version.MainClass ?? throw new InvalidOperationException("版本缺少 mainClass"));

        // ---- 游戏参数 ----
        if (version.Arguments?.Game is { Count: > 0 } game)
        {
            args.AddRange(Evaluate(game, options, environment));
        }
        else if (!string.IsNullOrWhiteSpace(version.MinecraftArguments))
        {
            foreach (var token in version.MinecraftArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                args.Add(Substitute(token, options.Variables));
        }
        else
        {
            throw new InvalidOperationException("版本既没有 arguments 也没有 minecraftArguments");
        }

        // 窗口设置放在游戏参数之后，覆盖默认值
        if (options.WindowWidth > 0 && options.WindowHeight > 0)
        {
            args.Add("--width");
            args.Add(options.WindowWidth.ToString());
            args.Add("--height");
            args.Add(options.WindowHeight.ToString());
        }

        if (options.Fullscreen)
            args.Add("--fullscreen");

        if (options.ExtraGameArgs.Count > 0)
            args.AddRange(options.ExtraGameArgs.Select(a => Substitute(a, options.Variables)));

        return args;
    }

    /// <summary>处理 ["-cp", "${classpath}"] 或 [{rules, value}] 这种混合数组。</summary>
    private static IEnumerable<string> Evaluate(List<JsonElement> items, LaunchOptions options,
        RuleEvaluator.RuleEnvironment? environment)
    {
        foreach (var item in items)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                yield return Substitute(item.GetString()!, options.Variables);
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                var rules = item.TryGetProperty("rules", out var rulesElement)
                    ? JsonSerializer.Deserialize<List<Rule>>(rulesElement.GetRawText(),
                        new JsonSerializerOptions(JsonSerializerDefaults.Web))
                    : null;

                if (!RuleEvaluator.IsAllowed(rules, environment)) continue;

                if (!item.TryGetProperty("value", out var value)) continue;

                if (value.ValueKind == JsonValueKind.String)
                    yield return Substitute(value.GetString()!, options.Variables);
                else if (value.ValueKind == JsonValueKind.Array)
                    foreach (var v in value.EnumerateArray())
                        if (v.ValueKind == JsonValueKind.String)
                            yield return Substitute(v.GetString()!, options.Variables);
            }
        }
    }

    public static string Substitute(string template, IReadOnlyDictionary<string, string> vars)
    {
        var result = template;
        foreach (var (key, value) in vars)
            result = result.Replace("${" + key + "}", value, StringComparison.Ordinal);

        // 未提供的占位符（如 resolution_width）直接清空，避免把 "${x}" 原样传给游戏
        return Regex.Replace(result, @"\$\{[^}]+\}", "");
    }
}
