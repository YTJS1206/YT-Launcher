using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YTLauncher.App.UI;

/// <summary>
/// 轻量动画工具：只用 Opacity 和 RenderTransform（合成线程处理，不触发布局），
/// 避免在滚动列表里做 Width/Height 动画导致掉帧。
/// </summary>
public static class Animations
{
    private static readonly CubicEase EaseOut = new() { EasingMode = EasingMode.EaseOut };
    private static readonly QuadraticEase EaseInOut = new() { EasingMode = EasingMode.EaseInOut };

    public static void FadeSlideIn(FrameworkElement element, double fromY = 14, int durationMs = 280,
        int delayMs = 0)
    {
        if (element.RenderTransform is not TranslateTransform transform || transform.IsFrozen)
        {
            transform = new TranslateTransform();
            element.RenderTransform = transform;
        }

        element.Opacity = 0;
        transform.Y = fromY;

        var duration = TimeSpan.FromMilliseconds(durationMs);
        var begin = TimeSpan.FromMilliseconds(delayMs);

        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = EaseOut, BeginTime = begin });

        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(fromY, 0, duration) { EasingFunction = EaseOut, BeginTime = begin });
    }

    /// <summary>切换页面：淡入 + 上移。</summary>
    public static void PageIn(FrameworkElement page) => FadeSlideIn(page, 18, 260);

    /// <summary>弹窗式出现：淡入 + 轻微放大。</summary>
    public static void PopIn(FrameworkElement element, int durationMs = 220)
    {
        element.Opacity = 0;

        var scale = element.RenderTransform as ScaleTransform;
        if (scale is null || scale.IsFrozen)
        {
            scale = new ScaleTransform(0.96, 0.96);
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = EaseOut });

        var duration = TimeSpan.FromMilliseconds(durationMs);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.96, 1, duration) { EasingFunction = EaseOut });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.96, 1, duration) { EasingFunction = EaseOut });
    }

    /// <summary>数字变化（进度条、计数）的平滑过渡。</summary>
    public static void AnimateValue(DependencyObject target, DependencyProperty property, double to,
        int durationMs = 300)
    {
        if (target is not IAnimatable animatable) return;

        var from = (double)target.GetValue(property);
        animatable.BeginAnimation(property,
            new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = EaseInOut });
    }
}
