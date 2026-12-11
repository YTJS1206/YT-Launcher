using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YTLauncher.App.UI;

/// <summary>
/// 轻量动画工具：只用 Opacity 和 RenderTransform（合成线程处理，不触发布局），
/// 避免在滚动列表里做 Width/Height 动画导致掉帧。
/// 注意：动画结束后必须清掉动画时钟（FillBehavior.Stop + 复位），
/// 否则元素会一直带着「动画/合成层」状态，里面的文字会发糊。
/// </summary>
public static class Animations
{
    private static readonly CubicEase EaseOut = new() { EasingMode = EasingMode.EaseOut };
    private static readonly QuadraticEase EaseInOut = new() { EasingMode = EasingMode.EaseInOut };

    public static void FadeSlideIn(FrameworkElement element, double fromY = 14, int durationMs = 280,
        int delayMs = 0)
    {
        var created = false;

        if (element.RenderTransform is not TranslateTransform transform || transform.IsFrozen)
        {
            transform = new TranslateTransform();
            element.RenderTransform = transform;
            created = true;
        }

        element.Opacity = 0;
        transform.Y = fromY;

        var duration = TimeSpan.FromMilliseconds(durationMs);
        var begin = TimeSpan.FromMilliseconds(delayMs);

        var opacity = new DoubleAnimation(0, 1, duration)
        {
            EasingFunction = EaseOut,
            BeginTime = begin,
            FillBehavior = FillBehavior.Stop
        };

        var slide = new DoubleAnimation(fromY, 0, duration)
        {
            EasingFunction = EaseOut,
            BeginTime = begin,
            FillBehavior = FillBehavior.Stop
        };

        opacity.Completed += (_, _) =>
        {
            // 动画结束后恢复正常渲染路径：文字重新走 ClearType
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;

            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;

            if (created) element.RenderTransform = Transform.Identity;
        };

        element.BeginAnimation(UIElement.OpacityProperty, opacity);
        transform.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    /// <summary>切换页面：淡入 + 上移。</summary>
    public static void PageIn(FrameworkElement page) => FadeSlideIn(page, 18, 260);

    /// <summary>弹窗式出现：淡入 + 轻微放大。</summary>
    public static void PopIn(FrameworkElement element, int durationMs = 220)
    {
        element.Opacity = 0;

        var created = false;
        var scale = element.RenderTransform as ScaleTransform;
        if (scale is null || scale.IsFrozen)
        {
            scale = new ScaleTransform(0.96, 0.96);
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            created = true;
        }

        var duration = TimeSpan.FromMilliseconds(durationMs);

        var opacity = new DoubleAnimation(0, 1, duration)
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };

        var zoomX = new DoubleAnimation(0.96, 1, duration)
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };

        var zoomY = new DoubleAnimation(0.96, 1, duration)
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };

        opacity.Completed += (_, _) =>
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;

            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = 1;
            scale.ScaleY = 1;

            if (created) element.RenderTransform = Transform.Identity;
        };

        element.BeginAnimation(UIElement.OpacityProperty, opacity);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoomX);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoomY);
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
