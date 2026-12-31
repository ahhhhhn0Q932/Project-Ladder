using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core.ViewModels;
using ProjectLadder.Data;

namespace ProjectLadder.App.Views;

public partial class HomePage : ContentPage
{
    private const string TaskTab = "tasks";
    private const string QuadrantTab = "quadrant";
    private const string InboxTab = "inbox";
    private const string TrashTab = "trash";
    private const string SettingsTab = "settings";
    private string _currentTab = TaskTab;

    private readonly LadderApp _app;
    private readonly TasksViewModel _tasksVm;
    private readonly InboxViewModel _inboxVm;
    private readonly QuadrantViewModel _quadrantVm;
    private readonly TrashViewModel _trashVm;

    // 背景层：页面渐变 + 两团柔和光晕（衬出圆角玻璃的半透明质感）
    private readonly Grid _page = new();
    private readonly ContentView _glowA = new()
    {
        WidthRequest = 380, HeightRequest = 380, InputTransparent = true,
        HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
        TranslationX = -140, TranslationY = -80,
    };
    private readonly ContentView _glowB = new()
    {
        WidthRequest = 360, HeightRequest = 360, InputTransparent = true,
        HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start,
        TranslationX = 150, TranslationY = 60,
    };

    private readonly Grid _root = new()
    {
        BackgroundColor = Colors.Transparent,
        RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
    };
    private readonly Label _headerTitle = new() { FontSize = 19, FontAttributes = FontAttributes.Bold };
    private readonly Label _inboxSummaryLabel = new() { FontSize = 12 };
    private readonly Button _capture = new()
    {
        Text = "收集", FontSize = 14, FontAttributes = FontAttributes.Bold,
        CornerRadius = 22, MinimumHeightRequest = 44, Padding = new Thickness(18, 6),
        BorderWidth = 1,
    };
    private readonly ContentView _body = new() { Margin = new Thickness(16, 0) };
    private readonly VerticalStackLayout _contentArea = new() { Spacing = 12 };
    private readonly ScrollView _scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
    };
    private readonly Border _nav = new()
    {
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = 28 },
        Padding = 5, Margin = new Thickness(12, 8, 12, 12),
        MaximumWidthRequest = 600,
    };
    private readonly Dictionary<string, Button> _tabs = new();
    private Grid? _inboxOverlay;
    private Grid? _sidebarOverlay;
    private Button _sidebarButton = new();
    private bool IsLight { get; set; }
    private bool _animateNextBuild;
    private bool _hasAppeared;

    public HomePage(LadderApp app)
    {
        _app = app;
        Title = "Project-Ladder";
        NavigationPage.SetHasNavigationBar(this, false);
        _tasksVm = new TasksViewModel(app.Tasks, app.Inbox);
        _inboxVm = new InboxViewModel(app.Inbox, app.Tasks);
        _quadrantVm = new QuadrantViewModel(app.Tasks);
        _trashVm = new TrashViewModel(app.Tasks);
        BuildShell();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        IsLight = ResolveIsLight();
        ApplyThemeColors();
        if (!_hasAppeared)
        {
            _hasAppeared = true;
            _animateNextBuild = true;
        }
        RefreshAll();
    }

    private static bool ResolveIsLight()
    {
        var theme = Application.Current?.UserAppTheme ?? AppTheme.Unspecified;
        if (theme == AppTheme.Unspecified)
        {
            theme = Application.Current?.PlatformAppTheme ?? AppTheme.Dark;
        }
        return theme == AppTheme.Light;
    }

    private void BuildShell()
    {
        _page.Children.Add(_glowA);
        _page.Children.Add(_glowB);
        _page.Children.Add(_root);
        Content = _page;

        var topBar = new Grid
        {
            Padding = new Thickness(12, 12, 16, 12),
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 6,
        };
        _sidebarButton = new Button
        {
            Text = "☰", FontSize = 18, BackgroundColor = Colors.Transparent,
            TextColor = ThemeColors.Text(IsLight), WidthRequest = 44, HeightRequest = 44, Padding = 0,
            BorderWidth = 0, CornerRadius = 22,
        };
        _sidebarButton.Clicked += (_, _) =>
        {
            UiKit.Pulse(_sidebarButton);
            OpenSidebar();
        };
        var heading = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        heading.Children.Add(_headerTitle);
        heading.Children.Add(_inboxSummaryLabel);
        _capture.Clicked += async (_, _) =>
        {
            UiKit.Pulse(_capture);
            OpenInboxDrawer();
            await Task.CompletedTask;
        };
        topBar.Add(_sidebarButton, 0);
        topBar.Add(heading, 1);
        topBar.Add(_capture, 2);
        _root.Add(topBar);

        _scroll.Content = _contentArea;
        _root.Add(_body, 0, 1);

        var bar = new Grid { ColumnSpacing = 2 };
        foreach (var (key, label) in new[] { (TaskTab, "任务"), (QuadrantTab, "四象限"),
                     (InboxTab, "收集箱"), (TrashTab, "回收站"), (SettingsTab, "设置") })
        {
            var button = new Button
            {
                Text = label, FontSize = 12, CornerRadius = 22, Padding = 0,
                MinimumWidthRequest = 0, MinimumHeightRequest = 44,
                BackgroundColor = Colors.Transparent,
            };
            button.Clicked += (_, _) =>
            {
                if (_currentTab == key) return;
                _currentTab = key;
                _animateNextBuild = true;
                UiKit.Pulse(button);
                RefreshAll();
            };
            bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            bar.Add(button, _tabs.Count);
            _tabs.Add(key, button);
        }
        _nav.Content = bar;
        _root.Add(_nav, 0, 2);
    }

    private void StyleNavigation()
    {
        foreach (var (key, button) in _tabs)
        {
            bool selected = key == _currentTab;
            button.BackgroundColor = selected ? ThemeColors.Brand : Colors.Transparent;
            button.TextColor = selected ? ThemeColors.BrandText : ThemeColors.Text(IsLight);
            button.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
            SemanticProperties.SetDescription(button, selected ? $"{button.Text}，当前页面" : button.Text);
        }
    }

    private void ApplyThemeColors()
    {
        _page.Background = ThemeColors.PageBackground(IsLight);
        _glowA.Background = ThemeColors.Glow(ThemeColors.Brand, IsLight);
        _glowB.Background = ThemeColors.Glow(Color.FromArgb(IsLight ? "#6E8BF5" : "#3D6BE0"), IsLight);
        _headerTitle.TextColor = ThemeColors.Text(IsLight);
        _inboxSummaryLabel.TextColor = ThemeColors.Muted(IsLight);
        _sidebarButton.TextColor = ThemeColors.Text(IsLight);
        _capture.BackgroundColor = ThemeColors.CardStrong(IsLight);
        _capture.TextColor = ThemeColors.AccentText(IsLight);
        _capture.BorderColor = ThemeColors.Border(IsLight);
        _capture.BorderWidth = 1;
        _nav.BackgroundColor = ThemeColors.CardStrong(IsLight);
        _nav.Stroke = ThemeColors.GlassStrokeBrush(IsLight);
        _nav.Shadow = UiKit.GlassShadow(IsLight, elevated: true);
    }

    // 只刷新可见页。任务列表与其他页面各自负责滚动，不嵌套纵向滚动区。
    private void RefreshAll()
    {
        switch (_currentTab)
        {
            case TaskTab: _tasksVm.Load(); break;
            case QuadrantTab: _quadrantVm.Load(); break;
            case InboxTab: _inboxVm.Load(); break;
            case TrashTab: _trashVm.Load(); break;
        }
        int count = _currentTab switch
        {
            TaskTab => _tasksVm.InboxCount,
            InboxTab => _inboxVm.RemainingCount,
            _ => _app.Inbox.CountInbox(),
        };
        _inboxSummaryLabel.Text = count == 0 ? "收集箱是空的" : $"收集箱有 {count} 条待整理";
        StyleNavigation();
        RebuildContent(_currentTab);
        if (_animateNextBuild)
        {
            _animateNextBuild = false;
            RunEntranceAnimation();
        }
    }
}
