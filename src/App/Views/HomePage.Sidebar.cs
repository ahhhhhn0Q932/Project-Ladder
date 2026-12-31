using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.App.Views;

/// <summary>左侧抽屉侧栏：导航 + 分组列表（带图标/强调色），可新建分组、进入分组管理。</summary>
public partial class HomePage
{
    private string? _selectedGroupId;

    private void OpenSidebar()
    {
        if (_sidebarOverlay is not null) return;

        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.55) };
        var backdrop = new BoxView { Color = Colors.Transparent };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => CloseSidebar();
        backdrop.GestureRecognizers.Add(tap);
        overlay.Children.Add(backdrop);

        var panelFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#171B20");
        var panel = new Border
        {
            BackgroundColor = panelFill,
            StrokeThickness = 1,
            Stroke = ThemeColors.Border(IsLight),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(0, 22, 22, 0) },
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Fill,
            WidthRequest = Math.Min(320, Math.Max(260, _page.Width > 0 ? _page.Width * 0.82 : 300)),
            Padding = new Thickness(0, 0, 0, 16),
        };
        var column = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
        };
        panel.Content = column;

        // ---- 顶部：应用名 + 收集箱摘要 ----
        var top = new VerticalStackLayout { Padding = new Thickness(20, 22, 16, 12), Spacing = 2 };
        top.Children.Add(new Label
        {
            Text = "Project-Ladder", FontSize = 19, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight),
        });
        top.Children.Add(new Label
        {
            Text = "阶梯计划 · 本地待办", FontSize = 12, TextColor = ThemeColors.Muted(IsLight),
        });
        column.Add(top);

        // ---- 中部：导航 + 分组列表 ----
        var list = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(12, 4, 12, 8) };

        void AddNavItem(string label, string icon, string? tabKey)
        {
            var selected = tabKey is not null && _currentTab == tabKey;
            var row = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(12, 10),
                BackgroundColor = selected ? ThemeColors.Selected(IsLight) : Colors.Transparent,
            };
            var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 10 };
            g.Add(new Label
            {
                Text = icon, FontSize = 16, TextColor = selected ? ThemeColors.AccentText(IsLight) : ThemeColors.Muted(IsLight),
                VerticalTextAlignment = TextAlignment.Center,
            });
            g.Add(new Label
            {
                Text = label, FontSize = 15,
                TextColor = selected ? ThemeColors.AccentText(IsLight) : ThemeColors.Text(IsLight),
                FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None,
                VerticalTextAlignment = TextAlignment.Center,
            }, 1);
            row.Content = g;
            var tapNav = new TapGestureRecognizer();
            tapNav.Tapped += (_, _) =>
            {
                if (tabKey is not null && _currentTab != tabKey)
                {
                    _currentTab = tabKey;
                    _animateNextBuild = true;
                    RefreshAll();
                }
                CloseSidebar();
            };
            row.GestureRecognizers.Add(tapNav);
            list.Children.Add(row);
        }

        AddNavItem("我的任务", "☰", TaskTab);
        AddNavItem("日历", "📅", CalendarTab);
        AddNavItem("四象限", "▦", QuadrantTab);
        AddNavItem("回收站", "🗑", TrashTab);
        AddNavItem("设置", "⚙", SettingsTab);

        list.Children.Add(new BoxView { HeightRequest = 1, Color = ThemeColors.Border(IsLight), Margin = new Thickness(8, 8, 8, 8) });

        // 收集箱：与分组同级展示（图标徽章 + 名称），点击打开收集抽屉
        var inboxRow = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(10, 9),
        };
        var inboxGrid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        inboxGrid.Add(new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 11 },
            WidthRequest = 34, HeightRequest = 34,
            BackgroundColor = ThemeColors.Brand.WithAlpha(0.20f),
            Content = new Label
            {
                Text = "📥", FontSize = 15,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            },
        });
        inboxGrid.Add(new Label
        {
            Text = $"收集箱（{_app.Inbox.CountInbox()} 条未整理）", FontSize = 15,
            TextColor = ThemeColors.Text(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        }, 1);
        inboxRow.Content = inboxGrid;
        var tapInbox = new TapGestureRecognizer();
        tapInbox.Tapped += (_, _) =>
        {
            CloseSidebar();
            OpenInboxDrawer();
        };
        inboxRow.GestureRecognizers.Add(tapInbox);
        list.Children.Add(inboxRow);

        list.Children.Add(new Label
        {
            Text = "分组", FontSize = 12, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Muted(IsLight), Margin = new Thickness(12, 0, 0, 4),
        });

        // 全部（无分组筛选）
        var groups = _app.Tasks.ListGroups();
        foreach (var g in groups)
        {
            var color = ParseGroupColor(g.Color);
            bool active = _currentTab == TaskTab && _tasksVm.CurrentKind == HomeFilterKind.Group
                && _tasksVm.CurrentGroupId == g.Id;
            var row = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(10, 9),
                BackgroundColor = active ? ThemeColors.Selected(IsLight) : Colors.Transparent,
            };
            var grid = new Grid
            {
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
                ColumnSpacing = 10,
            };
            // 图标徽章：强调色底 + 图标
            var iconBadge = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 11 },
                WidthRequest = 34, HeightRequest = 34,
                BackgroundColor = color.WithAlpha(0.20f),
                Content = new Label
                {
                    Text = string.IsNullOrWhiteSpace(g.Icon) ? "•" : g.Icon,
                    FontSize = 15,
                    TextColor = color,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                },
            };
            grid.Add(iconBadge);
            grid.Add(new Label
            {
                Text = g.Name, FontSize = 15,
                TextColor = active ? ThemeColors.AccentText(IsLight) : ThemeColors.Text(IsLight),
                FontAttributes = active ? FontAttributes.Bold : FontAttributes.None,
                VerticalTextAlignment = TextAlignment.Center,
            }, 1);
            row.Content = grid;
            var gg = g;
            var tapGroup = new TapGestureRecognizer();
            tapGroup.Tapped += (_, _) =>
            {
                _tasksVm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.Group, GroupId = gg.Id, Label = gg.Name });
                if (_currentTab != TaskTab) { _currentTab = TaskTab; }
                RefreshAll();
                CloseSidebar();
            };
            row.GestureRecognizers.Add(tapGroup);
            list.Children.Add(row);
        }

        // 新建分组
        var addRow = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(10, 9),
        };
        var addGrid = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 10 };
        addGrid.Add(new Label
        {
            Text = "＋", FontSize = 17, TextColor = ThemeColors.AccentText(IsLight),
            WidthRequest = 34, HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        });
        addGrid.Add(new Label
        {
            Text = "新建分组", FontSize = 15, TextColor = ThemeColors.AccentText(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        }, 1);
        addRow.Content = addGrid;
        var tapAdd = new TapGestureRecognizer();
        tapAdd.Tapped += async (_, _) =>
        {
            CloseSidebar();
            await ShowGroupCreateAsync();
        };
        addRow.GestureRecognizers.Add(tapAdd);
        list.Children.Add(addRow);

        var scroll = new ScrollView
        {
            Content = list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        };
        column.Add(scroll, 0, 1);

        // ---- 底部：管理分组 ----
        var manage = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(12, 10),
            Margin = new Thickness(12, 8, 12, 0),
        };
        var manageGrid = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 10 };
        manageGrid.Add(new Label
        {
            Text = "✎", FontSize = 15, TextColor = ThemeColors.Muted(IsLight),
            WidthRequest = 34, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
        });
        manageGrid.Add(new Label
        {
            Text = "管理分组", FontSize = 14, TextColor = ThemeColors.Muted(IsLight),
            VerticalTextAlignment = TextAlignment.Center,
        }, 1);
        manage.Content = manageGrid;
        var tapManage = new TapGestureRecognizer();
        tapManage.Tapped += async (_, _) =>
        {
            CloseSidebar();
            await ShowGroupManagerAsync();
        };
        manage.GestureRecognizers.Add(tapManage);
        column.Add(manage, 0, 2);

        overlay.Children.Add(panel);

        _sidebarOverlay = overlay;
        _page.Children.Add(overlay);
        UiKit.Fade(overlay, 0, 0);
        UiKit.Fade(overlay, 1, 160);
        UiKit.SlideUp(panel, 200);
    }

    private static string DefaultFilterIcon(HomeFilterKind kind) => kind switch
    {
        HomeFilterKind.All => "☰",
        HomeFilterKind.Today => "☀",
        HomeFilterKind.Completed => "✓",
        HomeFilterKind.Ungrouped => "○",
        _ => "•",
    };

    private static Color ParseGroupColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return ThemeColors.Brand;
        try { return Color.FromArgb(hex); }
        catch { return ThemeColors.Brand; }
    }

    private void CloseSidebar()
    {
        if (_sidebarOverlay is null) return;
        _page.Children.Remove(_sidebarOverlay);
        _sidebarOverlay = null;
    }
}
