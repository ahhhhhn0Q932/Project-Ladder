using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>阶段 2 日历视图：月历（未完成任务最高重要性标点）+ 选中日任务列表 + 只读时间轴。</summary>
public partial class HomePage
{
    private DateOnly _calendarMonth = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly _calendarSelected = DateOnly.FromDateTime(DateTime.Today);
    private bool _taskViewIsCalendar;

    private void RenderCalendarView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };

        // 月份切换行
        var monthLabel = new Label
        {
            Text = $"{_calendarMonth.Year} 年 {_calendarMonth.Month} 月",
            FontSize = 16, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight), HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var prev = MakeGhostButton("‹");
        var next = MakeGhostButton("›");
        prev.WidthRequest = 44; next.WidthRequest = 44;
        var monthRow = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        monthRow.Add(prev);
        monthRow.Add(monthLabel, 1);
        monthRow.Add(next, 2);
        root.Children.Add(monthRow);

        // 日历网格（7 列）
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 2 };
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        string[] weekNames = { "一", "二", "三", "四", "五", "六", "日" };
        for (int i = 0; i < 7; i++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 7; i++)
            grid.Add(new Label
            {
                Text = weekNames[i], FontSize = 11, TextColor = ThemeColors.Muted(IsLight),
                HorizontalTextAlignment = TextAlignment.Center,
            }, i, 0);

        // 数据：本月所有未完成任务按本地日期分组，取最高重要性
        var monthStart = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var allOpen = _app.Tasks.List(new TaskQuery { Status = ProjectLadder.Core.TaskStatus.Open, IncludeInbox = false });
        var byDay = new Dictionary<DateOnly, List<TaskItem>>();
        foreach (var t in allOpen)
        {
            var d = t.LocalDueDate ?? t.LocalStartDate;
            if (d is not { } day) continue;
            if (day < monthStart || day > monthEnd) continue;
            if (!byDay.TryGetValue(day, out var list)) byDay[day] = list = new();
            list.Add(t);
        }

        int firstOffset = ((int)monthStart.DayOfWeek + 6) % 7;
        int daysInMonth = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
        int rows = (firstOffset + daysInMonth + 6) / 7 + 1;
        while (grid.RowDefinitions.Count < rows) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(monthStart.Year, monthStart.Month, day);
            int cell = firstOffset + day - 1;
            int row = cell / 7 + 1;
            int col = cell % 7;
            byDay.TryGetValue(date, out var tasksOnDay);
            var topImp = tasksOnDay is { Count: > 0 } ? tasksOnDay.Min(t => t.Importance) : (Importance?)null;
            bool isSelected = date == _calendarSelected;

            var cellStack = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Center };
            var dayLabel = new Label
            {
                Text = day.ToString(), FontSize = 13,
                TextColor = isSelected ? ThemeColors.BrandText : ThemeColors.Text(IsLight),
                HorizontalTextAlignment = TextAlignment.Center,
            };
            cellStack.Add(dayLabel);
            if (topImp is { } imp)
            {
                cellStack.Add(new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 3 },
                    WidthRequest = 6, HeightRequest = 6,
                    HorizontalOptions = LayoutOptions.Center,
                    BackgroundColor = ThemeColors.ImportanceColor(imp, IsLight),
                });
            }
            else
            {
                cellStack.Add(new BoxView { HeightRequest = 6, WidthRequest = 6, Color = Colors.Transparent });
            }

            var cellBorder = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(2, 3),
                BackgroundColor = isSelected ? ThemeColors.Brand : Colors.Transparent,
                Content = cellStack,
            };
            var capturedDate = date;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                _calendarSelected = capturedDate;
                RebuildContent(TaskTab);
            };
            cellBorder.GestureRecognizers.Add(tap);
            grid.Add(cellBorder, col, row);
        }
        root.Children.Add(grid);

        // 选中日任务列表（含只读时间轴条形）
        var selectedTasks = allOpen
            .Where(t => (t.LocalDueDate ?? t.LocalStartDate) == _calendarSelected)
            .OrderBy(t => t.StartAt ?? t.DueAt)
            .ToList();

        var dayHeader = new Label
        {
            Text = $"{_calendarSelected:yyyy年M月d日} · {selectedTasks.Count} 项",
            FontSize = 13, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight), Margin = new Thickness(2, 6, 0, 0),
        };
        root.Children.Add(dayHeader);

        if (selectedTasks.Count == 0)
        {
            root.Children.Add(MutedLabel("这一天没有任务。", false));
        }
        else
        {
            foreach (var t in selectedTasks)
            {
                var card = UiKit.GlassCard(ThemeColors.ImportanceSurface(t.Importance, IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 14, 10);
                var stack = new VerticalStackLayout { Spacing = 4 };
                stack.Children.Add(new Label
                {
                    Text = t.Title, FontSize = 14, FontAttributes = FontAttributes.Bold,
                    TextColor = ThemeColors.Text(IsLight), LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1,
                });
                stack.Children.Add(new Label
                {
                    Text = $"{t.Importance.Roman()} · {t.Importance.Label()}",
                    FontSize = 11, TextColor = ThemeColors.ImportanceColor(t.Importance, IsLight),
                });
                // 只读时间轴：有开始与截止则显示区间条，否则仅显示截止/开始时间。
                if (t.StartAt is { } start && t.DueAt is { } due && due > start)
                {
                    var totalMin = Math.Max(1, (due - start).TotalMinutes);
                    var bar = new Border
                    {
                        StrokeThickness = 0,
                        StrokeShape = new RoundRectangle { CornerRadius = 3 },
                        HeightRequest = 6,
                        BackgroundColor = ThemeColors.ImportanceColor(t.Importance, IsLight).WithAlpha(0.55f),
                        HorizontalOptions = LayoutOptions.Start,
                        WidthRequest = Math.Max(24, Math.Min(240, totalMin)),
                    };
                    stack.Children.Add(new Grid
                    {
                        ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                        ColumnSpacing = 8,
                        Children =
                        {
                            new Label { Text = "时间轴", FontSize = 10, TextColor = ThemeColors.Muted(IsLight), VerticalTextAlignment = TextAlignment.Center },
                            bar,
                        },
                    });
                    stack.Children.Add(new Label
                    {
                        Text = $"{TimeUtil.InZone(start, t.TimeZoneId):HH:mm} → {TimeUtil.InZone(due, t.TimeZoneId):HH:mm}",
                        FontSize = 10, TextColor = ThemeColors.Muted(IsLight),
                    });
                }
                else
                {
                    stack.Children.Add(new Label
                    {
                        Text = t.DueAt is { } d ? $"截止 {TimeUtil.InZone(d, t.TimeZoneId):yyyy-MM-dd HH:mm}" : "未安排开始时间",
                        FontSize = 10, TextColor = ThemeColors.Muted(IsLight),
                    });
                }
                card.Content = stack;
                root.Children.Add(card);
            }
        }

        prev.Clicked += (_, _) => { _calendarMonth = _calendarMonth.AddMonths(-1); _calendarSelected = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1); RebuildContent(TaskTab); };
        next.Clicked += (_, _) => { _calendarMonth = _calendarMonth.AddMonths(1); _calendarSelected = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1); RebuildContent(TaskTab); };

        _contentArea.Children.Add(root);
    }
}
