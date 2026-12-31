using Microsoft.Maui.Controls;
using Microsoft.Maui.Layouts;
using ProjectLadder.Data;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>收集箱整理页、回收站页、设置页与顶栏收集抽屉。</summary>
public partial class HomePage
{
    private void RenderInboxTab()
    {
        var bar = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        var addBtn = MakePrimaryButton("📥 快速收集");
        addBtn.Clicked += async (_, _) => await OpenInboxDrawerAsync();
        Grid.SetColumn(addBtn, 0);
        var countLbl = new Label
        {
            Text = $"未整理 {_inboxVm.RemainingCount} 条",
            FontSize = 13,
            TextColor = ThemeColors.Muted(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        };
        Grid.SetColumn(countLbl, 1);
        bar.Children.Add(addBtn);
        bar.Children.Add(countLbl);
        _contentArea.Children.Add(bar);

        if (_inboxVm.Items.Count == 0)
        {
            _contentArea.Children.Add(MutedLabel("收集箱是空的。想到什么，随手点右上角「📥 收集」丢进来。", true));
            return;
        }

        foreach (var cardVm in _inboxVm.Items)
        {
            var card = CardContainer();
            var stack = new VerticalStackLayout { Spacing = 8 };
            card.Content = stack;
            stack.Children.Add(new Label { Text = cardVm.Title, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = ThemeColors.Text(IsLight) });
            if (!string.Equals(cardVm.Notes, cardVm.Title, StringComparison.Ordinal))
            {
                stack.Children.Add(MutedLabel(cardVm.Notes, false));
            }

            stack.Children.Add(MutedLabel($"收集于 {cardVm.TimeText}", false));
            var actions = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
            var id = cardVm.Id;
            var todoBtn = MakePrimaryButton("转待办");
            todoBtn.Clicked += (_, _) =>
            {
                try
                {
                    _app.Inbox.ToTodo(id);
                    _app.ReminderSync.SyncForTask(id);
                    FeedbackToast("已转为正式待办");
                }
                catch (Exception ex) { FeedbackToast(ex.Message); }
                RefreshAll();
            };
            var keepBtn = MakeGhostButton("留作笔记");
            keepBtn.Clicked += (_, _) =>
            {
                _app.Inbox.KeepAsNote(id);
                _app.ReminderSync.SyncForTask(id);
                RefreshAll();
            };
            var rmBtn = MakeGhostButton("丢弃");
            rmBtn.Clicked += (_, _) =>
            {
                _app.Tasks.MoveToTrash(id);
                _app.ReminderSync.OnTaskDeleted(id);
                RefreshAll();
            };
            actions.Children.Add(Pad(todoBtn));
            actions.Children.Add(Pad(keepBtn));
            actions.Children.Add(Pad(rmBtn));
            stack.Children.Add(actions);
            _contentArea.Children.Add(card);
        }
    }

    private void RenderTrashTab()
    {
        _contentArea.Children.Add(MutedLabel("回收站保留 30 天；恢复后回到未完成列表，永久删除不可恢复。", true));
        foreach (var item in _trashVm.Items)
        {
            var card = CardContainer();
            var stack = new VerticalStackLayout { Spacing = 8 };
            card.Content = stack;
            stack.Children.Add(new Label { Text = item.Title, FontSize = 15, TextColor = ThemeColors.Text(IsLight) });
            var row = new HorizontalStackLayout { Spacing = 8 };
            var id = item.Id;
            var restoreBtn = MakePrimaryButton("恢复");
            restoreBtn.Clicked += (_, _) => { _trashVm.Restore(id); _app.ReminderSync.OnTaskRestoredOrReopened(id); RefreshAll(); };
            var purgeBtn = MakeGhostButton("永久删除");
            purgeBtn.Clicked += async (_, _) =>
            {
                bool yes = await DisplayAlert("确认永久删除", $"“{item.Title}”将彻底删除且无法恢复，确定？", "永久删除", "取消");
                if (yes)
                {
                    _app.ReminderSync.OnTaskDeleted(id); _trashVm.Purge(id);
                    RefreshAll();
                }
            };
            row.Children.Add(restoreBtn);
            row.Children.Add(purgeBtn);
            stack.Children.Add(row);
            _contentArea.Children.Add(card);
        }

        if (_trashVm.IsEmpty)
        {
            _contentArea.Children.Add(MutedLabel("回收站是空的。", false));
        }
    }

    private void RenderSettingsTab()
    {
        var card = CardContainer();
        var stack = new VerticalStackLayout { Spacing = 12 };
        card.Content = stack;

        var themeBtn = MakePrimaryButton(IsLight ? "切换为深色（Supabase 风）" : "切换为浅色模式");
        themeBtn.Clicked += (_, _) =>
        {
            var target = IsLight ? AppTheme.Dark : AppTheme.Light;
            Application.Current!.UserAppTheme = target;
            _isLight = target == AppTheme.Light;
            ApplyThemeColors();
            RebuildContent(SettingsTab);
        };
        stack.Children.Add(themeBtn);

        var exportBtn = MakeGhostButton("导出可读 JSON 备份");
        exportBtn.Clicked += async (_, _) =>
        {
            try
            {
                var path = Path.Combine(FileSystem.Current.AppDataDirectory, "exports", $"ladder-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                _app.Backups.ExportJson(path);
                await DisplayAlert("导出成功", $"已导出到：\n{path}", "好的");
            }
            catch (Exception ex)
            {
                await DisplayAlert("导出失败", ex.Message, "知道了");
            }
        };
        stack.Children.Add(exportBtn);

        var importBtn = MakeGhostButton("从 JSON 导入（合并模式）");
        importBtn.Clicked += async (_, _) =>
        {
            try
            {
                var picked = await Microsoft.Maui.Storage.FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "选择导出的 JSON 文件" });
                if (picked is null) return;
                var json = await File.ReadAllTextAsync(picked.FullPath);
                var data = ProjectLadder.Data.JsonTransfer.Parse(json);
                var preflight = _app.Backups.Preflight(data, ImportMode.Merge);
                if (!preflight.IsValid)
                {
                    await DisplayAlert("导入预检未通过", string.Join("\n", preflight.Errors.Take(8)), "知道了");
                    return;
                }

                var r = _app.Backups.Import(data, ImportMode.Merge, Path.Combine(FileSystem.Current.AppDataDirectory, "backups"));
                await DisplayAlert("导入完成", $"写入任务 {r.TasksImported} 条，跳过 {r.TasksSkipped} 条（本地较新）。", "好的");
                RefreshAll();
            }
            catch (Exception ex)
            {
                await DisplayAlert("导入失败", ex.Message, "知道了");
            }
        };
        stack.Children.Add(importBtn);
        _contentArea.Children.Add(card);
        _contentArea.Children.Add(MutedLabel("Project-Ladder 0.1.0 · 阶段 1 MVP（本地可靠优先）", false));
    }

