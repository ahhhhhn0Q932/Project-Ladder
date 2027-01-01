using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>阶段 2 日历视图：月历（未完成任务最高重要性标点）+ 选中日任务列表 + 只读时间轴。
/// 点日期/翻月只做局部刷新，不整页重建（整页重建曾在 Android 上导致跳回任务页）。</summary>
public partial class HomePage
{
    private DateOnly _calendarMonth = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly _calendarSelected = DateOnly.FromDateTime(DateTime.Today);
    private VerticalStackLayout? _calendarDayPanel;
    private Grid? _calendarGrid;
    private Label? _calendarMonthLabel;
    private Dictionary<DateOnly, List<TaskItem>> _calendarByDay = new();

    private void RenderCalendarView()
    {
        _calendarByDay = LoadCalendarMonthData();

        var root = new VerticalStackLayout { Spacing = 10 };

        // 月份切换行
        _calendarMonthLabel = new Label
        {
            Text = $"{_calendarMonth.Year} 年 {_calendarMonth.Month} 月",
            FontSize = 16, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight), HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var prev = MakeGhostButton("‹");
        var next = MakeGhostButton("›");
        prev.WidthRequest = 44; next.WidthRequest = 44;
        prev.Clicked += (_, _) => ShiftCalendarMonth(-1);
        next.Clicked += (_, _) => ShiftCalendarMonth(1);
        var monthRow = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        monthRow.Add(prev);
        monthRow.Add(_calendarMonthLabel, 1);
        monthRow.Add(next, 2);
        root.Children.Add(monthRow);

        // 日历网格
        _calendarGrid = BuildCalendarGrid();
        root.Children.Add(_calendarGrid);

        // 选中日任务列表（独立容器：点日期时只刷新这里，不整页重建）
        _calendarDayPanel = new VerticalStackLayout { Spacing = 10 };
        FillCalendarDayPanel(_calendarDayPanel);
        root.Children.Add(_calendarDayPanel);

        _contentArea.Children.Add(root);
    }

    private Dictionary<DateOnly, List<TaskItem>> LoadCalendarMonthData()
    {
        var monthStart = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var byDay = new Dictionary<DateOnly, List<TaskItem>>();
        foreach (var t in _app.Tasks.List(new TaskQuery { Status = ProjectLadder.Core.TaskStatus.Open, IncludeInbox = false }))
        {
            var d = t.LocalDueDate ?? t.LocalStartDate;
            if (d is not { } day) continue;
            if (day < monthStart || day > monthEnd) continue;
            if (!byDay.TryGetValue(day, out var list)) byDay[day] = list = new();
            list.Add(t);
        }
        return byDay;
    }

