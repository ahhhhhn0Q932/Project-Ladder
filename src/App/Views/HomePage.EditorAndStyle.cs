using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>任务详情编辑弹窗与样式小工具。</summary>
public partial class HomePage
{
    private async Task ShowTaskEditorAsync(TaskItem? existing)
    {
        bool isNew = existing is null;
        var page = new ContentPage { Title = isNew ? "新建任务" : "任务详情", BackgroundColor = ThemeColors.Page(IsLight) };
        var stack = new VerticalStackLayout { Padding = 16, Spacing = 10 };
        page.Content = new ScrollView { Content = stack };

        var titleEntry = MakeLabeledEntry("标题", existing?.Title ?? string.Empty, "请输入任务标题");
        var notesEditor = MakeLabeledEditor("纯文本笔记", existing?.Notes ?? string.Empty, "补充细节、上下文、想法…");
        var groupEntry = MakeLabeledEntry("分组名（留空表示无分组）", GroupNameOf(existing?.GroupId), "工作 / 生活…");

        stack.Children.Add(titleEntry.Item1);
        stack.Children.Add(titleEntry.Item2);
        stack.Children.Add(MutedLabel("类型", true));
        var typePicker = new Picker { Title = "选择类型", ItemsSource = new List<string> { "待办", "笔记" }, TextColor = ThemeColors.Text(IsLight), SelectedIndex = existing?.Type == TaskType.Note ? 1 : 0, BackgroundColor = ThemeColors.Input(IsLight) };
        stack.Children.Add(typePicker);

        stack.Children.Add(MutedLabel("重要性（四象限位置）", true));
        var impPicker = new Picker
        {
            Title = "选择重要性",
            ItemsSource = new List<string> { "I 紧急且重要", "II 重要不紧急", "III 紧急不重要", "IV 不紧急不重要" },
            TextColor = ThemeColors.Text(IsLight),
            SelectedIndex = (int)(existing?.Importance ?? Importance.IV) - 1,
            BackgroundColor = ThemeColors.Input(IsLight),
        };
        stack.Children.Add(impPicker);

        var dueEntry = MakeLabeledEntry("截止时间（本地时间，可留空）", FormatDateForEntry(existing?.DueAt, existing?.TimeZoneId), "2026-12-28 18:00");
        var remindEntry = MakeLabeledEntry("提醒时间（当前仅记录，不保证系统通知）", FormatDateForEntry(existing?.RemindAt, existing?.TimeZoneId), "2026-12-28 17:30");
        var startEntry = MakeLabeledEntry("计划开始时间（可留空）", FormatDateForEntry(existing?.StartAt, existing?.TimeZoneId), "2026-12-28 14:00");
        stack.Children.Add(dueEntry.Item1); stack.Children.Add(dueEntry.Item2);
        stack.Children.Add(remindEntry.Item1); stack.Children.Add(remindEntry.Item2);
        stack.Children.Add(startEntry.Item1); stack.Children.Add(startEntry.Item2);

        stack.Children.Add(notesEditor.Item1); stack.Children.Add(notesEditor.Item2);
        stack.Children.Add(groupEntry.Item1); stack.Children.Add(groupEntry.Item2);

        var saveBtn = MakePrimaryButton("保存");
        saveBtn.Clicked += async (_, _) =>
        {
            if (!saveBtn.IsEnabled) return;
            saveBtn.IsEnabled = false;
            try
            {
                var task = existing ?? new TaskItem { TimeZoneId = TimeZoneInfo.Local.Id };
                task.Title = titleEntry.Item2.Text ?? string.Empty;
                task.Type = typePicker.SelectedIndex == 1 ? TaskType.Note : TaskType.Todo;
                task.Notes = notesEditor.Item2.Text ?? string.Empty;
                task.Importance = (Importance)Math.Max(1, impPicker.SelectedIndex + 1);
                var tz = task.TimeZoneId;
                task.StartAt = ParseDateOrNull(startEntry.Item2.Text, tz);
                task.DueAt = ParseDateOrNull(dueEntry.Item2.Text, tz);
                task.RemindAt = ParseDateOrNull(remindEntry.Item2.Text, tz);

                var groupName = (groupEntry.Item2.Text ?? string.Empty).Trim();
                // 先校验任务，避免标题或日期无效时留下空分组。
                TaskValidator.ThrowIfInvalid(task);
                task.GroupId = null;
                if (!string.IsNullOrEmpty(groupName))
                {
                    var group = _app.Tasks.ListGroups().FirstOrDefault(g => g.Name == groupName) ?? _app.AddGroup(groupName);
                    task.GroupId = group.Id;
                }

                if (isNew) _app.Tasks.Add(task);
                else _app.Tasks.Update(task);
                try { _app.ReminderSync.SyncForTask(task.Id); }
                catch (Exception rex)
                {
                    await page.DisplayAlert("提醒未开启", rex.Message, "知道了");
                }
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                saveBtn.IsEnabled = true;
                await page.DisplayAlert("无法保存", ex.Message, "修改后再试");
            }
        };
        stack.Children.Add(saveBtn);
        await Navigation.PushAsync(page);
    }

