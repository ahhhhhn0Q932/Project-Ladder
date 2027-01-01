using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>圆角玻璃/亚克力质感的样式与轻量动效工具（圆角、半透明、渐变高光描边、柔和投影）。</summary>
public static class UiKit
{
    /// <summary>圆角玻璃卡片外观：半透明填充 + 渐变高光描边 + 柔和投影。</summary>
    public static Border GlassCard(Color fill, Color stroke, bool light, double radius = 18, double padding = 14,
        bool elevated = false, View? content = null)
    {
        return new Border
        {
            BackgroundColor = fill,
            Stroke = stroke,
            StrokeShape = new RoundRectangle { CornerRadius = radius },
            StrokeThickness = 1,
            Padding = new Thickness(padding),
            Shadow = GlassShadow(light, elevated),
            Content = content,
        };
    }

    public static Shadow GlassShadow(bool light, bool elevated = false) => new()
    {
        Brush = new SolidColorBrush(light ? Color.FromRgba(20, 32, 27, 0.18) : Colors.Black),
        Offset = new Point(0, elevated ? 6 : 2),
        Radius = (float)(elevated ? 18 : 8),
        Opacity = light ? 0.22f : 0.32f,
    };

    /// <summary>按压反馈：轻微缩小再回弹。</summary>
    public static async void Pulse(VisualElement element, double scale = 0.97)
    {
        try
        {
            await element.ScaleTo(scale, 70, Easing.CubicOut);
            await element.ScaleTo(1, 110, Easing.CubicInOut);
        }
        catch { }
    }

    /// <summary>新内容入场：淡入并轻微上移。</summary>
    public static async void FadeSlideIn(VisualElement element, int delayMs = 0, bool fromTop = false)
    {
        try
        {
            element.Opacity = 0;
            element.TranslationY = fromTop ? -8 : 10;
            if (delayMs > 0) await Task.Delay(delayMs);
            await Task.WhenAll(
                element.FadeTo(1, 180, Easing.CubicOut),
                element.TranslateTo(0, 0, 200, Easing.CubicOut));
        }
        catch { }
    }

    /// <summary>弹窗/抽屉入场：自底部滑入 + 背景淡入。</summary>
    public static async void SlideUp(VisualElement element, uint length = 220)
    {
        try
        {
            var start = element.TranslationY;
            element.TranslationY = Math.Max(80, element.Height > 0 ? element.Height * 0.5 : 160);
            await element.TranslateTo(0, 0, length, Easing.CubicOut);
        }
        catch { }
    }

    public static async void Fade(VisualElement element, double to, uint length = 180)
    {
        try { await element.FadeTo(to, length, Easing.CubicOut); }
        catch { }
    }
}