    private void ShiftCalendarMonth(int delta)
    {
        _calendarMonth = _calendarMonth.AddMonths(delta);
        _calendarSelected = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1);
        _calendarByDay = LoadCalendarMonthData();
        if (_calendarMonthLabel is not null)
            _calendarMonthLabel.Text = $"{_calendarMonth.Year} 年 {_calendarMonth.Month} 月";
        if (_calendarGrid?.Parent is VerticalStackLayout root)
        {
            int idx = root.Children.IndexOf(_calendarGrid);
            _calendarGrid = BuildCalendarGrid();
            if (idx >= 0) root.Children[idx] = _calendarGrid;
            UiKit.FadeSlideIn(_calendarGrid, 0, fromTop: delta < 0);
        }
        FillCalendarDayPanel(_calendarDayPanel);
        AnimateCalendarDayContent();
    }

    private Grid BuildCalendarGrid()
    {
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 2 };
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        string[] weekNames = { "一", "二", "三", "四", "五", "六", "日" };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 7; i++)
            grid.Add(new Label
            {
                Text = weekNames[i], FontSize = 11, TextColor = ThemeColors.Muted(IsLight),
                HorizontalTextAlignment = TextAlignment.Center,
            }, i, 0);

        var monthStart = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, 1);
        int firstOffset = ((int)monthStart.DayOfWeek + 6) % 7;
        int daysInMonth = DateTime.DaysInMonth(_calendarMonth.Year, _calendarMonth.Month);
        int rows = (firstOffset + daysInMonth + 6) / 7 + 1;
        while (grid.RowDefinitions.Count < rows) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(_calendarMonth.Year, _calendarMonth.Month, day);
            int cell = firstOffset + day - 1;
            int col = cell % 7;
            int row = cell / 7 + 1;
            _calendarByDay.TryGetValue(date, out var tasksOnDay);
            var topImp = tasksOnDay is { Count: > 0 } ? tasksOnDay.Min(t => t.Importance) : (Importance?)null;
            bool isSelected = date == _calendarSelected;

            var cellStack = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Center };
            cellStack.Add(new Label
            {
                Text = day.ToString(), FontSize = 13,
                TextColor = isSelected ? ThemeColors.BrandText : ThemeColors.Text(IsLight),
                HorizontalTextAlignment = TextAlignment.Center,
            });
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
            tap.Tapped += async (_, _) =>
            {
                // 选中格先做一个轻微弹性缩放
                _ = AnimateTapCellAsync(cellBorder);
                _calendarSelected = capturedDate;
                RefreshCalendarSelection(); // 只更新网格选中态与下方列表，不整页重建
            };
            cellBorder.GestureRecognizers.Add(tap);
            grid.Add(cellBorder, col, row);
        }
        return grid;
    }

    private void FillCalendarDayPanel(VerticalStackLayout panel)
    {
        panel.Children.Clear();
        var selectedTasks = _app.Tasks.List(new TaskQuery { Status = ProjectLadder.Core.TaskStatus.Open, IncludeInbox = false })
            .Where(t => (t.LocalDueDate ?? t.LocalStartDate) == _calendarSelected)
            .OrderBy(t => t.StartAt ?? t.DueAt)
            .ToList();

        panel.Children.Add(new Label
        {
            Text = $"{_calendarSelected:yyyy年M月d日} · {selectedTasks.Count} 项",
            FontSize = 13, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight), Margin = new Thickness(2, 6, 0, 0),
        });

        if (selectedTasks.Count == 0)
        {
            panel.Children.Add(MutedLabel("这一天没有任务。", false));
            return;
        }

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
            // 只读时间轴：有开始与截止显示区间条；无开始时间不画假条
            if (t.StartAt is { } start && t.DueAt is { } due && due > start)
            {
                stack.Children.Add(new Grid
                {
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                    ColumnSpacing = 8,
                    Children =
                    {
                        new Label { Text = "时间轴", FontSize = 10, TextColor = ThemeColors.Muted(IsLight), VerticalTextAlignment = TextAlignment.Center },
                        new Border
                        {
                            StrokeThickness = 0,
                            StrokeShape = new RoundRectangle { CornerRadius = 3 },
                            HeightRequest = 6,
                            VerticalOptions = LayoutOptions.Center,
                            BackgroundColor = ThemeColors.ImportanceColor(t.Importance, IsLight).WithAlpha(0.55f),
                        },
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
            panel.Children.Add(card);
        }
    }

    /// <summary>点日期后的轻量刷新：替换网格与下方任务列表，不触碰页面级滚动容器。</summary>
    private void RefreshCalendarSelection()
    {
        if (_calendarDayPanel?.Parent is not VerticalStackLayout root) return;
        FillCalendarDayPanel(_calendarDayPanel);
        AnimateCalendarDayContent();
        int idx = root.Children.IndexOf(_calendarGrid);
        _calendarGrid = BuildCalendarGrid();
        if (idx >= 0) root.Children[idx] = _calendarGrid;
    }

    private static async Task AnimateTapCellAsync(View cell)
    {
        try
        {
            await cell.ScaleTo(1.14, 90, Easing.CubicOut);
            await cell.ScaleTo(1.0, 140, Easing.CubicOut);
        }
        catch { }
    }

    private void AnimateCalendarDayContent()
    {
        if (_calendarDayPanel is null) return;
        int delay = 0;
        foreach (var child in _calendarDayPanel.Children.OfType<VisualElement>())
        {
            UiKit.FadeSlideIn(child, delay);
            delay += 35;
            if (delay > 180) break;
        }
    }
}
