using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>新建分组弹层：名称 + 图标选择 + 强调色选择。</summary>
public partial class HomePage
{
    private static readonly string[] GroupIcons = { "📌", "📚", "💼", "🏠", "💡", "🎯", "🎵", "🏃", "⭐", "🧩", "❤", "🧪" };
    private static readonly string[] GroupColors = { "#F87171", "#FB923C", "#FACC15", "#4ADE80", "#2DD4BF", "#60A5FA", "#A78BFA", "#E879F9" };

    private Task ShowGroupCreateAsync(Layout? host = null)
    {
        var tcs = new TaskCompletionSource();
        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.72) };
        var cardFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var card = UiKit.GlassCard(cardFill, ThemeColors.Border(IsLight), IsLight, 22, 16);
        card.VerticalOptions = LayoutOptions.Center;
        card.Margin = new Thickness(20, 0);
        card.Shadow = UiKit.GlassShadow(IsLight, elevated: true);
        overlay.Children.Add(card);

        var stack = new VerticalStackLayout { Spacing = 14 };
        stack.Children.Add(new Label { Text = "新建分组", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = ThemeColors.Text(IsLight) });

        var nameEntry = new Entry
        {
            Placeholder = "分组名称",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = IsLight ? Color.FromArgb("#F1F3F5") : Color.FromArgb("#2A3038"),
            FontSize = 15,
        };
        stack.Children.Add(nameEntry);

        var icon = GroupIcons[0];
        var color = GroupColors[0];

        stack.Children.Add(new Label { Text = "选择图标", FontSize = 12, TextColor = ThemeColors.Muted(IsLight) });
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
                BackgroundColor = Colors.Transparent, TextColor = ThemeColors.Text(IsLight), BorderWidth = 0,
            };
            var captured = ic;
            b.Clicked += (_, _) =>
            {
                icon = captured;
                foreach (var (icn, btn) in iconButtons)
                {
                    btn.BackgroundColor = icn == captured ? ThemeColors.Selected(IsLight) : Colors.Transparent;
                }
                UiKit.Pulse(b);
            };
            iconButtons.Add((ic, b));
            iconGrid.Add(b, i % 4, i / 4);
        }
        stack.Children.Add(iconGrid);

        stack.Children.Add(new Label { Text = "强调色", FontSize = 12, TextColor = ThemeColors.Muted(IsLight) });
        var colorRow = new HorizontalStackLayout { Spacing = 8 };
        var colorButtons = new List<(string Hex, Button Btn)>();
        foreach (var hex in GroupColors)
        {
            var b = new Button
            {
                BackgroundColor = Color.FromArgb(hex), Text = " ", Padding = 0,
                WidthRequest = 34, HeightRequest = 34, CornerRadius = 17, BorderWidth = 0,
            };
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
        var ok = MakePrimaryButton("创建");
        ok.HeightRequest = 46; ok.CornerRadius = 23;
        ok.Clicked += async (_, _) =>
        {
            var name = (nameEntry.Text ?? string.Empty).Trim();
            if (name.Length == 0) { await DisplayAlert("请填写名称", "分组名称不能为空。", "知道了"); return; }
            try
            {
                var created = _app.AddGroup(name, color, icon);
                Close();
                _tasksVm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.Group, GroupId = created.Id, Label = created.Name, Icon = created.Icon, Color = created.Color });
                _currentTab = TaskTab;
                RefreshAll();
                tcs.TrySetResult();
            }
            catch (Exception ex) { await DisplayAlert("无法创建", ex.Message, "知道了"); }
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
