using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>样式小工具（玻璃卡片、按钮、标签）。编辑页实现见 HomePage.Editor.cs / HomePage.CalendarPicker.cs。</summary>
public partial class HomePage
{
    private Border CardContainer() => UiKit.GlassCard(
        ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 18, 16);

    private Button MakePrimaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = ThemeColors.Brand,
        TextColor = ThemeColors.BrandText,
        CornerRadius = 14,
        Padding = new Thickness(14, 8),
        MinimumHeightRequest = 42,
        FontAttributes = FontAttributes.Bold,
        FontSize = 14,
        BorderWidth = 0,
    };

    private Button MakeGhostButton(string text) => new()
    {
        Text = text,
        BackgroundColor = ThemeColors.Card(IsLight),
        TextColor = ThemeColors.Text(IsLight),
        CornerRadius = 14,
        Padding = new Thickness(12, 6),
        MinimumHeightRequest = 36,
        FontSize = 12,
        BorderWidth = 0,
    };

    private Label MutedLabel(string text, bool large) => new()
    {
        Text = text,
        FontSize = large ? 14 : 12,
        TextColor = ThemeColors.Muted(IsLight),
    };

    private Color ImportanceColor(Importance imp) => ThemeColors.ImportanceColor(imp, IsLight);

    private string GroupNameOf(string? groupId)
        => groupId is null ? string.Empty : _app.Tasks.ListGroups().FirstOrDefault(g => g.Id == groupId)?.Name ?? string.Empty;

    private static string FormatDateForEntry(DateTimeOffset? value, string? tz)
        => value is null ? string.Empty : TimeUtil.InZone(value.Value, tz ?? TimeZoneInfo.Local.Id).ToString("yyyy-MM-dd HH:mm");

    /// <summary>把输入控件放进圆角玻璃卡片：去掉控件自身底色和 Android 默认下划线。</summary>
    private Border GlassInput(View input, double radius = 14, double horizontal = 6, double vertical = 2)
    {
        if (input is InputView iv)
        {
            iv.BackgroundColor = Colors.Transparent;
        }
        input.BackgroundColor = Colors.Transparent;
        var solid = IsLight ? Color.FromArgb("#F4F6F5") : Color.FromArgb("#23292F");
        var card = UiKit.GlassCard(solid, ThemeColors.Border(IsLight), IsLight, radius, 0);
        card.Padding = new Thickness(horizontal + 10, vertical, horizontal, vertical);
        card.Content = input;
        return card;
    }

    private static View Pad(View v)
    {
        v.Margin = new Thickness(0, 0, 8, 4);
        return v;
    }
}
