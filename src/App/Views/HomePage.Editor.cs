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
        page.Content = new ScrollView { Content = stack };

        // ---- 标题输入（顶部大输入框，MS ToDo 风格，无外框标签） ----
        var titleEntry = new Entry
        {
            Text = existing?.Title ?? string.Empty,
            Placeholder = "添加任务",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = ThemeColors.Card(IsLight),
            FontSize = 17,
            MinimumHeightRequest = 50,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing,
        };
        var titleCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        titleCard.Content = titleEntry;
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
            var picked = await PickDueDateAsync(dueAt, tz);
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
            var picked = await PickDueDateAsync(dueAt, tz);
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
            var picked = await PickDueDateAsync(remindAt, tz);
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
            var picked = await PickDueDateAsync(remindAt, tz);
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
        var groupEntry = new Entry
        {
            Text = GroupNameOf(existing?.GroupId),
            Placeholder = "分组（留空表示无分组）",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = ThemeColors.Card(IsLight),
            FontSize = 14, MinimumHeightRequest = 46,
        };
        var notesEditor = new Editor
        {
            Text = existing?.Notes ?? string.Empty,
            Placeholder = "备注（可选）",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = ThemeColors.Card(IsLight),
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
        groupCard.Content = groupEntry;
        morePanel.Children.Add(groupCard);
        var notesCard = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 6);
        notesCard.Content = notesEditor;
        morePanel.Children.Add(notesCard);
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

                var groupName = (groupEntry.Text ?? string.Empty).Trim();
                TaskValidator.ThrowIfInvalid(task);
                task.GroupId = null;
                if (!string.IsNullOrEmpty(groupName))
                {
                    var group = _app.Tasks.ListGroups().FirstOrDefault(g => g.Name == groupName) ?? _app.AddGroup(groupName);
                    task.GroupId = group.Id;
                }

                if (isNew) _app.Tasks.Add(task);
                else _app.Tasks.Update(task);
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
}
