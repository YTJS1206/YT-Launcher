using System.Windows;
using System.Windows.Media;

namespace YTLauncher.App.UI;

/// <summary>运行时换主题：改 App 资源里的画刷，XAML 用 DynamicResource 引用。色板对齐 PCL。</summary>
public static class ThemeManager
{
    public static readonly (string Name, string Hex)[] Accents =
    {
        ("蓝", "#1370F3"),
        ("紫", "#8B5CF6"),
        ("青", "#06B6D4"),
        ("绿", "#10B981"),
        ("橙", "#F59E0B"),
        ("红", "#EF4444")
    };

    public static void Apply(string accentHex, string mode)
    {
        var dark = !string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase);
        var accent = Parse(accentHex, Color.FromRgb(0x13, 0x70, 0xF3));

        Set("AccentBrush", accent);
        Set("AccentHoverBrush", Adjust(accent, dark ? 0.16 : -0.12));
        Set("AccentLightBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Colors.White, 0.16));
        Set("AccentSoftBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Colors.White, 0.08));

        if (dark)
        {
            // PCL 深色：深灰底 + 稍亮的卡片
            Set("BgBrush", Color.FromRgb(0x1F, 0x1F, 0x1F));
            Set("PanelBrush", Color.FromRgb(0x2B, 0x2B, 0x2B));
            Set("CardBrush", Color.FromRgb(0x2B, 0x2B, 0x2B));
            Set("CardHoverBrush", Color.FromRgb(0x33, 0x3A, 0x44));
            Set("HoverBrush", Color.FromRgb(0x36, 0x36, 0x36));
            Set("BorderBrush2", Color.FromRgb(0x40, 0x40, 0x40));
            Set("TextBrush", Color.FromRgb(0xE0, 0xE0, 0xE0));
            Set("SubTextBrush", Color.FromRgb(0xA6, 0xA6, 0xA6));
        }
        else
        {
            // PCL 浅色：灰底 #f5f5f5 + 白卡 + #343d4a 正文
            Set("BgBrush", Color.FromRgb(0xF5, 0xF5, 0xF5));
            Set("PanelBrush", Colors.White);
            Set("CardBrush", Colors.White);
            Set("CardHoverBrush", Color.FromRgb(0xEA, 0xF2, 0xFE));
            Set("HoverBrush", Color.FromRgb(0xF0, 0xF0, 0xF0));
            Set("BorderBrush2", Color.FromRgb(0xEB, 0xEB, 0xEB));
            Set("TextBrush", Color.FromRgb(0x34, 0x3D, 0x4A));
            Set("SubTextBrush", Color.FromRgb(0x8C, 0x8C, 0x8C));
        }
    }

    private static void Set(string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }

    private static Color Parse(string hex, Color fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (FormatException)
        {
            return fallback;
        }
    }

    private static Color Adjust(Color color, double amount)
    {
        byte Channel(byte value)
        {
            var target = amount >= 0 ? 255 : 0;
            return (byte)Math.Clamp(value + (target - value) * Math.Abs(amount), 0, 255);
        }

        return Color.FromRgb(Channel(color.R), Channel(color.G), Channel(color.B));
    }

    /// <summary>把 accent 以 alpha 混合到背景色上，得到不透明的浅强调色。</summary>
    private static Color Blend(Color foreground, Color background, double alpha)
    {
        byte Mix(byte fg, byte bg) => (byte)Math.Clamp(fg * alpha + bg * (1 - alpha), 0, 255);
        return Color.FromRgb(Mix(foreground.R, background.R),
            Mix(foreground.G, background.G),
            Mix(foreground.B, background.B));
    }
}
