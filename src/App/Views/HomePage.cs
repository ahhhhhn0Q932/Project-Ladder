using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;
using ProjectLadder.Data;

namespace ProjectLadder.App.Views;

/// <summary>
/// 主页面：顶栏（标题 + 收集图标）+ 底部导航（任务/四象限/收集箱/回收站/设置）。
/// 顶部常驻收集箱未整理小字提示；抽屉与详情均按需弹出，不影响主页面布局。
/// </summary>
public partial class HomePage : ContentPage
{
    private readonly LadderApp _app;
    private readonly TasksViewModel _tasksVm;
    private readonly InboxViewModel _inboxVm;
    private readonly QuadrantViewModel _quadrantVm;
    private readonly TrashViewModel _trashVm;

    private readonly VerticalStackLayout _root = new() { Spacing = 0 };
    private readonly Label _headerTitle = new() { FontSize = 22, FontAttributes = FontAttributes.Bold };
    private readonly Label _inboxSummaryLabel = new() { FontSize = 12 };
    private readonly Label _filterLabel = new() { FontSize = 13 };
    private readonly Entry _searchEntry = new() { Placeholder = "搜索任务或笔记…" };
    private readonly VerticalStackLayout _contentArea = new() { Spacing = 10 };
    private readonly HorizontalStackLayout _bottomNav = new() { Spacing = 8, Padding = new Thickness(12, 8) };

    private Grid? _inboxDrawer;
    private Label? _inboxFeedbackLabel;
    private bool _isLight;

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
        RebuildContent(TaskTab);
        LoadAll();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _isLight = Application.Current?.UserAppTheme == AppTheme.Light;
        ApplyThemeColors();
        LoadAll();
        RebuildContent(_currentTab);
    }

    private void LoadAll()
    {
        _tasksVm.Load();
        _inboxVm.Load();
        _quadrantVm.Load();
        _trashVm.Load();
        _inboxSummaryLabel.Text = _tasksVm.InboxSummary;
    }

    private bool IsLight => _isLight;

    private void BuildShell()
    {
        Content = _root;

        // 顶栏
        var topBar = new Grid
        {
            Padding = new Thickness(20, 14, 14, 8),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
        };
        Grid.SetRow(_headerTitle, 0);
        Grid.SetColumn(_headerTitle, 0);
        Grid.SetRow(_inboxSummaryLabel, 1);
        Grid.SetColumn(_inboxSummaryLabel, 0);

        var captureBtn = new Button
        {
            Text = "📥 收集",
            BackgroundColor = ThemeColors.Card(IsLight),
            TextColor = ThemeColors.Brand,
            FontSize = 14,
            CornerRadius = 8,
            Padding = new Thickness(14, 8),
            MinimumHeightRequest = 44,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
        };
        captureBtn.Clicked += async (_, _) => await OpenInboxDrawerAsync();
        Grid.SetRow(captureBtn, 0);
        Grid.SetRowSpan(captureBtn, 2);
        Grid.SetColumn(captureBtn, 1);
        topBar.Children.Add(_headerTitle);
        topBar.Children.Add(_inboxSummaryLabel);
        topBar.Children.Add(captureBtn);
        _root.Children.Add(topBar);

        // 主体滚动区
        var scroll = new ScrollView
        {
            Content = _contentArea,
            VerticalOptions = LayoutOptions.FillAndExpand,
        };
        _root.Children.Add(scroll);

        // 底部导航
        _bottomNav.HorizontalOptions = LayoutOptions.Fill;
        _bottomNav.Children.Add(NavButton("任务", TaskTab));
        _bottomNav.Children.Add(NavButton("四象限", QuadrantTab));
        _bottomNav.Children.Add(NavButton("收集箱", InboxTab));
        _bottomNav.Children.Add(NavButton("回收站", TrashTab));
        _bottomNav.Children.Add(NavButton("设置", SettingsTab));
        _root.Children.Add(_bottomNav);
    }

    private const string TaskTab = "tasks";
    private const string QuadrantTab = "quadrant";
    private const string InboxTab = "inbox";
    private const string TrashTab = "trash";
    private const string SettingsTab = "settings";
    private string _currentTab = TaskTab;

    private Button NavButton(string text, string key)
    {
        var btn = new Button
        {
            Text = text,
            FontSize = 12,
            CornerRadius = 8,
            Padding = new Thickness(4, 8),
            MinimumHeightRequest = 40,
            HorizontalOptions = LayoutOptions.FillAndExpand,
        };
        btn.Clicked += (_, _) => SwitchTab(key);
        return btn;
    }

    private void SwitchTab(string key)
    {
        _currentTab = key;
        LoadAll();
        RebuildContent(key);
    }

    private void ApplyThemeColors()
    {
        _root.BackgroundColor = ThemeColors.Page(IsLight);
        _headerTitle.TextColor = ThemeColors.Text(IsLight);
        _inboxSummaryLabel.TextColor = ThemeColors.Muted(IsLight);
        _bottomNav.BackgroundColor = ThemeColors.Card(IsLight);
        _bottomNav.Padding = new Thickness(8, 10);
        _searchEntry.PlaceholderColor = ThemeColors.Muted(IsLight);
        _searchEntry.TextColor = ThemeColors.Text(IsLight);
        _searchEntry.BackgroundColor = ThemeColors.Input(IsLight);
    }
}
