using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>任务详情编辑弹窗与样式小工具。</summary>
public partial class HomePage
{
    /// <summary>整页内容入场动画：淡入 + 轻微上移（错开延迟营造层次）。</summary>
    private void RunEntranceAnimation()
    {
        int delay = 0;
        foreach (var child in _contentArea.Children.OfType<VisualElement>())
        {
            UiKit.FadeSlideIn(child, delay);
            delay += 45;
            if (delay > 270) break;
        }
        if (_body.Content is VisualElement body) UiKit.FadeSlideIn(body, 0);
    }

    private async Task ShowTaskEditorAsync(TaskItem? existing)
    {
        bool isNew = existing is null;
        var page = new ContentPage
        {
            Title = isNew ? "新建任务" : "任务详情",
            BackgroundColor = Colors.Transparent,
            Background = ThemeColors.PageBackground(IsLight),
        };

        var stack = new VerticalStackLayout { Padding = new Thickness(16, 10, 16, 24), Spacing = 16 };
        var pageRoot = new Grid();
        pageRoot.Children.Add(new ScrollView
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        });
        page.Content = pageRoot;

        // ---- 标题输入（顶部大输入框，MS ToDo 风格，无外框标签） ----
        var titleEntry = new Entry
        {
            Text = existing?.Title ?? string.Empty,
            Placeholder = "添加任务",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = Colors.Transparent,
            FontSize = 17,
            MinimumHeightRequest = 50,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
        };
        var titleCard = GlassInput(titleEntry, 16, 6, 4);
        stack.Children.Add(titleCard);

