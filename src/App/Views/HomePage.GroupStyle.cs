using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>分组样式弹层：重新选择图标与强调色。</summary>
public partial class HomePage
{
    private Task ShowGroupStyleAsync(string groupId, Layout? host = null)
    {
        var tcs = new TaskCompletionSource();
        var group = _app.Tasks.ListGroups().FirstOrDefault(g => g.Id == groupId);
        if (group is null) { tcs.TrySetResult(); return tcs.Task; }

        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.72) };
        var cardFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var card = UiKit.GlassCard(cardFill, ThemeColors.Border(IsLight), IsLight, 22, 16);
        card.VerticalOptions = LayoutOptions.Center;
        card.Margin = new Thickness(20, 0);
        overlay.Children.Add(card);

        var stack = new VerticalStackLayout { Spacing = 14 };
        stack.Children.Add(new Label { Text = $"分组样式 · {group.Name}", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = ThemeColors.Text(IsLight) });

        var icon = group.Icon ?? GroupIcons[0];
        var color = group.Color ?? GroupColors[0];

        var iconGrid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        for (int i = 0; i < 4; i++) iconGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < 3; i++) iconGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var iconButtons = new List<(string Icon, Button Btn)>();
        for (int i = 0; i < GroupIcons.Length; i++)
        {
            var ic = GroupIcons[i];
            var b = new Button
            {
                Text = ic, FontSize = 18, Padding = 0, HeightRequest = 40, CornerRadius = 12,
                BackgroundColor = ic == icon ? ThemeColors.Selected(IsLight) : Colors.Transparent,
                TextColor = ThemeColors.Text(IsLight), BorderWidth = 0,
            };
            var captured = ic;
            b.Clicked += (_, _) =>
            {
                icon = captured;
                foreach (var (icn, btn) in iconButtons)
                    btn.BackgroundColor = icn == captured ? ThemeColors.Selected(IsLight) : Colors.Transparent;
                UiKit.Pulse(b);
            };
            iconButtons.Add((ic, b));
            iconGrid.Add(b, i % 4, i / 4);
        }
        stack.Children.Add(iconGrid);

        var colorRow = new HorizontalStackLayout { Spacing = 8 };
        var colorButtons = new List<(string Hex, Button Btn)>();
        foreach (var hex in GroupColors)
        {
            var b = new Button
            {
                BackgroundColor = Color.FromArgb(hex), Text = " ", Padding = 0,
                WidthRequest = 34, HeightRequest = 34, CornerRadius = 17, BorderWidth = 0,
            };
            if (hex == color) { b.BorderWidth = 3; b.BorderColor = ThemeColors.Text(IsLight); }
            var capturedHex = hex;
            b.Clicked += (_, _) =>
            {
                color = capturedHex;
                foreach (var (hx, btn) in colorButtons)
                {
                    btn.BorderWidth = hx == capturedHex ? 3 : 0;
                    btn.BorderColor = ThemeColors.Text(IsLight);
                }
                UiKit.Pulse(b);
            };
            colorButtons.Add((hex, b));
            colorRow.Children.Add(b);
        }
        stack.Children.Add(new ScrollView
        {
            Content = colorRow, Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        });

        var actions = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10 };
        var cancel = MakeGhostButton("取消");
        cancel.HeightRequest = 46; cancel.CornerRadius = 23;
        cancel.Clicked += (_, _) => { Close(); tcs.TrySetResult(); };
        var ok = MakePrimaryButton("保存");
        ok.HeightRequest = 46; ok.CornerRadius = 23;
        ok.Clicked += (_, _) =>
        {
            try
            {
                _app.UpdateGroupAppearance(group.Id, color, icon);
                Close();
                RefreshAll();
            }
            catch (Exception ex) { DisplayAlert("无法保存", ex.Message, "知道了"); }
            tcs.TrySetResult();
        };
        actions.Add(cancel);
        actions.Add(ok, 1);
        stack.Children.Add(actions);

        card.Content = stack;
        (host ?? _page).Children.Add(overlay);
        UiKit.Fade(overlay, 0, 0);
        UiKit.SlideUp(card);
        UiKit.Fade(overlay, 1, 160);

        void Close()
        {
            if (overlay.Parent is Layout li) li.Children.Remove(overlay);
        }
        return tcs.Task;
    }
}
