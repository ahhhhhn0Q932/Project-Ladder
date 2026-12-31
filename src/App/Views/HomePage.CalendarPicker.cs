using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>自绘月历 + 时间选择弹层（替代手输日期，参考 MS ToDo 的日期选择体验）。</summary>
public partial class HomePage
{
    private Task<DateTimeOffset?> PickDueDateAsync(DateTimeOffset? current, string tz, VisualElement host)
    {
        var tcs = new TaskCompletionSource<DateTimeOffset?>();
        var zone = TimeUtil.ResolveZone(tz);
        var currentLocal = current is { } c ? TimeUtil.InZone(c, tz) : TimeUtil.InZone(DateTimeOffset.Now, tz);
        var selectedDate = DateOnly.FromDateTime(currentLocal.DateTime);
        var selectedTime = current is { } c2
            ? new TimeSpan(currentLocal.Hour, currentLocal.Minute, 0)
            : new TimeSpan(18, 0, 0);

        // 半透明玻璃弹层叠在编辑页上会互相透出导致看不清，这里改成完全不透明的实色卡片。
        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.72) };
        var cardFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var card = UiKit.GlassCard(cardFill, ThemeColors.Border(IsLight), IsLight, 22, 16);
        card.VerticalOptions = LayoutOptions.Center;
        card.Margin = new Thickness(20, 0);
        card.Shadow = UiKit.GlassShadow(IsLight, elevated: true);
        overlay.Children.Add(card);

        var root = new VerticalStackLayout { Spacing = 10 };

        // 标题行：选中的日期与时间
        var selectedLabel = new Label
        {
            Text = "",
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight),
            HorizontalTextAlignment = TextAlignment.Center,
        };
        root.Children.Add(selectedLabel);

        // 月历头
        var monthLabel = new Label
        {
            FontSize = 15, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight), HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var prevBtn = MakeGhostButton("‹");
        prevBtn.WidthRequest = 44; prevBtn.HeightRequest = 40; prevBtn.Padding = 0; prevBtn.FontSize = 18;
        var nextBtn = MakeGhostButton("›");
        nextBtn.WidthRequest = 44; nextBtn.HeightRequest = 40; nextBtn.Padding = 0; nextBtn.FontSize = 18;
        var monthRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
        };
        monthRow.Add(prevBtn);
        monthRow.Add(monthLabel, 1);
        monthRow.Add(nextBtn, 2);
        root.Children.Add(monthRow);

        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < 7; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var name in new[] { "一", "二", "三", "四", "五", "六", "日" })
        {
            var wl = new Label
            {
                Text = name, FontSize = 11, TextColor = ThemeColors.Muted(IsLight),
                HorizontalTextAlignment = TextAlignment.Center,
            };
            grid.Add(wl, grid.Children.Count % 7, 0);
        }
        root.Children.Add(grid);

        var shownMonth = new DateOnly(selectedDate.Year, selectedDate.Month, 1);
        void RenderMonth()
        {
            monthLabel.Text = $"{shownMonth.Year} 年 {shownMonth.Month} 月";
            // 移除旧日期按钮（保留表头 7 个 label）
            while (grid.Children.Count > 7) grid.Children.RemoveAt(7);
            // 清掉旧行定义，只保留表头行 + 6 周
            grid.RowDefinitions.Clear();
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            int firstOffset = ((int)shownMonth.DayOfWeek + 6) % 7; // 周一为 0
            int daysInMonth = DateTime.DaysInMonth(shownMonth.Year, shownMonth.Month);
            for (int day = 1; day <= daysInMonth; day++)
            {
                int cell = firstOffset + day - 1;
                var date = new DateOnly(shownMonth.Year, shownMonth.Month, day);
                bool isSelected = date == selectedDate;
                var b = new Button
                {
                    Text = day.ToString(),
                    FontSize = 13,
                    Padding = 0,
                    MinimumWidthRequest = 0,
                    MinimumHeightRequest = 0,
                    HeightRequest = 38,
                    CornerRadius = 19,
                    BorderWidth = 0,
                    BackgroundColor = isSelected ? ThemeColors.Brand : Colors.Transparent,
                    TextColor = isSelected ? ThemeColors.BrandText : ThemeColors.Text(IsLight),
                    FontAttributes = isSelected ? FontAttributes.Bold : FontAttributes.None,
                };
                var captured = date;
                b.Clicked += (_, _) =>
                {
                    selectedDate = captured;
                    UiKit.Pulse(b);
                    RenderMonth();
                    UpdateSelectedText();
                };
                grid.Add(b, cell % 7, cell / 7 + 1);
            }
        }

        void UpdateSelectedText()
        {
            selectedLabel.Text = $"{selectedDate:yyyy年M月d日} {selectedTime:hh\\:mm}";
        }

        prevBtn.Clicked += (_, _) => { shownMonth = shownMonth.AddMonths(-1); UiKit.Pulse(prevBtn); RenderMonth(); };
        nextBtn.Clicked += (_, _) => { shownMonth = shownMonth.AddMonths(1); UiKit.Pulse(nextBtn); RenderMonth(); };
        RenderMonth();

        // 时间选择（原生 TimePicker）
        var timeRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 10,
        };
        timeRow.Add(new Label { Text = "时间", FontSize = 13, TextColor = ThemeColors.Muted(IsLight), VerticalTextAlignment = TextAlignment.Center });
        var timePicker = new TimePicker
        {
            Time = selectedTime,
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = IsLight ? Color.FromArgb("#F1F3F5") : Color.FromArgb("#2A3038"),
            FontSize = 14,
            HorizontalOptions = LayoutOptions.End,
        };
        timePicker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TimePicker.Time) && timePicker.Time is TimeSpan ts)
            {
                selectedTime = ts;
                UpdateSelectedText();
            }
        };
        timeRow.Add(timePicker, 1);
        root.Children.Add(timeRow);
        UpdateSelectedText();

        // 快捷选项行：今天 / 明天 / 清除时间记忆
        var quick = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center };
        var todayBtn = MakeGhostButton("今天");
        todayBtn.Clicked += (_, _) => { selectedDate = DateOnly.FromDateTime(TimeUtil.InZone(DateTimeOffset.Now, tz).DateTime); shownMonth = new DateOnly(selectedDate.Year, selectedDate.Month, 1); RenderMonth(); UpdateSelectedText(); };
        var tomorrowBtn = MakeGhostButton("明天");
        tomorrowBtn.Clicked += (_, _) => { selectedDate = DateOnly.FromDateTime(TimeUtil.InZone(DateTimeOffset.Now, tz).DateTime).AddDays(1); shownMonth = new DateOnly(selectedDate.Year, selectedDate.Month, 1); RenderMonth(); UpdateSelectedText(); };
        quick.Children.Add(todayBtn);
        quick.Children.Add(tomorrowBtn);
        root.Children.Add(quick);

        // 底部动作
        var actions = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 10,
        };
        var cancelBtn = MakeGhostButton("取消");
        cancelBtn.HeightRequest = 46;
        cancelBtn.CornerRadius = 23;
        cancelBtn.Clicked += (_, _) => { Close(); tcs.TrySetResult(null); };
        var okBtn = MakePrimaryButton("保存");
        okBtn.HeightRequest = 46;
        okBtn.CornerRadius = 23;
        okBtn.Clicked += (_, _) =>
        {
            var local = selectedDate.ToDateTime(TimeOnly.FromTimeSpan(selectedTime));
            var offset = zone.GetUtcOffset(local);
            var result = new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset);
            Close();
            tcs.TrySetResult(result);
        };
        actions.Add(cancelBtn);
        actions.Add(okBtn, 1);
        root.Children.Add(actions);

        card.Content = root;
        // 挂到调用方传入的宿主页面（编辑页）上，避免弹层被压在主页下面、退出编辑页才显现。
        if (host is Layout layout) layout.Children.Add(overlay);
        else if (host is ContentPage hostPage) { /* ContentPage 的根容器由调用方传入 Layout */ }
        UiKit.Fade(overlay, 0, 0);
        UiKit.SlideUp(card);
        UiKit.Fade(overlay, 1, 180);

        void Close()
        {
            if (overlay.Parent is Layout parentLayout) parentLayout.Children.Remove(overlay);
        }

        return tcs.Task;
    }
}
