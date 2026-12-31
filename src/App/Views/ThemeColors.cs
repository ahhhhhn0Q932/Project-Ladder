using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>
/// 运行时主题色与玻璃质感语义色：浅色/深色共用同一套键，色值集中在这里。
/// 层级约定：页面渐变（最低）→ 半透明玻璃卡片 → 悬浮导航/按钮 → 品牌强调；重要性用 4 组不同饱和度的色调区分。
/// </summary>
public static class ThemeColors
{
    // ---------- 基础表面 ----------
    public static Color Page(bool light) => light ? Color.FromArgb("#EEF3F1") : Color.FromArgb("#0E1114");

    /// <summary>标准玻璃卡片：半透明，透出页面渐变。</summary>
    public static Color Card(bool light) => light ? Color.FromRgba(255, 255, 255, 0.68) : Color.FromRgba(255, 255, 255, 0.055);

    /// <summary>更实的玻璃表面：按钮、输入控件、抽屉。</summary>
    public static Color CardStrong(bool light) => light ? Color.FromRgba(255, 255, 255, 0.88) : Color.FromRgba(255, 255, 255, 0.095);

    public static Color Input(bool light) => light ? Color.FromRgba(255, 255, 255, 0.55) : Color.FromRgba(255, 255, 255, 0.07);

    // ---------- 文本与描边 ----------
    public static Color Text(bool light) => light ? Color.FromArgb("#14201B") : Color.FromArgb("#F2F5F7");
    public static Color Muted(bool light) => light ? Color.FromArgb("#5F6B66") : Color.FromArgb("#9AA4AE");
    public static Color Border(bool light) => light ? Color.FromRgba(0, 0, 0, 0.08) : Color.FromRgba(255, 255, 255, 0.12);
    public static Color GlassStroke(bool light) => light ? Color.FromRgba(255, 255, 255, 0.95) : Color.FromRgba(255, 255, 255, 0.20);

    public static Color Selected(bool light) => light ? Color.FromRgba(62, 207, 142, 0.16) : Color.FromRgba(62, 207, 142, 0.20);
    public static Color AccentText(bool light) => light ? Color.FromArgb("#0A6B45") : Brand;
    public static Color Brand => Color.FromArgb("#3ECF8E");
    public static Color BrandText => Color.FromArgb("#04130C");

    // ---------- 页面渐变与背景光晕（衬出玻璃质感） ----------
    public static LinearGradientBrush PageBackground(bool light) => new()
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        {
            new GradientStop(light ? Color.FromArgb("#E6F6EE") : Color.FromArgb("#0F1D18"), 0f),
            new GradientStop(light ? Color.FromArgb("#EEF2F8") : Color.FromArgb("#0E1114"), 0.55f),
            new GradientStop(light ? Color.FromArgb("#E8EDF5") : Color.FromArgb("#0B0D10"), 1f),
        },
    };

    public static RadialGradientBrush Glow(Color color, bool light) => new()
    {
        Center = new Point(0.5, 0.5),
        Radius = 0.5,
        GradientStops =
        {
            new GradientStop(color.WithAlpha(light ? 0.28f : 0.32f), 0f),
            new GradientStop(color.WithAlpha(0f), 1f),
        },
    };

    /// <summary>对角高光描边，模拟玻璃边缘折射。</summary>
    public static Brush GlassStrokeBrush(bool light) => new LinearGradientBrush
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        {
            new GradientStop(light ? Color.FromRgba(255, 255, 255, 0.98) : Color.FromRgba(255, 255, 255, 0.34), 0f),
            new GradientStop(light ? Color.FromRgba(255, 255, 255, 0.55) : Color.FromRgba(255, 255, 255, 0.05), 1f),
        },
    };

    // ---------- 重要性四级：色相 + 饱和度区分 ----------
    public static Color ImportanceColor(Importance imp, bool light) => imp switch
    {
        Importance.I => Color.FromArgb(light ? "#D64545" : "#FF6B6B"),
        Importance.II => Color.FromArgb(light ? "#B26A00" : "#F5B955"),
        Importance.III => Color.FromArgb(light ? "#1D6FB8" : "#5AB0F0"),
        _ => Color.FromArgb(light ? "#5F6B66" : "#93A39B"),
    };

    /// <summary>重要性徽章底色：高饱和度的浅色玻璃。</summary>
    public static Color ImportanceTint(Importance imp, bool light) => imp switch
    {
        Importance.I => light ? Color.FromRgba(214, 69, 69, 0.14) : Color.FromRgba(255, 107, 107, 0.22),
        Importance.II => light ? Color.FromRgba(178, 106, 0, 0.14) : Color.FromRgba(245, 185, 85, 0.22),
        Importance.III => light ? Color.FromRgba(29, 111, 184, 0.13) : Color.FromRgba(90, 176, 240, 0.22),
        _ => light ? Color.FromRgba(95, 107, 102, 0.10) : Color.FromRgba(147, 163, 155, 0.14),
    };

    /// <summary>任务卡片底色：低饱和度微染色，让重要层级在整行上可见。</summary>
    public static Color ImportanceSurface(Importance imp, bool light) => imp switch
    {
        Importance.I => light ? Color.FromRgba(214, 69, 69, 0.085) : Color.FromRgba(255, 107, 107, 0.105),
        Importance.II => light ? Color.FromRgba(178, 106, 0, 0.075) : Color.FromRgba(245, 185, 85, 0.09),
        Importance.III => light ? Color.FromRgba(29, 111, 184, 0.075) : Color.FromRgba(90, 176, 240, 0.09),
        _ => light ? Color.FromRgba(255, 255, 255, 0.62) : Color.FromRgba(255, 255, 255, 0.045),
    };
}