    private string GroupNameOf(string? groupId)
        => groupId is null ? string.Empty : _app.Tasks.ListGroups().FirstOrDefault(g => g.Id == groupId)?.Name ?? string.Empty;

    private static string FormatDateForEntry(DateTimeOffset? value, string? tz)
        => value is null ? string.Empty : TimeUtil.InZone(value.Value, tz ?? TimeZoneInfo.Local.Id).ToString("yyyy-MM-dd HH:mm");

    private static DateTimeOffset? ParseDateOrNull(string? text, string tz)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!DateTime.TryParse(text.Trim(), out var dt))
            throw new ValidationException(new[] { $"日期时间格式不对：{text}（例：2026-12-28 18:00）" });
        var zone = TimeUtil.ResolveZone(tz);
        return new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), zone.GetUtcOffset(dt));
    }

    private Border CardContainer() => new()
    {
        BackgroundColor = ThemeColors.Card(IsLight),
        Stroke = ThemeColors.Border(IsLight),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        StrokeThickness = 1,
        Padding = new Thickness(16),
    };

    private Button MakePrimaryButton(string text) => new()
    {
        Text = text,
        BackgroundColor = ThemeColors.Brand,
        TextColor = ThemeColors.BrandText,
        CornerRadius = 8,
        Padding = new Thickness(14, 8),
        MinimumHeightRequest = 42,
        FontAttributes = FontAttributes.Bold,
        FontSize = 14,
    };

    private Button MakeGhostButton(string text) => new()
    {
        Text = text,
        BackgroundColor = ThemeColors.Input(IsLight),
        TextColor = ThemeColors.Text(IsLight),
        CornerRadius = 8,
        Padding = new Thickness(12, 6),
        MinimumHeightRequest = 36,
        FontSize = 12,
    };

    private Label MutedLabel(string text, bool large) => new()
    {
        Text = text,
        FontSize = large ? 14 : 12,
        TextColor = ThemeColors.Muted(IsLight),
    };

    private (Label Label, Entry Entry) MakeLabeledEntry(string label, string value, string placeholder)
    {
        var l = new Label { Text = label, FontSize = 13, TextColor = ThemeColors.Muted(IsLight) };
        var e = new Entry { Text = value, Placeholder = placeholder, BackgroundColor = ThemeColors.Input(IsLight), TextColor = ThemeColors.Text(IsLight) };
        return (l, e);
    }

    private (Label Label, Editor Editor) MakeLabeledEditor(string label, string value, string placeholder)
    {
        var l = new Label { Text = label, FontSize = 13, TextColor = ThemeColors.Muted(IsLight) };
        var e = new Editor { Text = value, Placeholder = placeholder, HeightRequest = 110, BackgroundColor = ThemeColors.Input(IsLight), TextColor = ThemeColors.Text(IsLight) };
        return (l, e);
    }

    private Color ImportanceColor(Importance imp) => imp switch
    {
        Importance.I => Color.FromArgb(IsLight ? "#C72525" : "#F87171"),
        Importance.II => Color.FromArgb(IsLight ? "#A34B09" : "#F7B955"),
        Importance.III => Color.FromArgb(IsLight ? "#1D6FB8" : "#5AB0F0"),
        _ => ThemeColors.Muted(IsLight),
    };

    private static View Pad(View v)
    {
        v.Margin = new Thickness(0, 0, 8, 4);
        return v;
    }
}
