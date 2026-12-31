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
        var filterBar = new HorizontalStackLayout { Spacing = 6 };
        foreach (var f in _tasksVm.Filters)
        {
            var option = f;
            var chip = new Button
            {
                Text = option.Label,
                FontSize = 12,
                CornerRadius = 6,
                Padding = new Thickness(12, 6),
                MinimumHeightRequest = 36,
            };
            StyleChip(chip);
            chip.Clicked += (_, _) =>
            {
                _tasksVm.SelectFilter(option);
                RebuildContent(TaskTab);
            };
            filterBar.Children.Add(chip);
        }

        _contentArea.Children.Add(new ScrollView { Content = filterBar, Orientation = ScrollOrientation.Horizontal });

        _searchEntry.Text = _tasksVm.SearchText;
        _searchEntry.TextChanged += (_, e) => _tasksVm.SearchText = e.NewTextValue ?? string.Empty;
        _searchEntry.Unfocus();
        var searchRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        Grid.SetColumn(_searchEntry, 0);
        var searchBtn = MakeSecondaryButton("筛选");
        Grid.SetColumn(searchBtn, 1);
        searchBtn.Clicked += (_, _) => RebuildContent(TaskTab);
        searchRow.Children.Add(_searchEntry);
        searchRow.Children.Add(searchBtn);
        _contentArea.Children.Add(searchRow);

        var addTaskBtn = MakePrimaryButton("+ 新建任务");
        addTaskBtn.Clicked += async (_, _) => await ShowTaskEditorAsync(null);
        _contentArea.Children.Add(addTaskBtn);

        if (_tasksVm.Tasks.Count == 0)
        {
            _contentArea.Children.Add(MutedLabel("这里还没有任务，点上方“+ 新建任务”开始。", true));
        }

        foreach (var row in _tasksVm.Tasks)
        {
            _contentArea.Children.Add(BuildTaskCard(row));
        }
    }

    private View BuildTaskCard(TaskRowViewModel row)
    {
        var card = CardContainer();
        var layout = new VerticalStackLayout { Spacing = 8 };
        card.Content = layout;

        var line1 = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        var checkBtn = new Button
        {
            Text = row.IsDone ? "✔" : "○",
            BackgroundColor = row.IsDone ? ThemeColors.Brand : ThemeColors.Input(IsLight),
            TextColor = row.IsDone ? ThemeColors.BrandText : ThemeColors.Muted(IsLight),
            CornerRadius = 22,
            WidthRequest = 38,
            HeightRequest = 38,
            MinimumHeightRequest = 38,
            Padding = 0,
            FontSize = 15,
        };
        var id = row.Id;
        checkBtn.Clicked += (_, _) =>
        {
            try
            {
                _tasksVm.ToggleDone(id);
                // 完成或取消完成后，同步提醒表与系统闹钟（完成取消提醒，重新打开且仍在未来则重排）
                _app.ReminderSync.SyncForTask(id);
            }
            catch (PredecessorNotDoneException) { DisplayAlert("等待前置", "前置任务尚未完成。", "知道了"); }
            RebuildContent(_currentTab);
        };
        Grid.SetColumn(checkBtn, 0);

        var titleLabel = new Label
        {
            Text = row.Title,
            FontSize = 15,
            FontAttributes = row.IsDone ? FontAttributes.None : FontAttributes.Bold,
            TextColor = row.IsDone ? ThemeColors.Muted(IsLight) : ThemeColors.Text(IsLight),
            TextDecorations = row.IsDone ? TextDecorations.Strikethrough : TextDecorations.None,
            VerticalTextAlignment = TextAlignment.Center,
        };
        Grid.SetColumn(titleLabel, 1);

        var impLabel = new Label
        {
            Text = row.ImportanceText,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = ImportanceColor(row.Task.Importance),
            VerticalTextAlignment = TextAlignment.Center,
        };
        Grid.SetColumn(impLabel, 2);
        line1.Children.Add(checkBtn);
        line1.Children.Add(titleLabel);
        line1.Children.Add(impLabel);
        layout.Children.Add(line1);

        var meta = MutedLabel($"{row.Task.Importance.Label()} · {row.GroupName} · {row.DueText}", false);
        layout.Children.Add(meta);

        var actions = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.End };
        var editBtn = MakeGhostButton("详情/编辑");
        editBtn.Clicked += async (_, _) => await ShowTaskEditorAsync(_app.Tasks.Get(id));
        var trashBtn = MakeGhostButton("删除");
        trashBtn.Clicked += async (_, _) =>
        {
            bool ok = await DisplayAlert("移入回收站", $"确定删除“{row.Title}”？删除后可在回收站恢复。", "确定", "取消");
            if (ok)
            {
                _tasksVm.MoveToTrash(id);
                _app.ReminderSync.OnTaskDeleted(id);
                LoadAll();
                RebuildContent(TaskTab);
            }
        };
        actions.Children.Add(editBtn);
        actions.Children.Add(trashBtn);
        layout.Children.Add(actions);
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
                TextColor = ThemeColors.Brand,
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
                var lbl = new Label { Text = item.Title, FontSize = 14, VerticalTextAlignment = TextAlignment.Center };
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
                    try
                    {
                        _quadrantVm.Complete(captured.Id);
                        _app.ReminderSync.OnTaskCompleted(captured.Id);
                    }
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
        }
    }
}
