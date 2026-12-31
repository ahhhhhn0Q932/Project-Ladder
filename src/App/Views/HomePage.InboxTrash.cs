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
                    RefreshAll();
                }
                catch (Exception ex) { _inboxSummaryLabel.Text = ex.Message; }
            };
            var keepBtn = MakeGhostButton("留作笔记");
            keepBtn.Clicked += (_, _) =>
            {
                _app.Inbox.KeepAsNote(id);
                RefreshAll();
            };
            var rmBtn = MakeGhostButton("丢弃");
            rmBtn.Clicked += (_, _) =>
            {
                _app.Tasks.MoveToTrash(id);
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
            restoreBtn.Clicked += (_, _) => { _trashVm.Restore(id); RefreshAll(); };
            var purgeBtn = MakeGhostButton("永久删除");
            purgeBtn.Clicked += async (_, _) =>
            {
                bool yes = await DisplayAlert("确认永久删除", $"“{item.Title}”将彻底删除且无法恢复，确定？", "永久删除", "取消");
                if (yes)
                {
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
        var card = CardContainer();
        var stack = new VerticalStackLayout { Spacing = 12 };
        card.Content = stack;

        var themeBtn = MakePrimaryButton(IsLight ? "切换为深色（Supabase 风）" : "切换为浅色模式");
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
        stack.Children.Add(themeBtn);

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
            catch (Exception ex)
            {
                await DisplayAlert("导入失败", ex.Message, "知道了");
            }
        };
        stack.Children.Add(importBtn);
        _contentArea.Children.Add(card);
        _contentArea.Children.Add(MutedLabel("Project-Ladder 0.1.0 · 阶段 1 MVP（本地可靠优先）", false));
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

        var drawer = CardContainer();
        drawer.VerticalOptions = LayoutOptions.End;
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
        Grid.SetRowSpan(overlay, 3);
        _inboxOverlay = overlay;
        _root.Children.Add(overlay);
        UiKit.Fade(backdrop, 0, 0);
        UiKit.Fade(backdrop, 1, 180);
        UiKit.SlideUp(drawer, 240);
        input.Focus();
    }

    private void CloseInboxDrawer()
    {
        if (_inboxOverlay is null) return;
        _root.Children.Remove(_inboxOverlay);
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
