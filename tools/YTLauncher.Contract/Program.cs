using System.Text.Json;
using System.Text.Json.Nodes;
using YTLauncher.Core.Models;
using YTLauncher.Core.Services;

// 生成跨语言契约文件：C# 侧先跑一遍，输出到 contract/；
// Kotlin 侧用同一批数据断言，保证两边行为一致。

var outDir = args.Length > 0 ? args[0] : "contract";
Directory.CreateDirectory(outDir);

var windows = new RuleEvaluator.RuleEnvironment("windows", "x86_64",
    new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase));
var linuxArm = new RuleEvaluator.RuleEnvironment("linux", "arm64",
    new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase));

var options = new JsonSerializerOptions { WriteIndented = true };

// ---------- 1. 规则求值 ----------
var ruleCases = new JsonArray();

void AddRuleCase(string name, Rule[] rules, RuleEvaluator.RuleEnvironment env, bool expected)
{
    ruleCases.Add(new JsonObject
    {
        ["name"] = name,
        ["os"] = env.OsName,
        ["arch"] = env.Arch,
        ["rules"] = JsonSerializer.SerializeToNode(rules),
        ["expected"] = expected
    });
}

AddRuleCase("无规则 → 允许", Array.Empty<Rule>(), windows, true);
AddRuleCase("allow 全放行", new[] { new Rule { Action = "allow" } }, windows, true);
AddRuleCase("allow 仅 windows → windows 允许",
    new[] { new Rule { Action = "allow", Os = new RuleOs { Name = "windows" } } }, windows, true);
AddRuleCase("allow 仅 windows → linux 拒绝",
    new[] { new Rule { Action = "allow", Os = new RuleOs { Name = "windows" } } }, linuxArm, false);
AddRuleCase("allow 后 disallow → 拒绝",
    new[] { new Rule { Action = "allow" }, new Rule { Action = "disallow" } }, windows, false);
AddRuleCase("只有 disallow 且不匹配 → 默认拒绝",
    new[] { new Rule { Action = "disallow", Os = new RuleOs { Name = "osx" } } }, windows, false);
AddRuleCase("arch 规则 arm64 → windows x64 拒绝",
    new[] { new Rule { Action = "allow", Os = new RuleOs { Arch = "arm64" } } }, windows, false);
AddRuleCase("feature 不支持 → 拒绝",
    new[]
    {
        new Rule { Action = "allow", Features = new Dictionary<string, bool> { ["has_custom_resolution"] = true } }
    }, windows, false);

File.WriteAllText(Path.Combine(outDir, "rules.json"), ruleCases.ToJsonString(options));

// ---------- 2. Maven 路径 ----------
var maven = new JsonObject
{
    ["org.lwjgl:lwjgl:3.3.1"] = VersionInstaller.MavenToPath("org.lwjgl:lwjgl:3.3.1"),
    ["org.lwjgl:lwjgl:3.3.1:natives-windows"] = VersionInstaller.MavenToPath("org.lwjgl:lwjgl:3.3.1:natives-windows"),
    ["net.minecraftforge:forge:1.20.1-47.4.28"] = VersionInstaller.MavenToPath("net.minecraftforge:forge:1.20.1-47.4.28"),
    ["net.fabricmc:fabric-loader:0.20.1"] = VersionInstaller.MavenToPath("net.fabricmc:fabric-loader:0.20.1"),
    ["com.example:mod:1.0:zip"] = VersionInstaller.MavenToPath("com.example:mod:1.0:zip")
};
File.WriteAllText(Path.Combine(outDir, "maven.json"), maven.ToJsonString(options));

// ---------- 3. 占位符替换 ----------
var vars = new Dictionary<string, string>
{
    ["auth_player_name"] = "Steve",
    ["game_directory"] = @"C:\Users\a b\.minecraft",
    ["version_name"] = "1.20.1"
};

var substitute = new JsonArray();
foreach (var (template, expected) in new[]
         {
             ("--username ${auth_player_name}", "--username Steve"),
             ("--gameDir ${game_directory}", @"--gameDir C:\Users\a b\.minecraft"),
             ("--x ${unknown_var}", "--x "),
             ("--version ${version_name} --demo", "--version 1.20.1 --demo")
         })
{
    var actual = ArgumentBuilder.Substitute(template, vars);
    substitute.Add(new JsonObject
    {
        ["template"] = template,
        ["expected"] = expected,
        ["actual"] = actual
    });
}

File.WriteAllText(Path.Combine(outDir, "substitute.json"), substitute.ToJsonString(options));

// ---------- 4. 版本合并 ----------
var parent = new VersionDetail
{
    Id = "1.20.1",
    MainClass = "net.minecraft.client.main.Main",
    AssetIndex = new AssetIndexRef { Id = "5" },
    Downloads = new VersionDownloads { Client = new Artifact { Url = "https://example/client.jar", Sha1 = "aa" } },
    Libraries =
    {
        new Library { Name = "com.mojang:brigadier:1.1.8" },
        new Library { Name = "org.lwjgl:lwjgl:3.3.1" },
        new Library { Name = "com.google:guava:31.1" }
    },
    Arguments = new VersionArguments
    {
        Game = new List<JsonElement> { JsonDocument.Parse("\"--username\"").RootElement.Clone() },
        Jvm = new List<JsonElement> { JsonDocument.Parse("\"-cp\"").RootElement.Clone() }
    }
};

