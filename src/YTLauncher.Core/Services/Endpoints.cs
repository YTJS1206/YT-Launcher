namespace YTLauncher.Core.Services;

/// <summary>官方地址与国内镜像的集中配置。</summary>
public static class Endpoints
{
    public const string OfficialManifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    public const string MirrorBase = "https://bmclapi2.bangbang93.com";
    public const string MirrorManifest = MirrorBase + "/mc/game/version_manifest_v2.json";

    public const string ResourceHost = "https://resources.download.minecraft.net";
    public const string LibraryHost = "https://libraries.minecraft.net";

    /// <summary>把官方下载地址换成镜像地址（仅当开启镜像时调用）。</summary>
    public static string ToMirror(string url)
    {
        return url
            .Replace("https://piston-meta.mojang.com", MirrorBase, StringComparison.OrdinalIgnoreCase)
            .Replace("https://piston-data.mojang.com", MirrorBase, StringComparison.OrdinalIgnoreCase)
            .Replace("https://launchermeta.mojang.com", MirrorBase, StringComparison.OrdinalIgnoreCase)
            .Replace("https://launcher.mojang.com", MirrorBase, StringComparison.OrdinalIgnoreCase)
            .Replace("https://launchercontent.mojang.com", MirrorBase, StringComparison.OrdinalIgnoreCase)
            .Replace("https://resources.download.minecraft.net", MirrorBase + "/assets", StringComparison.OrdinalIgnoreCase)
            .Replace("https://libraries.minecraft.net", MirrorBase + "/maven", StringComparison.OrdinalIgnoreCase);
    }
}
