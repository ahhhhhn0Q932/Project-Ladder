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
        addBtn.Clicked += (_, _) => OpenInboxDrawer();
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
            _contentArea.Children.Add(MutedLabel("收集箱是空的。想到什么，随手点右上角「收集」丢进来。", true));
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
                    try { _app.ReminderSync.SyncForTask(id); } catch { }
                    RefreshAll();
                }
                catch (Exception ex) { _inboxSummaryLabel.Text = ex.Message; }
            };
            var keepBtn = MakeGhostButton("留作笔记");
            keepBtn.Clicked += (_, _) =>
            {
                _app.Inbox.KeepAsNote(id);
                try { _app.ReminderSync.SyncForTask(id); } catch { }
                RefreshAll();
            };
            var rmBtn = MakeGhostButton("丢弃");
            rmBtn.Clicked += (_, _) =>
            {
                _app.Tasks.MoveToTrash(id);
                try { _app.ReminderSync.OnTaskDeleted(id); } catch { }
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
            restoreBtn.Clicked += (_, _) => { _trashVm.Restore(id); try { _app.ReminderSync.OnTaskRestoredOrReopened(id); } catch { } RefreshAll(); };
            var purgeBtn = MakeGhostButton("永久删除");
            purgeBtn.Clicked += async (_, _) =>
            {
                bool yes = await DisplayAlert("确认永久删除", $"“{item.Title}”将彻底删除且无法恢复，确定？", "永久删除", "取消");
                if (yes)
                {
                    try { _app.ReminderSync.OnTaskDeleted(id); } catch { }
                    _trashVm.Purge(id);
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
        // 设置页：分组卡片式排列，每项一行/一块，避免一大张卡片里堆按钮。
        void Section(string title, params View[] items)
        {
            var card = CardContainer();
            var stack = new VerticalStackLayout { Spacing = 8 };
            card.Content = stack;
            stack.Children.Add(new Label
            {
                Text = title, FontSize = 12, FontAttributes = FontAttributes.Bold,
                TextColor = ThemeColors.Muted(IsLight),
            });
            foreach (var it in items) stack.Children.Add(it);
            _contentArea.Children.Add(card);
        }

        // 外观
        var themeBtn = MakeGhostButton(IsLight ? "切换为深色模式" : "切换为浅色模式");
        themeBtn.Clicked += (_, _) =>
        {
            UiKit.Pulse(themeBtn);
            var target = IsLight ? AppTheme.Dark : AppTheme.Light;
            Application.Current!.UserAppTheme = target;
            IsLight = target == AppTheme.Light;
            ApplyThemeColors();
            StyleNavigation();
            RebuildContent(SettingsTab);
        };
        Section("外观", themeBtn);

        // 提醒与通知
        int pendingReminders = 0;
        try { pendingReminders = _app.Repository.ListReminders().Count(r => r.Status == ReminderStatus.Pending); } catch { }
        var notifyBtn = MakeGhostButton("检查通知权限与提醒状态");
        notifyBtn.Clicked += async (_, _) =>
        {
            try
            {
                int pending = _app.Repository.ListReminders().Count(r => r.Status == ReminderStatus.Pending);
                await DisplayAlert("提醒状态",
                    $"已登记未触发提醒：{pending} 条\n" +
                    "若系统未弹通知，请在系统设置 → 应用 → Project-Ladder 中允许通知，并关闭电池优化（部分厂商需允许自启动/后台运行）。\n" +
                    $"当前设备时区：{TimeZoneInfo.Local.Id}；任务按各自记录的时间显示与提醒，时区变更后请在编辑页重新确认提醒时间。",
                    "知道了");
            }
            catch (Exception ex) { await DisplayAlert("提醒状态", ex.Message, "知道了"); }
        };
        Section("提醒", new Label
        {
            Text = pendingReminders == 0 ? "当前没有待触发提醒" : $"当前有 {pendingReminders} 条待触发提醒",
            FontSize = 13, TextColor = ThemeColors.Text(IsLight),
        }, notifyBtn);

        // 数据：导出/导入/完整备份
        var exportBtn = MakeGhostButton("导出可读 JSON 备份");
        exportBtn.Clicked += async (_, _) =>
        {
            try
            {
                var path = _app.Files.PickSavePath($"ladder-{DateTime.Now:yyyyMMdd-HHmmss}.json", ".json");
                if (path is null) return;
                _app.Backups.ExportJson(path);
                await DisplayAlert("导出成功", $"已导出到：\n{path}", "好的");
            }
            catch (Exception ex) { await DisplayAlert("导出失败", ex.Message, "知道了"); }
        };
        var importBtn = MakeGhostButton("从 JSON 导入（合并模式）");
        importBtn.Clicked += async (_, _) =>
        {
            try
            {
                var json = await _app.Files.PickJsonAsync();
                if (json is null) return;
                var data = ProjectLadder.Data.JsonTransfer.Parse(json);
                var preflight = _app.Backups.Preflight(data, ImportMode.Merge);
                if (!preflight.IsValid)
                {
                    await DisplayAlert("导入预检未通过", string.Join("\n", preflight.Errors.Take(8)), "知道了");
                    return;
                }
                var message = $"共 {preflight.GroupCount} 个分组、{preflight.TaskCount} 条任务。"
                    + $"预计新增或更新 {preflight.NewCount} 项，保留本地 {preflight.KeptLocalCount} 项。";
                if (!await DisplayAlert("确认合并", message, "合并", "取消")) return;
                var r = _app.Backups.Import(data, ImportMode.Merge);
                await DisplayAlert("导入完成", $"写入任务 {r.TasksImported} 条，跳过 {r.TasksSkipped} 条（本地较新）。", "好的");
                RefreshAll();
            }
            catch (Exception ex) { await DisplayAlert("导入失败", ex.Message, "知道了"); }
        };
        var dbBackupBtn = MakeGhostButton("备份完整数据库");
        dbBackupBtn.Clicked += async (_, _) =>
        {
            try
            {
                var dir = System.IO.Path.Combine(FileSystem.AppDataDirectory, "backups");
                System.IO.Directory.CreateDirectory(dir);
                var path = System.IO.Path.Combine(dir, $"ladder-{DateTime.Now:yyyyMMdd-HHmmss}.sqlite");
                _app.DbBackup.BackupDatabase(path);
                await DisplayAlert("备份成功", $"已备份到：\n{path}", "好的");
            }
            catch (Exception ex) { await DisplayAlert("备份失败", ex.Message, "知道了"); }
        };
        // 云同步入口（设置层级：外观 → 提醒 → 云同步 → 备份恢复 → 回收站 → 关于）
        var syncBtn = MakePrimaryButton("☁ 云同步设置（坚果云 / GitHub）");
        syncBtn.Clicked += async (_, _) =>
        {
            await SafeUiAsync(async () =>
            {
                UiKit.Pulse(syncBtn);
                await OpenSyncSettingsAsync();
            }, "打开云同步设置");
        };
        var syncTutBtn = MakeGhostButton("查看云同步配置教程");
        syncTutBtn.Clicked += async (_, _) => { await SafeUiAsync(async () => { await ShowTutorialAsync(this); }, "打开教程"); };
        Section("云同步", syncBtn, syncTutBtn);

        Section("备份与恢复", exportBtn, importBtn, dbBackupBtn);

        // 回收站清理
        string trashInfo = "回收站保留 30 天";
        try { trashInfo = $"回收站中有 {_app.Tasks.List(new TaskQuery { Status = ProjectLadder.Core.TaskStatus.Trashed }).Count} 条，保留 30 天"; } catch { }
        var purgeBtn = MakeGhostButton("立即清理 30 天前的回收站");
        purgeBtn.Clicked += async (_, _) =>
        {
            try
            {
                int n = _app.Tasks.PurgeExpiredTrash(TimeSpan.FromDays(30));
                await DisplayAlert("清理完成", $"已永久删除 {n} 条过期条目。", "好的");
                RefreshAll();
            }
            catch (Exception ex) { await DisplayAlert("清理失败", ex.Message, "知道了"); }
        };
        Section("回收站", new Label { Text = trashInfo, FontSize = 13, TextColor = ThemeColors.Text(IsLight) }, purgeBtn);

        // 数据位置与版本
        Section("关于与数据",
            new Label { Text = $"Project-Ladder 0.1.0 · 阶段 1 MVP", FontSize = 13, TextColor = ThemeColors.Text(IsLight) },
            new Label { Text = $"数据库：{_app.DatabasePath}", FontSize = 11, TextColor = ThemeColors.Muted(IsLight), LineBreakMode = LineBreakMode.MiddleTruncation, MaxLines = 2 });
    }

    private void OpenInboxDrawer()
    {
        if (_inboxOverlay is not null) return;
        _inboxVm.OpenDrawer();
        var overlay = new Grid();
        var backdrop = new BoxView { Color = Color.FromRgba(0, 0, 0, 0.55) };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => CloseInboxDrawer();
        backdrop.GestureRecognizers.Add(tap);
        overlay.Children.Add(backdrop);

        // 收集抽屉统一使用不透明实体卡片（半透明玻璃叠加会透出底页内容，显乱）。
        var drawerFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var drawer = UiKit.GlassCard(drawerFill, ThemeColors.Border(IsLight), IsLight, 22, 18);
        drawer.VerticalOptions = LayoutOptions.End;
        drawer.HorizontalOptions = LayoutOptions.Fill;
        // 软键盘弹出/小屏（如 360dp 宽）时限制抽屉最大高度，让内部 ScrollView 生效，避免保存按钮被顶出屏幕。
        var screenHeightDp = Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Height
            / Math.Max(1, Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
        drawer.MaximumHeightRequest = Math.Max(240, screenHeightDp * 0.72);
        drawer.Padding = new Thickness(18);
        var inner = new VerticalStackLayout { Spacing = 10 };
        drawer.Content = new ScrollView
        {
            Content = inner,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        };
        inner.Children.Add(new Label
        {
            Text = "随手收集", FontSize = 18, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight),
        });
        var input = new Editor
        {
            Placeholder = "每行一条，空行会自动跳过", Text = _inboxVm.InputText,
            HeightRequest = 92, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.Text(IsLight), PlaceholderColor = ThemeColors.Muted(IsLight),
        };
        input.TextChanged += (_, e) => _inboxVm.InputText = e.NewTextValue ?? string.Empty;
        inner.Children.Add(GlassInput(input, 16, 4, 6));
        var feedback = MutedLabel("保存后可以继续输入。", false);
        inner.Children.Add(feedback);
        var actions = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        var save = MakePrimaryButton("存进收集箱");
        save.Clicked += (_, _) =>
        {
            try
            {
                if (_inboxVm.CaptureCurrentInput())
                {
                    input.Text = string.Empty;
                    input.Focus();
                }
                feedback.Text = _inboxVm.Feedback;
            }
            catch (Exception ex)
            {
                feedback.Text = $"保存中断，请先核对收集箱。{ex.Message}";
            }
        };
        var close = MakeGhostButton("完成");
        close.Clicked += (_, _) => CloseInboxDrawer();
        actions.Add(save);
        actions.Add(close, 1);
        inner.Children.Add(actions);

        overlay.Children.Add(drawer);
        _inboxOverlay = overlay;
        PresentPageOverlay(overlay);
        UiKit.Fade(backdrop, 0, 0);
        UiKit.Fade(backdrop, 1, 180);
        UiKit.SlideUp(drawer, 240);
        input.Focus();
    }

    private void CloseInboxDrawer()
    {
        if (_inboxOverlay is null) return;
        DismissPageOverlay(_inboxOverlay);
        _inboxOverlay = null;
        _inboxVm.CloseDrawer();
        RefreshAll();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_inboxOverlay is null) return base.OnBackButtonPressed();
        CloseInboxDrawer();
        return true;
    }
}
