using Microsoft.Maui.Controls;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>主页主体区域渲染：任务列表、四象限、收集箱整理列表、回收站与设置。</summary>
public partial class HomePage
{
    private void RebuildContent(string tab)
    {
        _contentArea.Clear();
        if (tab != TaskTab)
        {
            _body.Content = _scroll;
            // 各页共用同一个 ScrollView：切页时回到顶部，避免沿用上一页滚动位置让设置页看起来空白。
            _scroll.ScrollToAsync(0, 0, false);
        }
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
        var filterRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 6,
        };
        filterRow.Add(new ScrollView
        {
            Content = filters, Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        });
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
            try
            {
                _tasksVm.ToggleDone(item.Id);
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
        foreach (var col in _quadrantVm.Quadrants)
        {
            var card = CardContainer();
            var stack = new VerticalStackLayout { Spacing = 8 };
            card.Content = stack;
            stack.Children.Add(new Label
            {
                Text = $"{col.Title}  ({col.Items.Count})",
                FontAttributes = FontAttributes.Bold,
                FontSize = 15,
                TextColor = ThemeColors.AccentText(IsLight),
            });
            if (col.Items.Count == 0)
            {
                stack.Children.Add(MutedLabel("暂无任务", false));
            }

            foreach (var item in col.Items)
            {
                var rowGrid = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
                    ColumnSpacing = 6,
                };
                var lbl = new Label { Text = item.Title, TextColor = ThemeColors.Text(IsLight), FontSize = 14, VerticalTextAlignment = TextAlignment.Center };
                Grid.SetColumn(lbl, 0);
                var moveBtn = MakeGhostButton("调级");
                var captured = item;
                moveBtn.Clicked += async (_, _) =>
                {
                    var choice = await DisplayActionSheet("调整重要性", "取消", null, "I", "II", "III", "IV");
                    if (choice is null or "取消") return;
                    var imp = choice switch { "I" => Importance.I, "II" => Importance.II, "III" => Importance.III, _ => Importance.IV };
                    _quadrantVm.SetImportance(captured.Id, imp);
                    _quadrantVm.Load();
                    RebuildContent(QuadrantTab);
                };
                Grid.SetColumn(moveBtn, 1);
                var doneBtn = MakeGhostButton("完成");
                doneBtn.Clicked += (_, _) =>
                {
                    try { _quadrantVm.Complete(captured.Id); }
                    catch (PredecessorNotDoneException) { DisplayAlert("等待前置", "前置任务尚未完成。", "知道了"); }
                    _quadrantVm.Load();
                    RebuildContent(QuadrantTab);
                };
                Grid.SetColumn(doneBtn, 2);
                rowGrid.Children.Add(lbl);
                rowGrid.Children.Add(moveBtn);
                rowGrid.Children.Add(doneBtn);
                stack.Children.Add(rowGrid);
            }

            _contentArea.Children.Add(card);
            UiKit.FadeSlideIn(card, 0);
        }
    }
}