var child = new VersionDetail
{
    Id = "fabric-loader-0.20.1-1.20.1",
    InheritsFrom = "1.20.1",
    MainClass = "net.fabricmc.loader.impl.launch.knot.KnotClient",
    Libraries =
    {
        new Library { Name = "org.lwjgl:lwjgl:3.3.4" },   // 同 GA，应覆盖父版本
        new Library { Name = "net.fabricmc:fabric-loader:0.20.1", Url = "https://maven.fabricmc.net/" }
    },
    Arguments = new VersionArguments
    {
        Jvm = new List<JsonElement> { JsonDocument.Parse("\"-DFabricMcEmu=net.minecraft.client.main.Main\"").RootElement.Clone() }
    }
};

var merged = VersionMerger.Merge(child, parent);

var mergeResult = new JsonObject
{
    ["id"] = merged.Id,
    ["clientVersionId"] = merged.ClientVersionId,
    ["mainClass"] = merged.MainClass,
    ["libraryOrder"] = new JsonArray(merged.Libraries.Select(l => JsonValue.Create(l.Name)).ToArray()),
    ["gameArgCount"] = merged.Arguments?.Game?.Count ?? 0,
    ["jvmArgCount"] = merged.Arguments?.Jvm?.Count ?? 0,
    ["assetIndex"] = merged.AssetIndex?.Id
};

File.WriteAllText(Path.Combine(outDir, "merge.json"),
    new JsonObject { ["expected"] = mergeResult }.ToJsonString(options));

// ---------- 5. 启动参数 ----------
var modern = new VersionDetail
{
    Id = "test-modern",
    MainClass = "net.minecraft.client.main.Main",
    AssetIndex = new AssetIndexRef { Id = "5" },
    Libraries = { new Library { Name = "com.mojang:brigadier:1.1.8" } },
    Arguments = new VersionArguments
    {
        Game = new List<JsonElement>
        {
            JsonDocument.Parse("\"--username\"").RootElement.Clone(),
            JsonDocument.Parse("\"${auth_player_name}\"").RootElement.Clone(),
            JsonDocument.Parse("{\"rules\":[{\"action\":\"allow\",\"features\":{\"has_custom_resolution\":true}}],\"value\":[\"--width\",\"${resolution_width}\"]}").RootElement.Clone()
        },
        Jvm = new List<JsonElement>
        {
            JsonDocument.Parse("\"-cp\"").RootElement.Clone(),
            JsonDocument.Parse("\"${classpath}\"").RootElement.Clone()
        }
    }
};

var legacy = new VersionDetail
{
    Id = "test-legacy",
    MainClass = "net.minecraft.client.main.Main",
    MinecraftArguments = "--username ${auth_player_name} --session ${auth_session} --gameDir ${game_directory} --assetsDir ${game_assets}"
};

var fixedVars = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["auth_player_name"] = "Steve",
    ["auth_session"] = "token:abc:def",
    ["game_directory"] = @"C:\game",
    ["game_assets"] = @"C:\game\assets",
    ["classpath"] = @"C:\a.jar;C:\b.jar",
    ["version_name"] = "1.20.1"
};

var modernOpts = new LaunchOptions
{
    MaxMemoryMb = 4096,
    MinMemoryMb = 512,
    NativesDir = @"C:\game\natives",
    ClassPath = @"C:\a.jar;C:\b.jar",
    Variables = fixedVars,
    LauncherVersion = "0.5.0-beta.13"
};

var legacyOpts = new LaunchOptions { Variables = fixedVars, LauncherVersion = "0.5.0-beta.13" };

var argsJson = new JsonObject
{
    ["modern"] = new JsonArray(ArgumentBuilder.Build(modern, modernOpts, windows)
        .Select(a => JsonValue.Create(a)).ToArray()),
    ["legacy"] = new JsonArray(ArgumentBuilder.Build(legacy, legacyOpts, windows)
        .Select(a => JsonValue.Create(a)).ToArray())
};

File.WriteAllText(Path.Combine(outDir, "args.json"), argsJson.ToJsonString(options));

Console.WriteLine($"契约文件已写入 {Path.GetFullPath(outDir)}");
Console.WriteLine($"  rules.json       {ruleCases.Count} 条");
Console.WriteLine($"  maven.json       {maven.Count} 条");
Console.WriteLine($"  substitute.json  {substitute.Count} 条");
Console.WriteLine($"  merge.json       库 {merged.Libraries.Count} 个");
Console.WriteLine($"  args.json        modern {argsJson["modern"]!.AsArray().Count} 项，legacy {argsJson["legacy"]!.AsArray().Count} 项");
