using System.Text.Json;
using YTLauncher.Core.Models;

namespace YTLauncher.Core.Services;

/// <summary>
/// 合并 inheritsFrom 版本：子版本提供 mainClass / 加载器库 / 参数，
/// 父版本提供客户端 jar、资源索引、Java 要求。
/// </summary>
public static class VersionMerger
{
    public static VersionDetail Merge(VersionDetail child, VersionDetail parent)
    {
        return new VersionDetail
        {
            Id = child.Id,
            InheritsFrom = null,
            ClientVersionId = parent.ClientVersionId ?? parent.Id,
            Loader = child.Loader ?? parent.Loader,
            MainClass = child.MainClass ?? parent.MainClass,
            MinecraftArguments = child.MinecraftArguments ?? parent.MinecraftArguments,
            Arguments = MergeArguments(parent.Arguments, child.Arguments),
            AssetIndex = parent.AssetIndex,
            Downloads = parent.Downloads,
            JavaVersion = parent.JavaVersion ?? child.JavaVersion,
            Logging = child.Logging ?? parent.Logging,
            Type = child.Type ?? parent.Type,
            ReleaseTime = child.ReleaseTime ?? parent.ReleaseTime,
            ComplianceLevel = child.ComplianceLevel ?? parent.ComplianceLevel,
            Libraries = MergeLibraries(parent.Libraries, child.Libraries)
        };
    }

    private static VersionArguments? MergeArguments(VersionArguments? parent, VersionArguments? child)
    {
        if (parent is null && child is null) return null;

        var game = new List<JsonElement>();
        var jvm = new List<JsonElement>();

        if (parent?.Game is not null) game.AddRange(parent.Game);
        if (child?.Game is not null) game.AddRange(child.Game);
        if (parent?.Jvm is not null) jvm.AddRange(parent.Jvm);
        if (child?.Jvm is not null) jvm.AddRange(child.Jvm);

        return new VersionArguments { Game = game, Jvm = jvm };
    }

    /// <summary>父库在前、子库覆盖同名 group:artifact，避免同一库两个版本。</summary>
    private static List<Library> MergeLibraries(List<Library> parentLibs, List<Library> childLibs)
    {
        var result = new List<Library>(parentLibs);
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < result.Count; i++)
            index[Key(result[i].Name)] = i;

        foreach (var lib in childLibs)
        {
            var key = Key(lib.Name);
            if (index.TryGetValue(key, out var position))
                result[position] = lib;
            else
            {
                index[key] = result.Count;
                result.Add(lib);
            }
        }

        return result;
    }

    /// <summary>
    /// group:artifact:classifier 作为 key。
    /// 不能只取 group:artifact —— 否则 natives 变体会把本体 jar 顶掉。
    /// </summary>
    private static string Key(string mavenName)
    {
        var parts = mavenName.Split(':');
        if (parts.Length < 2) return mavenName;

        var classifier = parts.Length > 3 ? parts[3] : "";
        var extension = parts.Length > 4 ? parts[4] : "jar";
        return $"{parts[0]}:{parts[1]}:{classifier}:{extension}";
    }
}
