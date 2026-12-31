using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>阶段 2：MS ToDo 风格的重复周期编辑弹层——间隔数字 + 单位下拉 + 周几圆钮。</summary>
public partial class HomePage
{
    /// <summary>打开重复周期弹层。返回 (是否确认, 规则)；「不重复」返回 (true, null)，取消返回 (false, null)。</summary>
    private Task<(bool Confirmed, RepeatRule? Rule)> ShowRepeatEditorAsync(Grid host, RepeatRule? current, DateTimeOffset? anchorDue, string anchorTz)
    {
        var tcs = new TaskCompletionSource<(bool, RepeatRule?)>();
        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.72) };
        var cardFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var card = UiKit.GlassCard(cardFill, ThemeColors.Border(IsLight), IsLight, 22, 18);
        card.VerticalOptions = LayoutOptions.Center;
        card.Margin = new Thickness(20, 0);
        card.Shadow = UiKit.GlassShadow(IsLight, elevated: true);
        overlay.Children.Add(card);

        var stack = new VerticalStackLayout { Spacing = 16 };
        stack.Children.Add(new Label
        {
            Text = "重复周期…", FontSize = 18, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight),
        });

        var frequency = current?.Frequency ?? RepeatFrequency.Weekly;
        var interval = Math.Max(1, current?.Interval ?? 1);
        var selectedDays = new List<DayOfWeek>(current?.DaysOfWeek ?? Array.Empty<DayOfWeek>());

        // ---- 第一行：间隔数字 + 单位 ----
        var intervalEntry = new Entry
        {
            Text = interval.ToString(),
            Keyboard = Keyboard.Numeric,
            TextColor = ThemeColors.Text(IsLight),
            PlaceholderColor = ThemeColors.Muted(IsLight),
            BackgroundColor = Colors.Transparent,
            FontSize = 20,
            WidthRequest = 56,
        };
        var unitPicker = new Picker
        {
            ItemsSource = new List<string> { "天", "周", "月", "年" },
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = Colors.Transparent,
            FontSize = 16,
            SelectedIndex = frequency switch
            {
                RepeatFrequency.Daily => 0,
                RepeatFrequency.Weekly => 1,
                RepeatFrequency.Monthly => 2,
                RepeatFrequency.Yearly => 3,
                _ => 1,
            },
        };
        var unitRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 14,
        };
        unitRow.Add(intervalEntry, 0, 0);
        unitRow.Add(unitPicker, 1, 0);
        stack.Children.Add(unitRow);

        // ---- 第二行：周几圆钮（仅“周”显示） ----
        var dayGrid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (int i = 0; i < 4; i++) dayGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (int i = 0; i < 2; i++) dayGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var dayNames = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
        var dayLabels = new[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        var dayButtons = new List<(DayOfWeek Day, Button Btn)>();
        for (int i = 0; i < dayNames.Length; i++)
        {
            var day = dayNames[i];
            var b = new Button
            {
                Text = dayLabels[i],
                FontSize = 13,
                WidthRequest = 60, HeightRequest = 60,
                CornerRadius = 30,
                Padding = 0,
                BorderWidth = 1,
            };
            var captured = day;
            b.Clicked += (_, _) =>
            {
                if (selectedDays.Contains(captured)) selectedDays.Remove(captured);
                else selectedDays.Add(captured);
                StyleDayButtons();
                UiKit.Pulse(b);
            };
            dayButtons.Add((day, b));
            dayGrid.Add(b, i % 4, i / 4);
        }
        void StyleDayButtons()
        {
            foreach (var (day, btn) in dayButtons)
            {
                bool on = selectedDays.Contains(day);
                btn.BackgroundColor = on ? ThemeColors.Brand : Colors.Transparent;
                btn.TextColor = on ? ThemeColors.BrandText : ThemeColors.Text(IsLight);
                btn.BorderColor = ThemeColors.Border(IsLight);
            }
        }
        StyleDayButtons();

        var daySection = new VerticalStackLayout { Spacing = 4 };
        daySection.Children.Add(dayGrid);
        stack.Children.Add(daySection);

        void UpdateDaySectionVisibility()
        {
            bool weekly = frequency == RepeatFrequency.Weekly;
            daySection.IsVisible = weekly;
            if (weekly && selectedDays.Count == 0)
            {
                // 默认选中任务到期日的星期（或今天）
                var due = anchorDue ?? DateTimeOffset.Now;
                selectedDays.Add(TimeUtil.InZone(due, anchorTz).DayOfWeek);
                StyleDayButtons();
            }
        }
        unitPicker.SelectedIndexChanged += (_, _) =>
        {
            frequency = unitPicker.SelectedIndex switch
            {
                0 => RepeatFrequency.Daily,
                1 => RepeatFrequency.Weekly,
                2 => RepeatFrequency.Monthly,
                _ => RepeatFrequency.Yearly,
            };
            UpdateDaySectionVisibility();
        };
        UpdateDaySectionVisibility();

        // ---- 底部：不重复 / 取消 / 完成 ----
        var actions = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 8,
        };
        var clearBtn = MakeGhostButton("不重复");
        clearBtn.Clicked += (_, _) => { Close(); tcs.TrySetResult((true, null)); };
        var cancelBtn = MakeGhostButton("取消");
        cancelBtn.Clicked += (_, _) => { Close(); tcs.TrySetResult((false, null)); };
        var okBtn = MakePrimaryButton("完成");
        okBtn.Clicked += (_, _) =>
        {
            int n = 1;
            int.TryParse((intervalEntry.Text ?? string.Empty).Trim(), out n);
            if (n < 1) n = 1;
            var rule = new RepeatRule
            {
                Frequency = frequency,
                Interval = n,
                DaysOfWeek = frequency == RepeatFrequency.Weekly && selectedDays.Count > 0
                    ? selectedDays.Distinct().OrderBy(d => ((int)d + 6) % 7).ToArray()
                    : null,
            };
            Close();
            tcs.TrySetResult((true, rule));
        };
        actions.Add(clearBtn, 0, 0);
        actions.Add(cancelBtn, 1, 0);
        actions.Add(okBtn, 2, 0);
        stack.Children.Add(actions);

        card.Content = stack;
        host.Children.Add(overlay);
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
