using System;
using System.Windows;
using System.Windows.Media;

namespace YTLauncher.App.UI;

/// <summary>运行时换主题：改 App 资源里的画刷，XAML 用 DynamicResource 引用。液态玻璃风格。</summary>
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
        Set("AccentHoverBrush", Adjust(accent, dark ? 0.18 : -0.1));
        Set("AccentLightBrush", Blend(accent, dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Colors.White, 0.22));
        Set("AccentSoftBrush", Blend(accent, dark ? Color.FromRgb(0x12, 0x1C, 0x33) : Colors.White, 0.14));
        SetColor("AccentColor", accent);
        SetBrush("AccentGradientBrush", Gradient(
            Adjust(accent, 0.26), accent, Adjust(accent, -0.18)));
        SetBrush("AccentGlowBrush", Solid(Color.FromArgb(0x66, accent.R, accent.G, accent.B)));

        if (dark)
        {
            var panel = Color.FromRgb(0x0A, 0x10, 0x20);
            var card = Color.FromRgb(0x13, 0x1D, 0x33);
            Set("BgBrush", panel);
            Set("PanelBrush", Color.FromRgb(0x10, 0x1A, 0x2E));
            Set("CardBrush", card);
            Set("CardHoverBrush", Color.FromRgb(0x1A, 0x28, 0x46));
            Set("HoverBrush", Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF));
            Set("BorderBrush2", Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
            Set("TextBrush", Color.FromRgb(0xF5, 0xF8, 0xFF));
            Set("SubTextBrush", Color.FromRgb(0xB6, 0xC6, 0xE4));
            SetColor("ShadowColor", Color.FromRgb(0x02, 0x05, 0x0C));

            SetBrush("GlassBrush", Glass(
                Color.FromArgb(0xC4, 0x1A, 0x27, 0x40),
                Color.FromArgb(0x40, 0x14, 0x1F, 0x36),
                Color.FromArgb(0x80, 0x14, 0x1F, 0x36),
                Color.FromArgb(0x33, 0x10, 0x1A, 0x2E)));
            SetBrush("SidebarGlassBrush", Glass(
                Color.FromArgb(0xF2, 0x07, 0x0C, 0x18),
                Color.FromArgb(0xB3, 0x08, 0x0D, 0x19),
                Color.FromArgb(0xD9, 0x08, 0x0D, 0x19),
                Color.FromArgb(0x8C, 0x08, 0x0D, 0x19)));
            SetBrush("GlassBorderBrush", Gradient(
                Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x3D, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x66, 0x00, 0x00, 0x00)));
            SetBrush("GlassRimBrush", Gradient(
                Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)));
            SetBrush("GlassSurfaceBrush", GlossySurface(
                Color.FromArgb(0xD9, 0x20, 0x2E, 0x4C),
                Color.FromArgb(0x66, 0x12, 0x1C, 0x31),
                Color.FromArgb(0x4D, 0xE0, 0xEA, 0xFF),
                Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)));
            SetBrush("GlassPanelBrush", GlossySurface(
                Color.FromArgb(0xE0, 0x16, 0x21, 0x37),
                Color.FromArgb(0x80, 0x0E, 0x17, 0x29),
                Color.FromArgb(0x33, 0xC7, 0xD7, 0xF5),
                Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)));
            SetBrush("InputGlassBrush", Solid(Color.FromArgb(0x80, 0x1C, 0x2A, 0x44)));

            SetBrush("BackdropBrush", Gradient5(
                Color.FromRgb(0x6D, 0x28, 0xD9),
                Color.FromRgb(0x4F, 0x46, 0xE5),
                Color.FromRgb(0x25, 0x63, 0xEB),
                Color.FromRgb(0x08, 0x91, 0xB2),
                Color.FromRgb(0x06, 0xB6, 0xD4)));
            Set("WindowPanelBrush", Color.FromArgb(0x8C, 0x10, 0x1A, 0x2E));
            Set("SidebarBrush", Color.FromArgb(0x74, 0x0B, 0x12, 0x22));
            SetBrush("WindowOverlayBrush", Gradient(
                Color.FromArgb(0x80, 0x0A, 0x10, 0x20),
                Color.FromArgb(0xA6, 0x0E, 0x18, 0x30),
                Color.FromArgb(0xCC, 0x0A, 0x10, 0x20)));
        }
        else
        {
            Set("BgBrush", Color.FromRgb(0xF1, 0xF4, 0xFA));
            Set("PanelBrush", Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
            Set("CardBrush", Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF));
            Set("CardHoverBrush", Color.FromRgb(0xF0, 0xF4, 0xFF));
            Set("HoverBrush", Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
            Set("BorderBrush2", Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF));
            Set("TextBrush", Color.FromRgb(0x10, 0x1A, 0x33));
            Set("SubTextBrush", Color.FromRgb(0x49, 0x58, 0x74));
            SetColor("ShadowColor", Color.FromRgb(0xFF, 0xFF, 0xFF));

            SetBrush("GlassBrush", Glass(
                Color.FromArgb(0xC4, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
            SetBrush("SidebarGlassBrush", Glass(
                Color.FromArgb(0xA6, 0xFD, 0xFE, 0xFF),
                Color.FromArgb(0x2E, 0xF1, 0xF6, 0xFF),
                Color.FromArgb(0x5E, 0xEE, 0xF3, 0xFF),
                Color.FromArgb(0x1F, 0xEA, 0xF0, 0xFF)));
            SetBrush("GlassBorderBrush", Gradient(
                Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x4D, 0x0A, 0x12, 0x22)));
            SetBrush("GlassRimBrush", Gradient(
                Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)));
            SetBrush("GlassSurfaceBrush", GlossySurface(
                Color.FromArgb(0xC4, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)));
            SetBrush("GlassPanelBrush", GlossySurface(
                Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
            SetBrush("InputGlassBrush", Solid(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF)));

            SetBrush("BackdropBrush", Gradient5(
                Color.FromRgb(0xC4, 0xB5, 0xFD),
                Color.FromRgb(0xA5, 0xB4, 0xFC),
                Color.FromRgb(0x93, 0xC5, 0xFD),
                Color.FromRgb(0x7D, 0xD3, 0xFC),
                Color.FromRgb(0x67, 0xE8, 0xF9)));
            Set("WindowPanelBrush", Color.FromArgb(0x73, 0xFF, 0xFF, 0xFF));
            Set("SidebarBrush", Color.FromArgb(0x5E, 0xF5, 0xF8, 0xFD));
            SetBrush("WindowOverlayBrush", Gradient(
                Color.FromArgb(0x14, 0xF4, 0xF7, 0xFC),
                Color.FromArgb(0x24, 0xED, 0xF2, 0xFA),
                Color.FromArgb(0x3A, 0xF3, 0xF6, 0xFB)));
        }
    }

    /// <summary>有自定义背景图时，让背景更明显地透进玻璃面板；清除后恢复。</summary>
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

    private static LinearGradientBrush Gradient5(Color c1, Color c2, Color c3, Color c4, Color c5)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        brush.GradientStops.Add(new GradientStop(c1, 0));
        brush.GradientStops.Add(new GradientStop(c2, 0.25));
        brush.GradientStops.Add(new GradientStop(c3, 0.55));
        brush.GradientStops.Add(new GradientStop(c4, 0.8));
        brush.GradientStops.Add(new GradientStop(c5, 1));
        return brush;
    }

    /// <summary>玻璃反射渐变：左上亮、中段暗、再亮一点、右下暗，模拟液体玻璃的受光。</summary>
    private static LinearGradientBrush Glass(Color a, Color b, Color c, Color d)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        brush.GradientStops.Add(new GradientStop(a, 0));
        brush.GradientStops.Add(new GradientStop(b, 0.32));
        brush.GradientStops.Add(new GradientStop(c, 0.62));
        brush.GradientStops.Add(new GradientStop(d, 1));
        return brush;
    }

    /// <summary>
    /// 液态玻璃表面：半透明底色 + 左上角镜面高光 + 底部反光。
    /// 用 DrawingBrush 归一化坐标，能随按钮/胶囊尺寸自动拉伸。
    /// </summary>
    private static DrawingBrush GlossySurface(Color top, Color bottom, Color specular, Color sheen)
    {
        var fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        fill.GradientStops.Add(new GradientStop(top, 0));
        fill.GradientStops.Add(new GradientStop(bottom, 0.55));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(
            (byte)Math.Min(255, top.A + 20), top.R, top.G, top.B), 1));

        var group = new DrawingGroup();

        var baseRect = new GeometryDrawing(fill, null, new RectangleGeometry(new Rect(0, 0, 1, 1)));
        group.Children.Add(baseRect);

        var spec = new GeometryDrawing
        {
            Brush = new RadialGradientBrush(specular, Color.FromArgb(0, specular.R, specular.G, specular.B)),
            Geometry = new EllipseGeometry(new Point(0.22, 0.16), 0.42, 0.3)
        };
        group.Children.Add(spec);

        var bottomSheen = new GeometryDrawing
        {
            Brush = new RadialGradientBrush(Color.FromArgb(0, sheen.R, sheen.G, sheen.B), sheen),
            Geometry = new EllipseGeometry(new Point(0.62, 1.05), 0.55, 0.22)
        };
        group.Children.Add(bottomSheen);

        var brush = new DrawingBrush(group)
        {
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill
        };
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Gradient(Color start, Color middle, Color end)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        brush.GradientStops.Add(new GradientStop(start, 0));
        brush.GradientStops.Add(new GradientStop(middle, 0.5));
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
