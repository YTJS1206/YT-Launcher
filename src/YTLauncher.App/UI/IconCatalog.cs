using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YTLauncher.App.UI;

/// <summary>按版本类型取内置像素图标（打包在 exe 里）。</summary>
public static class IconCatalog
{
    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource For(string? type, string? id = null)
    {
        var key = Resolve(type, id);

        if (Cache.TryGetValue(key, out var cached)) return cached;

        var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/icon-{key}.png", UriKind.Absolute));
        image.Freeze();
        Cache[key] = image;
        return image;
    }

    private static string Resolve(string? type, string? id)
    {
        var t = (type ?? "").ToLowerInvariant();

        if (t is "fabric" or "quilt" or "forge" or "neoforge" or "modpack") return t;

        if (string.IsNullOrEmpty(t) && !string.IsNullOrEmpty(id))
        {
            var lower = id.ToLowerInvariant();
            if (lower.StartsWith("fabric-loader")) return "fabric";
            if (lower.StartsWith("quilt-loader")) return "quilt";
            if (lower.StartsWith("neoforge")) return "neoforge";
            if (lower.StartsWith("forge")) return "forge";
        }

        return t switch
        {
            "release" => "vanilla",
            "snapshot" or "old_beta" or "old_alpha" => "snapshot",
            _ => "vanilla"
        };
    }
}
