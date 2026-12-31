using Microsoft.Maui.Controls;

namespace ProjectLadder.App.Views;

/// <summary>运行时主题色获取：浅色/深色共用同一套语义键，避免散落硬编码色值。</summary>
public static class ThemeColors
{
    public static Color Page(bool light) => light ? Color.FromArgb("#FAFAFA") : Color.FromArgb("#121212");
    public static Color Card(bool light) => light ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1C1C1C");
    public static Color Input(bool light) => light ? Color.FromArgb("#F1F3F5") : Color.FromArgb("#25282F");
    public static Color Text(bool light) => light ? Color.FromArgb("#1C1C1E") : Color.FromArgb("#EDEDED");
    public static Color Muted(bool light) => light ? Color.FromArgb("#6B7280") : Color.FromArgb("#9BA1A6");
    public static Color Border(bool light) => light ? Color.FromArgb("#E5E7EB") : Color.FromArgb("#2E2E2E");
    public static Color Selected(bool light) => light ? Color.FromArgb("#DDF8EA") : Color.FromArgb("#193B2E");
    public static Color AccentText(bool light) => light ? Color.FromArgb("#08643F") : Brand;
    public static Color Brand => Color.FromArgb("#3ECF8E");
    public static Color BrandText => Color.FromArgb("#0B1510");
}