        // ---- 重要性选择：四个胶囊分段按钮（替代长 Picker） ----
        stack.Children.Add(SectionLabel("重要性"));
        var imp = existing?.Importance ?? Importance.IV;
        var impRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        var impButtons = new List<(Importance Imp, Button Btn)>();
        foreach (var (value, label) in new[] { (Importance.I, "I"), (Importance.II, "II"), (Importance.III, "III"), (Importance.IV, "IV") })
        {
            var b = new Button
            {
                Text = label, FontSize = 13, CornerRadius = 14, Padding = 0,
                MinimumHeightRequest = 40, BorderWidth = 0,
                BackgroundColor = Colors.Transparent,
                TextColor = ThemeColors.Muted(IsLight),
            };
            var capturedImp = value;
            b.Clicked += (_, _) =>
            {
                foreach (var (btnImp, btn) in impButtons)
                {
                    bool active = btnImp == capturedImp;
                    btn.BackgroundColor = active ? ThemeColors.ImportanceTint(btnImp, IsLight) : Colors.Transparent;
                    btn.TextColor = active ? ThemeColors.ImportanceColor(btnImp, IsLight) : ThemeColors.Muted(IsLight);
                    btn.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
                }
                imp = capturedImp;
                UiKit.Pulse(b);
            };
            impButtons.Add((value, b));
            impRow.Add(b, impButtons.Count - 1);
        }
        foreach (var (btnImp, btn) in impButtons)
        {
            bool active = btnImp == imp;
            btn.BackgroundColor = active ? ThemeColors.ImportanceTint(btnImp, IsLight) : Colors.Transparent;
            btn.TextColor = active ? ThemeColors.ImportanceColor(btnImp, IsLight) : ThemeColors.Muted(IsLight);
            btn.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
        }
        var impCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 18, 6);
        impCard.Content = impRow;
        stack.Children.Add(impCard);

        // ---- 快捷日期 + 日历 ----
        DateTimeOffset? dueAt = existing?.DueAt;
        string tz = existing?.TimeZoneId ?? TimeZoneInfo.Local.Id;
        var dueLabel = new Label
        {
            Text = FormatDateForEntry(dueAt, tz) is { Length: > 0 } s ? s : "添加截止日期",
            FontSize = 14,
            TextColor = dueAt is null ? ThemeColors.Muted(IsLight) : ThemeColors.AccentText(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        };
        var calendarBtn = new Button
        {
            Text = "📅", FontSize = 16, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.AccentText(IsLight), WidthRequest = 48, HeightRequest = 44, Padding = 0,
        };
        calendarBtn.Clicked += async (_, _) =>
        {
            var picked = await PickDueDateAsync(dueAt, tz, pageRoot);
            if (picked is null) return;
            dueAt = picked;
            dueLabel.Text = FormatDateForEntry(dueAt, tz);
            dueLabel.TextColor = ThemeColors.AccentText(IsLight);
            UiKit.Fade(dueLabel, 1, 120);
        };
        var clearDue = new Button
        {
            Text = "✕", FontSize = 13, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.Muted(IsLight), WidthRequest = 40, HeightRequest = 44, Padding = 0,
        };
        clearDue.Clicked += (_, _) =>
        {
            dueAt = null;
            dueLabel.Text = "添加截止日期";
            dueLabel.TextColor = ThemeColors.Muted(IsLight);
        };
        var dueRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 2,
        };
        var dueTap = new TapGestureRecognizer();
        dueTap.Tapped += async (_, _) =>
        {
            var picked = await PickDueDateAsync(dueAt, tz, pageRoot);
            if (picked is null) return;
            dueAt = picked;
            dueLabel.Text = FormatDateForEntry(dueAt, tz);
            dueLabel.TextColor = ThemeColors.AccentText(IsLight);
        };
        dueLabel.GestureRecognizers.Add(dueTap);
        dueRow.Add(dueLabel);
        dueRow.Add(calendarBtn, 1);
        dueRow.Add(clearDue, 2);
        var dueCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        dueCard.Content = dueRow;
        stack.Children.Add(dueCard);

        // ---- 提醒 + 计划开始（保持能力但收纳为较紧凑的两行） ----
        var remindAt = existing?.RemindAt;
        var remindLabel = new Label
        {
            Text = FormatDateForEntry(remindAt, tz) is { Length: > 0 } rs ? rs : "不提醒",
            FontSize = 14,
            TextColor = remindAt is null ? ThemeColors.Muted(IsLight) : ThemeColors.AccentText(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        };
        var remindBtn = new Button
        {
            Text = "⏰", FontSize = 16, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.AccentText(IsLight), WidthRequest = 48, HeightRequest = 44, Padding = 0,
        };
        remindBtn.Clicked += async (_, _) =>
        {
            var picked = await PickDueDateAsync(remindAt, tz, pageRoot);
            if (picked is null) return;
            remindAt = picked;
            remindLabel.Text = FormatDateForEntry(remindAt, tz);
            remindLabel.TextColor = ThemeColors.AccentText(IsLight);
        };
        var remindClear = new Button
        {
            Text = "✕", FontSize = 13, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.Muted(IsLight), WidthRequest = 40, HeightRequest = 44, Padding = 0,
        };
        remindClear.Clicked += (_, _) =>
        {
            remindAt = null;
            remindLabel.Text = "不提醒";
            remindLabel.TextColor = ThemeColors.Muted(IsLight);
        };
        var remindRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 2,
        };
        var remindTap = new TapGestureRecognizer();
        remindTap.Tapped += async (_, _) =>
        {
            var picked = await PickDueDateAsync(remindAt, tz, pageRoot);
            if (picked is null) return;
            remindAt = picked;
            remindLabel.Text = FormatDateForEntry(remindAt, tz);
            remindLabel.TextColor = ThemeColors.AccentText(IsLight);
        };
        remindLabel.GestureRecognizers.Add(remindTap);
        remindRow.Add(remindLabel);
        remindRow.Add(remindBtn, 1);
        remindRow.Add(remindClear, 2);
        var remindCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        remindCard.Content = remindRow;
        stack.Children.Add(remindCard);

        // ---- 类型/分组/笔记：折叠在“更多”里，默认简化 ----
        var typeIsNote = existing?.Type == TaskType.Note;
        var selectedGroupId = existing?.GroupId;
        Group? selectedGroup = selectedGroupId is null ? null
            : _app.Tasks.ListGroups().FirstOrDefault(g => g.Id == selectedGroupId);
        var groupLabel = new Label
        {
            Text = selectedGroup?.Name ?? "无分组",
            FontSize = 14,
            TextColor = selectedGroup is null ? ThemeColors.Muted(IsLight) : ThemeColors.Text(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        };
        var groupPickerBtn = new Button
        {
            Text = "选择分组 ▾", FontSize = 13, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.AccentText(IsLight), HeightRequest = 44, Padding = new Thickness(8, 0),
        };
        var groupRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 6,
        };
        groupRow.Add(groupLabel);
        groupRow.Add(groupPickerBtn, 1);
        groupPickerBtn.Clicked += async (_, _) =>
        {
            UiKit.Pulse(groupPickerBtn);
            var groups = _app.Tasks.ListGroups();
            const string newGroupOption = "＋ 新建分组…";
            const string noneOption = "无分组";
            var options = new List<string> { noneOption, newGroupOption };
            options.AddRange(groups.Select(g => g.Name));
            var choice = await page.DisplayActionSheet("选择分组", "取消", null, options.ToArray());
            if (choice is null or "取消") return;
            if (choice == newGroupOption)
            {
                var name = await page.DisplayPromptAsync("新建分组", "输入分组名称", "创建", "取消", "工作 / 生活…");
                if (string.IsNullOrWhiteSpace(name)) return;
                try
                {
                    var created = _app.AddGroup(name.Trim());
                    selectedGroup = created; selectedGroupId = created.Id;
                    groupLabel.Text = created.Name;
                    groupLabel.TextColor = ThemeColors.Text(IsLight);
                }
                catch (Exception ex) { await page.DisplayAlert("无法创建分组", ex.Message, "知道了"); }
                return;
            }
            if (choice == noneOption) { selectedGroup = null; selectedGroupId = null; groupLabel.Text = "无分组"; groupLabel.TextColor = ThemeColors.Muted(IsLight); return; }
            var chosen = _app.Tasks.ListGroups().FirstOrDefault(g => g.Name == choice);
            if (chosen is not null)
            {
                selectedGroup = chosen; selectedGroupId = chosen.Id;
                groupLabel.Text = chosen.Name;
                groupLabel.TextColor = ThemeColors.Text(IsLight);
            }
        };
        var notesEditor = new Editor
        {
            Text = existing?.Notes ?? string.Empty,
            Placeholder = "备注（可选）",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = Colors.Transparent,
            HeightRequest = 100, FontSize = 14,
        };
        var morePanel = new VerticalStackLayout { Spacing = 10, IsVisible = false };
        var typeRow = new HorizontalStackLayout { Spacing = 8 };
        var todoBtn2 = MakeSegmentButton("待办", !typeIsNote, () => { typeIsNote = false; });
        var noteBtn2 = MakeSegmentButton("笔记", typeIsNote, () => { typeIsNote = true; });
        todoBtn2.Clicked += (_, _) =>
        {
            typeIsNote = false;
            UpdateSegments();
        };
        noteBtn2.Clicked += (_, _) =>
        {
            typeIsNote = true;
            UpdateSegments();
        };
        void UpdateSegments()
        {
            todoBtn2.BackgroundColor = !typeIsNote ? ThemeColors.Selected(IsLight) : Colors.Transparent;
            todoBtn2.TextColor = !typeIsNote ? ThemeColors.AccentText(IsLight) : ThemeColors.Text(IsLight);
            todoBtn2.FontAttributes = !typeIsNote ? FontAttributes.Bold : FontAttributes.None;
            noteBtn2.BackgroundColor = typeIsNote ? ThemeColors.Selected(IsLight) : Colors.Transparent;
            noteBtn2.TextColor = typeIsNote ? ThemeColors.AccentText(IsLight) : ThemeColors.Text(IsLight);
            noteBtn2.FontAttributes = typeIsNote ? FontAttributes.Bold : FontAttributes.None;
        }
        UpdateSegments();
        typeRow.Children.Add(todoBtn2);
        typeRow.Children.Add(noteBtn2);
        var typeCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 18, 6);
        typeCard.Content = typeRow;
        morePanel.Children.Add(typeCard);
        var groupCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        groupCard.Content = groupRow;
        morePanel.Children.Add(groupCard);
        var notesCard = GlassInput(notesEditor, 16, 4, 6);
        morePanel.Children.Add(notesCard);

        // ---- 重复设置（阶段 2）：频率 + 每周多选星期/每月几号/每年几月 ----
        var repeatRule = existing?.RepeatRule;
        var repeatLabel = new Label
        {
            Text = RepeatSummary(repeatRule),
            FontSize = 14,
            TextColor = repeatRule is null ? ThemeColors.Muted(IsLight) : ThemeColors.Text(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        };
        var repeatBtn = new Button
        {
            Text = "设置重复 ▾", FontSize = 13, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.AccentText(IsLight), HeightRequest = 44, Padding = new Thickness(8, 0),
        };
        var repeatRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 6,
        };
        repeatRow.Add(repeatLabel);
        repeatRow.Add(repeatBtn, 1);
        repeatBtn.Clicked += async (_, _) =>
        {
            UiKit.Pulse(repeatBtn);
            var choice = await page.DisplayActionSheet("重复", "取消", "清除重复",
                "每天", "每周", "每月", "每年");
            if (choice is null or "取消") return;
            if (choice == "清除重复")
            {
                repeatRule = null;
                repeatLabel.Text = RepeatSummary(null);
                repeatLabel.TextColor = ThemeColors.Muted(IsLight);
                return;
            }
            switch (choice)
            {
                case "每天":
                    repeatRule = new RepeatRule { Frequency = RepeatFrequency.Daily };
                    break;
                case "每周":
                {
                    var days = await PickWeekDaysAsync(page, repeatRule?.DaysOfWeek);
                    if (days is null) return;
                    repeatRule = new RepeatRule { Frequency = RepeatFrequency.Weekly, DaysOfWeek = days };
                    break;
                }
                case "每月":
                {
                    var day = await page.DisplayPromptAsync("每月几号", "输入 1-31 的数字（留空=按到期日）", "确定", "取消", "1-31");
                    if (day is null) return;
                    int? dom = int.TryParse(day.Trim(), out var d) && d >= 1 && d <= 31 ? d : null;
                    repeatRule = new RepeatRule { Frequency = RepeatFrequency.Monthly, DayOfMonth = dom };
                    break;
                }
                case "每年":
                {
                    var month = await page.DisplayPromptAsync("每年几月", "输入 1-12（留空=按到期月）", "下一步", "取消", "1-12");
                    if (month is null) return;
                    int? mon = int.TryParse(month.Trim(), out var m) && m >= 1 && m <= 12 ? m : null;
                    var day = await page.DisplayPromptAsync("每年几号", "输入 1-31（留空=按到期日）", "确定", "取消", "1-31");
                    if (day is null) return;
                    int? dom = int.TryParse(day.Trim(), out var d) && d >= 1 && d <= 31 ? d : null;
                    repeatRule = new RepeatRule { Frequency = RepeatFrequency.Yearly, Month = mon, DayOfMonth = dom };
                    break;
                }
            }
            repeatLabel.Text = RepeatSummary(repeatRule);
            repeatLabel.TextColor = ThemeColors.Text(IsLight);
        };
        var repeatCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        repeatCard.Content = repeatRow;
        morePanel.Children.Add(repeatCard);
        stack.Children.Add(morePanel);

        var moreToggle = MakeGhostButton("更多选项 ▾");
        moreToggle.Clicked += (_, _) =>
        {
            morePanel.IsVisible = !morePanel.IsVisible;
            moreToggle.Text = morePanel.IsVisible ? "收起选项 ▴" : "更多选项 ▾";
            if (morePanel.IsVisible) UiKit.FadeSlideIn(morePanel, 0);
        };
        stack.Children.Add(moreToggle);

        // ---- 保存按钮（底部主操作） ----
        var saveBtn = MakePrimaryButton("保存");
        saveBtn.HeightRequest = 52;
        saveBtn.CornerRadius = 26;
        saveBtn.FontSize = 16;
        saveBtn.Clicked += async (_, _) =>
        {
            if (!saveBtn.IsEnabled) return;
            saveBtn.IsEnabled = false;
            UiKit.Pulse(saveBtn);
            try
            {
                var task = existing ?? new TaskItem { TimeZoneId = TimeZoneInfo.Local.Id };
                task.Title = titleEntry.Text ?? string.Empty;
                task.Type = typeIsNote ? TaskType.Note : TaskType.Todo;
                task.Notes = notesEditor.Text ?? string.Empty;
                task.Importance = imp;
                task.StartAt = existing?.StartAt;
                task.DueAt = dueAt;
                task.RemindAt = remindAt;

                task.RepeatRule = repeatRule;
                TaskValidator.ThrowIfInvalid(task);
                task.GroupId = selectedGroupId;

                if (isNew) _app.Tasks.Add(task);
                else _app.Tasks.Update(task);
                try { _app.ReminderSync.SyncForTask(task.Id); } catch { }
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                saveBtn.IsEnabled = true;
                await page.DisplayAlert("无法保存", ex.Message, "修改后再试");
            }
        };
        stack.Children.Add(saveBtn);

        // 入场动画
        UiKit.FadeSlideIn(titleCard, 0);
        UiKit.FadeSlideIn(impCard, 60);
        UiKit.FadeSlideIn(dueCard, 110);

        await Navigation.PushAsync(page);
    }

    private Label SectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        TextColor = ThemeColors.Muted(IsLight),
    };

    private Button MakeSegmentButton(string text, bool active, Action? onClick = null)
    {
        var b = new Button
        {
            Text = text, FontSize = 13, CornerRadius = 14, Padding = new Thickness(18, 6),
            MinimumHeightRequest = 40, BorderWidth = 0,
            BackgroundColor = active ? ThemeColors.Selected(IsLight) : Colors.Transparent,
            TextColor = active ? ThemeColors.AccentText(IsLight) : ThemeColors.Text(IsLight),
            FontAttributes = active ? FontAttributes.Bold : FontAttributes.None,
        };
        return b;
    }

    private static string RepeatSummary(RepeatRule? rule)
    {
        if (rule is null) return "不重复";
        return rule.Frequency switch
        {
            RepeatFrequency.Daily => rule.Interval > 1 ? $"每 {rule.Interval} 天" : "每天",
            RepeatFrequency.Weekly => "每周 " + (rule.DaysOfWeek is { Count: > 0 }
                ? string.Join("、", rule.DaysOfWeek.Select(d => d switch
                {
                    DayOfWeek.Monday => "一", DayOfWeek.Tuesday => "二", DayOfWeek.Wednesday => "三",
                    DayOfWeek.Thursday => "四", DayOfWeek.Friday => "五", DayOfWeek.Saturday => "六", _ => "日"
                }))
                : "（未选）"),
            RepeatFrequency.Monthly => $"每月 {rule.DayOfMonth?.ToString() ?? "按到期日"} 号",
            RepeatFrequency.Yearly => $"每年 {(rule.Month?.ToString() ?? "按到期月")} 月 {rule.DayOfMonth?.ToString() ?? "按到期日"} 号",
            _ => "不重复",
        };
    }

    private static async Task<IReadOnlyList<DayOfWeek>?> PickWeekDaysAsync(Page page, IReadOnlyList<DayOfWeek>? existing)
    {
        var options = new[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        var choice = await page.DisplayActionSheet("选择重复星期（可多选，用逗号分隔）", "取消", null, options);
        if (choice is null or "取消") return existing;
        // 单选后继续追加，直到用户选“完成”
        var selected = new List<DayOfWeek>();
        void AddFromChoice(string? c)
        {
            if (c is null) return;
            var dow = c switch
            {
                "周一" => DayOfWeek.Monday, "周二" => DayOfWeek.Tuesday, "周三" => DayOfWeek.Wednesday,
                "周四" => DayOfWeek.Thursday, "周五" => DayOfWeek.Friday, "周六" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday
            };
            if (!selected.Contains(dow)) selected.Add(dow);
        }
        AddFromChoice(choice);
        while (true)
        {
            var more = await page.DisplayActionSheet("继续添加星期？", "完成", null, options.Where(o => !selected.Any(d => o == DayName(d))).ToArray());
            if (more is null or "完成" or "取消") break;
            AddFromChoice(more);
        }
        return selected.Count == 0 ? existing : selected;
    }

    private static string DayName(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "周一", DayOfWeek.Tuesday => "周二", DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四", DayOfWeek.Friday => "周五", DayOfWeek.Saturday => "周六", _ => "周日"
    };
}
