using System;
using System.Windows;
using System.Windows.Media;

namespace YTLauncher.App.UI;

/// <summary>运行时换主题：改 App 资源里的画刷，XAML 用 DynamicResource 引用。极简 PCL 风格。</summary>
public static class ThemeManager
{
    private static bool _dark;
    private static Color _accent = Color.FromRgb(0x2D, 0x8C, 0xF0);

    public static readonly (string Name, string Hex)[] Accents =
    {
        ("蓝", "#2D8CF0"),
        ("紫", "#8B5CF6"),
        ("青", "#06B6D4"),
        ("绿", "#10B981"),
        ("橙", "#F59E0B"),
        ("红", "#EF4444")
    };

    public static void Apply(string accentHex, string mode)
    {
        var dark = !string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase);
        var accent = Parse(accentHex, Color.FromRgb(0x2D, 0x8C, 0xF0));
        _dark = dark;
        _accent = accent;

        SetColor("AccentColor", accent);
        Set("AccentBrush", accent);
        Set("AccentHoverBrush", Adjust(accent, dark ? 0.2 : 0.15));
        Set("AccentLightBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2D, 0x30) : Colors.White, 0.35));
        Set("AccentSoftBrush", Blend(accent, dark ? Color.FromRgb(0x25, 0x25, 0x26) : Colors.White, 0.10));
        SetBrush("AccentGradientBrush", Gradient(Adjust(accent, 0.18), accent));
        SetBrush("AccentGlowBrush", Solid(Color.FromArgb(0, accent.R, accent.G, accent.B)));

        if (dark)
        {
            Set("BgBrush", Color.FromRgb(0x1E, 0x1E, 0x1E));
            Set("PanelBrush", Color.FromRgb(0x25, 0x25, 0x26));
            Set("CardBrush", Color.FromRgb(0x2D, 0x2D, 0x30));
            Set("CardHoverBrush", Color.FromRgb(0x35, 0x35, 0x38));
            Set("HoverBrush", Color.FromRgb(0x3A, 0x3A, 0x3D));
            Set("BorderBrush2", Color.FromRgb(0x45, 0x45, 0x48));
            Set("TextBrush", Color.FromRgb(0xE6, 0xE6, 0xE6));
            Set("SubTextBrush", Color.FromRgb(0x9A, 0x9A, 0x9A));
            SetColor("ShadowColor", Color.FromRgb(0x00, 0x00, 0x00));
        }
        else
        {
            Set("BgBrush", Color.FromRgb(0xF2, 0xF3, 0xF5));
            Set("PanelBrush", Colors.White);
            Set("CardBrush", Colors.White);
            Set("CardHoverBrush", Color.FromRgb(0xEA, 0xF4, 0xFF));
            Set("HoverBrush", Color.FromRgb(0xEA, 0xF2, 0xFE));
            Set("BorderBrush2", Color.FromRgb(0xDC, 0xDF, 0xE6));
            Set("TextBrush", Color.FromRgb(0x30, 0x31, 0x33));
            Set("SubTextBrush", Color.FromRgb(0x90, 0x93, 0x99));
            SetColor("ShadowColor", Color.FromRgb(0x00, 0x00, 0x00));
        }

        // 旧液态玻璃画刷统一降级成纯色，避免残留半透明
        SetBrush("GlassBrush", Solid(_dark ? Color.FromRgb(0x2D, 0x2D, 0x30) : Colors.White));
        SetBrush("GlassPanelBrush", Solid(_dark ? Color.FromRgb(0x2D, 0x2D, 0x30) : Colors.White));
        SetBrush("GlassSurfaceBrush", Solid(_dark ? Color.FromRgb(0x35, 0x35, 0x38) : Color.FromRgb(0xF7, 0xF8, 0xFA)));
        SetBrush("SidebarGlassBrush", Solid(_dark ? Color.FromRgb(0x25, 0x25, 0x26) : Colors.White));
        SetBrush("GlassRimBrush", Solid(_dark ? Color.FromRgb(0x45, 0x45, 0x48) : Color.FromRgb(0xDC, 0xDF, 0xE6)));
        SetBrush("GlassBorderBrush", Solid(_dark ? Color.FromRgb(0x45, 0x45, 0x48) : Color.FromRgb(0xDC, 0xDF, 0xE6)));
        SetBrush("InputGlassBrush", Solid(_dark ? Color.FromRgb(0x35, 0x35, 0x38) : Colors.White));
        SetBrush("BackdropBrush", Solid(_dark ? Color.FromRgb(0x1E, 0x1E, 0x1E) : Color.FromRgb(0xF2, 0xF3, 0xF5)));
        SetBrush("WindowOverlayBrush", Solid(Colors.Transparent));
        Set("WindowPanelBrush", _dark ? Color.FromRgb(0x25, 0x25, 0x26) : Colors.White);
        Set("SidebarBrush", _dark ? Color.FromRgb(0x25, 0x25, 0x26) : Colors.White);
    }

    /// <summary>兼容旧调用：极简主题下不需要调透明度。</summary>
    public static void SetBackgroundVisible(bool visible)
    {
        if (_dark)
        {
            Set("WindowPanelBrush", Color.FromRgb(0x25, 0x25, 0x26));
            Set("SidebarBrush", Color.FromRgb(0x25, 0x25, 0x26));
        }
        else
        {
            Set("WindowPanelBrush", Colors.White);
            Set("SidebarBrush", Colors.White);
        }
    }

    private static void Set(string key, Color color) => Application.Current.Resources[key] = Solid(color);

    private static void SetColor(string key, Color color) => Application.Current.Resources[key] = color;

    private static void SetBrush(string key, Brush brush)
    {
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Gradient(Color start, Color end)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0)
        };
        brush.GradientStops.Add(new GradientStop(start, 0));
        brush.GradientStops.Add(new GradientStop(end, 1));
        return brush;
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

    private static Color Blend(Color foreground, Color background, double alpha)
    {
        byte Mix(byte fg, byte bg) => (byte)Math.Clamp(fg * alpha + bg * (1 - alpha), 0, 255);
        return Color.FromRgb(Mix(foreground.R, background.R),
            Mix(foreground.G, background.G),
            Mix(foreground.B, background.B));
    }
}
