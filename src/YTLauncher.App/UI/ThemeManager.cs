using System.Windows;
using System.Windows.Media;

namespace YTLauncher.App.UI;

/// <summary>运行时换主题：改 App 资源里的画刷，XAML 用 DynamicResource 引用。色板对齐 PCL。</summary>
public static class ThemeManager
{
    private static bool _dark = true;
    private static Color _accent = Color.FromRgb(0x13, 0x70, 0xF3);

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
        _dark = dark;
        _accent = accent;

        Set("AccentBrush", accent);
        Set("AccentHoverBrush", Adjust(accent, dark ? 0.16 : -0.12));
        Set("AccentLightBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Colors.White, 0.16));
        Set("AccentSoftBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Colors.White, 0.08));

        if (dark)
        {
            // 暗色 · 极光玻璃：深海军蓝底 + 略亮卡片 + 冷色描边
            Set("BgBrush", Color.FromRgb(0x0A, 0x10, 0x20));
            Set("WindowPanelBrush", Color.FromArgb(0xC4, 0x10, 0x1A, 0x2E));
            Set("SidebarBrush", Color.FromArgb(0xA6, 0x0B, 0x12, 0x22));
            SetBrush("WindowOverlayBrush", Gradient(
                Color.FromArgb(0xB8, 0x0A, 0x10, 0x20),
                Color.FromArgb(0xD0, 0x0E, 0x18, 0x30),
                Color.FromArgb(0xF2, 0x0A, 0x10, 0x20)));
            Set("PanelBrush", Color.FromRgb(0x10, 0x1A, 0x2E));
            Set("CardBrush", Color.FromRgb(0x13, 0x1D, 0x33));
            Set("CardHoverBrush", Color.FromRgb(0x1A, 0x28, 0x46));
            Set("HoverBrush", Color.FromRgb(0x18, 0x24, 0x40));
            Set("BorderBrush2", Color.FromRgb(0x24, 0x36, 0x5A));
            Set("TextBrush", Color.FromRgb(0xE8, 0xEF, 0xFC));
            Set("SubTextBrush", Color.FromRgb(0x8D, 0xA2, 0xC8));
        }
        else
        {
            // 亮色：浅灰蓝底 + 白卡片
            Set("BgBrush", Color.FromRgb(0xF1, 0xF4, 0xFA));
            Set("WindowPanelBrush", Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF));
            Set("SidebarBrush", Color.FromArgb(0xA8, 0xF5, 0xF8, 0xFD));
            SetBrush("WindowOverlayBrush", Gradient(
                Color.FromArgb(0x80, 0xF4, 0xF7, 0xFC),
                Color.FromArgb(0x90, 0xED, 0xF2, 0xFA),
                Color.FromArgb(0xA0, 0xF3, 0xF6, 0xFB)));
            Set("PanelBrush", Colors.White);
            Set("CardBrush", Colors.White);
            Set("CardHoverBrush", Color.FromRgb(0xEC, 0xF2, 0xFF));
            Set("HoverBrush", Color.FromRgb(0xEE, 0xF2, 0xF9));
            Set("BorderBrush2", Color.FromRgb(0xDF, 0xE6, 0xF1));
            Set("TextBrush", Color.FromRgb(0x1B, 0x24, 0x37));
            Set("SubTextBrush", Color.FromRgb(0x6B, 0x7A, 0x93));
        }
    }

    /// <summary>
    /// 有自定义背景图时，把面板调得更透一点，让背景图能明显透出来；
    /// 清除背景后恢复默认不透明度。
    /// </summary>
    public static void SetBackgroundVisible(bool visible)
    {
        if (_dark)
        {
            Set("WindowPanelBrush", Color.FromArgb(visible ? (byte)0x9C : (byte)0xC4, 0x10, 0x1A, 0x2E));
            Set("SidebarBrush", Color.FromArgb(visible ? (byte)0x74 : (byte)0xA6, 0x0B, 0x12, 0x22));
            SetBrush("WindowOverlayBrush", visible
                ? Gradient(Color.FromArgb(0x70, 0x0A, 0x10, 0x20),
                    Color.FromArgb(0x88, 0x0E, 0x18, 0x30),
                    Color.FromArgb(0xA0, 0x0A, 0x10, 0x20))
                : Gradient(Color.FromArgb(0xB8, 0x0A, 0x10, 0x20),
                    Color.FromArgb(0xD0, 0x0E, 0x18, 0x30),
                    Color.FromArgb(0xF2, 0x0A, 0x10, 0x20)));
        }
        else
        {
            Set("WindowPanelBrush", Color.FromArgb(visible ? (byte)0xB0 : (byte)0xD8, 0xFF, 0xFF, 0xFF));
            Set("SidebarBrush", Color.FromArgb(visible ? (byte)0x78 : (byte)0xA8, 0xF5, 0xF8, 0xFD));
            SetBrush("WindowOverlayBrush", visible
                ? Gradient(Color.FromArgb(0x60, 0xF4, 0xF7, 0xFC),
                    Color.FromArgb(0x74, 0xED, 0xF2, 0xFA),
                    Color.FromArgb(0x8C, 0xF3, 0xF6, 0xFB))
                : Gradient(Color.FromArgb(0x80, 0xF4, 0xF7, 0xFC),
                    Color.FromArgb(0x90, 0xED, 0xF2, 0xFA),
                    Color.FromArgb(0xA0, 0xF3, 0xF6, 0xFB)));
        }
    }

    private static void Set(string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }

    private static void SetBrush(string key, Brush brush)
    {
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }

    private static LinearGradientBrush Gradient(Color start, Color middle, Color end)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        brush.GradientStops.Add(new GradientStop(start, 0));
        brush.GradientStops.Add(new GradientStop(middle, 0.55));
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

    /// <summary>把 accent 以 alpha 混合到背景色上，得到不透明的浅强调色。</summary>
    private static Color Blend(Color foreground, Color background, double alpha)
    {
        byte Mix(byte fg, byte bg) => (byte)Math.Clamp(fg * alpha + bg * (1 - alpha), 0, 255);
        return Color.FromRgb(Mix(foreground.R, background.R),
            Mix(foreground.G, background.G),
            Mix(foreground.B, background.B));
    }
}
