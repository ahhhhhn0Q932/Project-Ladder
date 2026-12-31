using Microsoft.Maui.Controls;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>主页主体区域渲染：任务列表、四象限、收集箱整理列表、回收站与设置。</summary>
public partial class HomePage
{
    private void RebuildContent(string tab)
    {
        // 每次重建都换全新的 ScrollView + 内容容器：
        // 复用一个 ScrollView 在 Android 上重新挂载后经常不重新测量，导致除任务页外一片空白。
        _scroll = new ScrollView
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        };
        _contentArea = new VerticalStackLayout { Spacing = 12 };
        _scroll.Content = _contentArea;
        _body.Content = _scroll;
        _headerTitle.Text = tab switch
        {
            TaskTab => "我的任务",
            QuadrantTab => "四象限",
            InboxTab => "收集箱",
            TrashTab => "回收站",
            _ => "设置",
        };

        switch (tab)
        {
            case TaskTab:
                RenderTasksTab();
                break;
            case QuadrantTab:
                RenderQuadrantTab();
                break;
            case InboxTab:
                RenderInboxTab();
                break;
            case TrashTab:
                RenderTrashTab();
                break;
            default:
                RenderSettingsTab();
                break;
        }
    }

    private void RenderTasksTab()
    {
        // 列表 / 日历 视图切换（阶段 2）
        var toggleRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 8,
        };
        var listTabBtn = MakeSegmentButton("列表", !_taskViewIsCalendar);
        var calTabBtn = MakeSegmentButton("日历", _taskViewIsCalendar);
        listTabBtn.Clicked += (_, _) => { if (_taskViewIsCalendar) { _taskViewIsCalendar = false; RebuildContent(TaskTab); } };
        calTabBtn.Clicked += (_, _) => { if (!_taskViewIsCalendar) { _taskViewIsCalendar = true; RebuildContent(TaskTab); } };
        toggleRow.Add(listTabBtn);
        toggleRow.Add(calTabBtn, 1);
        _contentArea.Children.Add(toggleRow);

        if (_taskViewIsCalendar)
        {
            RenderCalendarView();
            return;
        }

        var panel = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 10,
        };
        var searchRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        var search = new Entry
        {
            Text = _tasksVm.SearchText, Placeholder = "搜索标题或笔记", ReturnType = ReturnType.Search,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
            TextColor = ThemeColors.Text(IsLight), PlaceholderColor = ThemeColors.Muted(IsLight),
            BackgroundColor = Colors.Transparent, FontSize = 14, MinimumHeightRequest = 44,
        };
        var add = MakePrimaryButton("＋ 新建");
        add.Clicked += async (_, _) =>
        {
            UiKit.Pulse(add);
            await ShowTaskEditorAsync(null);
        };
        searchRow.Add(GlassInput(search, 16, 4, 2));
        searchRow.Add(add, 1);
        panel.Add(searchRow);

        var list = new CollectionView
        {
            IsGrouped = true, SelectionMode = SelectionMode.None,
            GroupHeaderTemplate = new DataTemplate(BuildDateHeader),
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        };
        var empty = new Label
        {
            TextColor = ThemeColors.Muted(IsLight), HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(12, 36),
        };
        list.EmptyView = empty;
        list.ItemTemplate = new DataTemplate(() => BuildTaskRow(UpdateResults));
        void UpdateResults()
        {
            empty.Text = !string.IsNullOrWhiteSpace(_tasksVm.SearchText) ? "没有匹配的任务，试试其他关键词。"
                    : _tasksVm.CurrentKind switch
                    {
                        HomeFilterKind.Completed => "完成的任务会出现在这里，可以随时取消完成。",
                        HomeFilterKind.Today => "今天没有待处理的任务。",
                        HomeFilterKind.All => "暂无待处理任务。点「＋ 新建」开始。",
                        _ => "这个分组暂无待处理任务。",
                    };
            list.ItemsSource = _tasksVm.Days;
        }
        // 搜索只替换结果，不重新挂载输入框，也不重复注册同一控件的事件。
        search.TextChanged += (_, e) =>
        {
            _tasksVm.SearchText = e.NewTextValue ?? string.Empty;
            UpdateResults();
        };

        // 分组条：竖向卡片（图标 + 名称 + 强调色），比纯文字胶囊更易辨识。
        var filters = new HorizontalStackLayout { Spacing = 8 };
        var chips = new List<(GroupFilterOption Option, Border Card, Label Name, Border IconBadge, Label IconLabel)>();
        void UpdateFilters()
        {
            foreach (var item in chips)
            {
                var option = item.Option;
                var active = _tasksVm.CurrentKind == option.Kind && _tasksVm.CurrentGroupId == option.GroupId;
                var accent = ParseGroupColor(option.Color);
                item.Card.BackgroundColor = active ? accent.WithAlpha(IsLight ? 0.16f : 0.22f) : ThemeColors.Card(IsLight);
                item.Card.Stroke = active ? accent : ThemeColors.GlassStroke(IsLight);
                item.IconBadge.BackgroundColor = accent.WithAlpha(IsLight ? 0.18f : 0.24f);
                item.IconLabel.TextColor = accent;
                item.Name.TextColor = active ? ThemeColors.Text(IsLight) : ThemeColors.Text(IsLight);
                item.Name.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
            }
        }
        foreach (var option in _tasksVm.Filters)
        {
            var accent = ParseGroupColor(option.Color);
            var iconText = string.IsNullOrWhiteSpace(option.Icon) ? DefaultFilterIcon(option.Kind) : option.Icon;
            // 只有分组卡片使用竖向样式；固定筛选也保持一致高度便于对齐。
            var card = new Border
            {
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(10, 8),
                BackgroundColor = ThemeColors.Card(IsLight),
                Stroke = ThemeColors.GlassStroke(IsLight),
                Shadow = UiKit.GlassShadow(IsLight),
                WidthRequest = 78,
            };
            var content = new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Center };
            var badge = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                WidthRequest = 30, HeightRequest = 30,
                HorizontalOptions = LayoutOptions.Center,
                BackgroundColor = accent.WithAlpha(IsLight ? 0.18f : 0.24f),
                Content = new Label
                {
                    Text = iconText, FontSize = 15,
                    TextColor = accent,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                },
            };
            var iconLabel = (Label)badge.Content;
            var name = new Label
            {
                Text = option.Label, FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation,
                MaxLines = 1,
                TextColor = ThemeColors.Text(IsLight),
            };
            content.Children.Add(badge);
            content.Children.Add(name);
            card.Content = content;
            var captured = option;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                UiKit.Pulse(card);
                _tasksVm.SelectFilter(captured);
                UpdateFilters();
                UpdateResults();
            };
            card.GestureRecognizers.Add(tap);
            chips.Add((option, card, name, badge, iconLabel));
            filters.Children.Add(card);
        }
        var manageBtn = MakeGhostButton("分组 ⚙");
        manageBtn.CornerRadius = 18;
        manageBtn.FontSize = 12;
        manageBtn.Clicked += async (_, _) =>
        {
            UiKit.Pulse(manageBtn);
            await ShowGroupManagerAsync();
        };
        // 横向滑动区用圆角线框包裹，与右侧「分组」按钮在视觉上成为一体，避免突兀分割。
        var filterScroll = new ScrollView
        {
            Content = filters, Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        };
        var filterFrame = new Border
        {
            StrokeThickness = 1,
            Stroke = ThemeColors.GlassStroke(IsLight),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            BackgroundColor = ThemeColors.Card(IsLight),
            Padding = new Thickness(6),
            Content = filterScroll,
        };
        var filterRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 6,
        };
        filterRow.Add(filterFrame);
        filterRow.Add(manageBtn, 1);
        panel.Add(filterRow, 0, 1);
        panel.Add(list, 0, 2);
        UpdateFilters();
        UpdateResults();
        _body.Content = panel;
        UiKit.FadeSlideIn(panel, 0);
    }

    private View BuildDateHeader()
    {
        var header = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(4, 12, 4, 6),
        };
        var date = MutedLabel("", true);
        date.FontAttributes = FontAttributes.Bold;
        var count = MutedLabel("", false);
        header.Add(date);
        header.Add(count, 1);
        header.BindingContextChanged += (_, _) =>
        {
            if (header.BindingContext is not TaskDayGroup group) return;
            date.Text = group.Date is { } d ? d.ToString("yyyy-MM-dd ddd") : "未安排日期";
            count.Text = $"{group.Count} 项";
        };
        return header;
    }

    private View BuildTaskRow(Action refresh)
    {
        // 整行是一块圆角玻璃卡片：按重要性给不同饱和度的微染色，形成层级区分。
        var card = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(10, 8, 6, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Shadow = UiKit.GlassShadow(IsLight),
        };
        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            MinimumHeightRequest = 54, ColumnSpacing = 6,
        };
        card.Content = row;

        var check = MakeGhostButton("");
        check.WidthRequest = check.HeightRequest = 40;
        check.CornerRadius = 20;
        check.Padding = 0;
        check.FontSize = 18;
        check.Clicked += async (_, _) =>
        {
            if (row.BindingContext is not TaskRowViewModel item) return;
            UiKit.Pulse(check);
            var rowTask = _app.Tasks.Get(item.Id);
            if (rowTask is { Status: ProjectLadder.Core.TaskStatus.Open, RepeatRule: not null })
            {
                if (await CompleteWithRepeatPromptAsync(item.Id)) { _tasksVm.Load(); refresh(); }
                return;
            }
            try
            {
                _tasksVm.ToggleDone(item.Id);
                try { _app.ReminderSync.SyncForTask(item.Id); } catch { }
                refresh();
            }
            catch (PredecessorNotDoneException)
            {
                await DisplayAlert("等待前置", "前置任务尚未完成。", "知道了");
            }
        };
        row.Add(check);

        var details = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        var title = new Label { FontSize = 15, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        var meta = MutedLabel("", false);
        meta.MaxLines = 1;
        meta.LineBreakMode = LineBreakMode.TailTruncation;
        details.Children.Add(title);
        details.Children.Add(meta);
        var edit = new TapGestureRecognizer();
        edit.Tapped += async (_, _) =>
        {
            if (row.BindingContext is TaskRowViewModel item && _app.Tasks.Get(item.Id) is { } task)
                await ShowTaskEditorAsync(task);
        };
        details.GestureRecognizers.Add(edit);
        row.Add(details, 1);

        // 重要性徽章：不同饱和度底色 + 罗马数字，层级一眼可辨。
        var priority = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(7, 3),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold },
        };
        var priorityText = (Label)priority.Content;
        row.Add(priority, 2);
        var more = MakeGhostButton("•••");
        more.BackgroundColor = Colors.Transparent;
        more.WidthRequest = more.HeightRequest = 40;
        more.Padding = 0;
        more.Clicked += async (_, _) =>
        {
            if (row.BindingContext is not TaskRowViewModel item) return;
            var choice = await DisplayActionSheet(item.Title, "取消", "移入回收站", "详情/编辑");
            if (choice == "详情/编辑" && _app.Tasks.Get(item.Id) is { } task)
                await ShowTaskEditorAsync(task);
            else if (choice == "移入回收站" && await DisplayAlert("移入回收站", $"确定删除“{item.Title}”？可在回收站恢复。", "删除", "取消"))
            {
                _tasksVm.MoveToTrash(item.Id);
                try { _app.ReminderSync.OnTaskDeleted(item.Id); } catch { }
                refresh();
            }
        };
        row.Add(more, 3);

        // CollectionView 复用行，事件处理时始终读取当前条目。
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not TaskRowViewModel item) return;
            var imp = item.Task.Importance;
            card.BackgroundColor = item.IsDone ? ThemeColors.Card(IsLight) : ThemeColors.ImportanceSurface(imp, IsLight);
            card.Stroke = ThemeColors.GlassStrokeBrush(IsLight);
            check.Text = item.IsDone ? "✓" : "○";
            check.BackgroundColor = item.IsDone ? ThemeColors.Brand : ThemeColors.Input(IsLight);
            check.TextColor = item.IsDone ? ThemeColors.BrandText : ThemeColors.Muted(IsLight);
            SemanticProperties.SetDescription(check, (item.IsDone ? "取消完成 " : "完成 ") + item.Title);
            SemanticProperties.SetDescription(more, item.Title + "，更多操作");
            title.Text = item.Title;
            title.TextDecorations = item.IsDone ? TextDecorations.Strikethrough : TextDecorations.None;
            title.TextColor = item.IsDone ? ThemeColors.Muted(IsLight) : ThemeColors.Text(IsLight);
            meta.Text = (item.Task.Type == TaskType.Note ? "笔记 · " : "") + $"{item.GroupName} · {item.DueText}";
            priority.BackgroundColor = ThemeColors.ImportanceTint(imp, IsLight);
            priorityText.Text = imp.Roman();
            priorityText.TextColor = ThemeColors.ImportanceColor(imp, IsLight);
            SemanticProperties.SetDescription(priority, item.ImportanceLabel);
        };
        return card;
    }

    private void RenderQuadrantTab()
    {
        // 2×2 田字格：四个象限同屏可见，参考 MS ToDo 的四象限布局结构（不是复制其视觉）。
        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 10,
            RowSpacing = 10,
        };
        int index = 0;
        foreach (var col in _quadrantVm.Quadrants)
        {
            var accent = ThemeColors.ImportanceColor((Importance)(int)col.Quadrant, IsLight);
            var card = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 18, 10);
            var inner = new Grid
            {
                RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                RowSpacing = 6,
            };
            // 标题行：色点 + 象限名 + 计数
            var header = new Grid
            {
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                ColumnSpacing = 6,
            };
            header.Add(new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 },
                WidthRequest = 14, HeightRequest = 14,
                VerticalOptions = LayoutOptions.Center,
                BackgroundColor = accent,
            });
            header.Add(new Label
            {
                Text = col.Title, FontSize = 12, FontAttributes = FontAttributes.Bold,
                TextColor = accent, VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1,
            }, 1);
            header.Add(new Label
            {
                Text = col.Items.Count.ToString(), FontSize = 11,
                TextColor = ThemeColors.Muted(IsLight), VerticalTextAlignment = TextAlignment.Center,
            }, 2);
            inner.Add(header);

            var listStack = new VerticalStackLayout { Spacing = 4 };
            if (col.Items.Count == 0)
            {
                listStack.Children.Add(new Label
                {
                    Text = "暂无任务", FontSize = 11, TextColor = ThemeColors.Muted(IsLight),
                    Margin = new Thickness(0, 12, 0, 0), HorizontalTextAlignment = TextAlignment.Center,
                });
            }
            foreach (var item in col.Items)
            {
                var captured = item;
                // 任务行：复选圈 + 标题 + 日期；点击可完成，长按/菜单可调级
                var rowGrid = new Grid
                {
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
                    ColumnSpacing = 6,
                };
                var check = new Button
                {
                    Text = "○", FontSize = 14, WidthRequest = 30, HeightRequest = 30,
                    MinimumHeightRequest = 30, Padding = 0, CornerRadius = 15,
                    BackgroundColor = Colors.Transparent, TextColor = ThemeColors.Muted(IsLight), BorderWidth = 0,
                };
                check.Clicked += async (_, _) =>
                {
                    UiKit.Pulse(check);
                    await CompleteWithRepeatPromptAsync(captured.Id);
                    _quadrantVm.Load();
                    RebuildContent(QuadrantTab);
                };
                rowGrid.Add(check);
                var textStack = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
                textStack.Children.Add(new Label
                {
                    Text = item.Title, FontSize = 12, TextColor = ThemeColors.Text(IsLight),
                    LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1,
                });
                textStack.Children.Add(new Label
                {
                    Text = item.DueText, FontSize = 10, TextColor = ThemeColors.Muted(IsLight),
                    LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1,
                });
                rowGrid.Add(textStack, 1);
                var rowTap = new TapGestureRecognizer();
                rowTap.Tapped += async (_, _) =>
                {
                    if (_app.Tasks.Get(captured.Id) is { } task)
                        await ShowTaskEditorAsync(task);
                };
                rowGrid.GestureRecognizers.Add(rowTap);
                var menuTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
                menuTap.Tapped += async (_, _) =>
                {
                    var choice = await DisplayActionSheet(captured.Title, "取消", null, "调整重要性", "完成");
                    if (choice == "完成")
                    {
                        await CompleteWithRepeatPromptAsync(captured.Id);
                        _quadrantVm.Load();
                        RebuildContent(QuadrantTab);
                    }
                    else if (choice == "调整重要性")
                    {
                        var pick = await DisplayActionSheet("调整重要性", "取消", null, "I", "II", "III", "IV");
                        if (pick is null or "取消") return;
                        var imp = pick switch { "I" => Importance.I, "II" => Importance.II, "III" => Importance.III, _ => Importance.IV };
                        _quadrantVm.SetImportance(captured.Id, imp);
                        try { _app.ReminderSync.SyncForTask(captured.Id); } catch { }
                        _quadrantVm.Load();
                        RebuildContent(QuadrantTab);
                    }
                };
                rowGrid.GestureRecognizers.Add(menuTap);
                listStack.Children.Add(rowGrid);
            }
            inner.Add(listStack, 0, 1);
            card.Content = inner;
            Grid.SetRow(card, index / 2);
            Grid.SetColumn(card, index % 2);
            grid.Children.Add(card);
            index++;
        }
        _contentArea.Children.Add(grid);
    }
}