    private async Task OpenInboxDrawerAsync()
    {
        _inboxVm.OpenDrawer();
        var overlay = new Grid
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.55),
            VerticalOptions = LayoutOptions.FillAndExpand,
            HorizontalOptions = LayoutOptions.FillAndExpand,
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => { _inboxVm.CloseDrawer(); CloseOverlay(overlay); };
        overlay.GestureRecognizers.Add(tap);

        var drawer = CardContainer();
        drawer.VerticalOptions = LayoutOptions.End;
        drawer.Padding = new Thickness(20, 20, 20, 28);
        var inner = new VerticalStackLayout { Spacing = 12 };
        drawer.Content = inner;
        inner.Children.Add(new Label { Text = "随手收集点子", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = ThemeColors.Text(IsLight) });
        inner.Children.Add(MutedLabel("写完点“存进收集箱”，输入框会清空但不会关闭，可以连续写。", false));

        var input = new Entry
        {
            Placeholder = "脑子里冒出了什么？（多行会自动拆条）",
            Text = _inboxVm.InputText,
            BackgroundColor = ThemeColors.Input(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            ReturnType = ReturnType.Send,
        };
        input.TextChanged += (_, e) => _inboxVm.InputText = e.NewTextValue ?? string.Empty;
        inner.Children.Add(input);

        _inboxFeedbackLabel = MutedLabel("", false);
        inner.Children.Add(_inboxFeedbackLabel);

        var row = new HorizontalStackLayout { Spacing = 10 };
        var saveBtn = MakePrimaryButton("存进收集箱");
        saveBtn.Clicked += (_, _) =>
        {
            _inboxVm.InputText = input.Text ?? string.Empty;
            var ok = _inboxVm.CaptureCurrentInput();
            if (ok)
            {
                input.Text = string.Empty;
                LoadAll();
            }

            _inboxFeedbackLabel.Text = _inboxVm.Feedback;
        };
        var closeBtn = MakeGhostButton("完成");
        closeBtn.Clicked += (_, _) =>
        {
            _inboxVm.CloseDrawer();
            RefreshAll();
            CloseOverlay(overlay);
        };
        input.Completed += (_, _) =>
        {
            _inboxVm.InputText = input.Text ?? string.Empty;
            if (_inboxVm.CaptureCurrentInput())
            {
                input.Text = string.Empty;
                LoadAll();
            }
            if (_inboxFeedbackLabel is not null) _inboxFeedbackLabel.Text = _inboxVm.Feedback;
        };
        row.Children.Add(saveBtn);
        row.Children.Add(closeBtn);
        inner.Children.Add(row);

        // 弹出层放进当前 Page 的容器最上层
        if (Content is Grid mainGrid)
        {
            mainGrid.Children.Add(overlay);
        }
        else if (Content is Layout layout)
        {
            var wrapper = new Grid();
            foreach (var child in layout.Children.ToList()) wrapper.Children.Add(child);
            wrapper.Children.Add(overlay);
            Content = wrapper;
        }

        input.Focus();
    }

    private void CloseOverlay(View overlay)
    {
        if (overlay.Parent is Layout parent)
        {
            parent.Children.Remove(overlay);
        }

        _inboxFeedbackLabel = null;
    }

    private void RefreshAll()
    {
        LoadAll();
        RebuildContent(_currentTab);
    }

    private void FeedbackToast(string text) => _inboxSummaryLabel.Text = text;
}
