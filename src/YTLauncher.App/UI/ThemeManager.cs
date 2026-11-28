using System.Windows;
using System.Windows.Media;

namespace YTLauncher.App.UI;

/// <summary>运行时换主题：改 App 资源里的画刷，XAML 用 DynamicResource 引用。</summary>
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
        Set("AccentHoverBrush", Adjust(accent, dark ? 0.18 : -0.12));

        if (dark)
        {
            Set("BgBrush", Color.FromRgb(0x0F, 0x15, 0x20));
            Set("PanelBrush", Color.FromRgb(0x14, 0x1B, 0x27));
            Set("CardBrush", Color.FromRgb(0x1A, 0x23, 0x31));
            Set("CardHoverBrush", Color.FromRgb(0x22, 0x2C, 0x3D));
            Set("BorderBrush2", Color.FromRgb(0x2A, 0x35, 0x47));
            Set("TextBrush", Color.FromRgb(0xE6, 0xEC, 0xF5));
            Set("SubTextBrush", Color.FromRgb(0x8A, 0x97, 0xAB));
        }
        else
        {
            Set("BgBrush", Color.FromRgb(0xF5, 0xF5, 0xF5));
            Set("PanelBrush", Colors.White);
            Set("CardBrush", Colors.White);
            Set("CardHoverBrush", Color.FromRgb(0xEA, 0xF2, 0xFE));
            Set("BorderBrush2", Color.FromRgb(0xEB, 0xEB, 0xEB));
            Set("TextBrush", Color.FromRgb(0x33, 0x33, 0x33));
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
}
