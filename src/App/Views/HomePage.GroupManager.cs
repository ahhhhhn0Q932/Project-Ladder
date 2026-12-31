using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>分组管理弹层：新建、重命名、删除分组（删除后任务变无分组，不删任务）。</summary>
public partial class HomePage
{
    private async Task ShowGroupManagerAsync()
    {
        var page = new ContentPage
        {
            Title = "管理分组",
            Background = ThemeColors.PageBackground(IsLight),
        };
        var stack = new VerticalStackLayout { Padding = new Thickness(16, 12, 16, 24), Spacing = 10 };
        var pageRoot = new Grid();
        pageRoot.Children.Add(new ScrollView
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        });

        var addRow = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 8,
        };
        var newName = new Entry
        {
            Placeholder = "新分组名称",
            PlaceholderColor = ThemeColors.Muted(IsLight),
            TextColor = ThemeColors.Text(IsLight),
            BackgroundColor = Colors.Transparent,
            FontSize = 14,
        };
        var addBtn = MakePrimaryButton("新建");
        var list = new VerticalStackLayout { Spacing = 8 };

        void RenderGroups()
        {
            list.Children.Clear();
            var groups = _app.Tasks.ListGroups();
            if (groups.Count == 0)
            {
                list.Children.Add(MutedLabel("还没有分组。先在上方输入名称创建一个。", true));
                return;
            }
            foreach (var g in groups)
            {
                var card = UiKit.GlassCard(ThemeColors.Card(IsLight), ThemeColors.GlassStroke(IsLight), IsLight, 16, 10);
                var gColor = ParseGroupColor(g.Color);
                var row = new Grid
                {
                    ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
                    ColumnSpacing = 6,
                };
                var badge = new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
                    WidthRequest = 34, HeightRequest = 34,
                    BackgroundColor = gColor.WithAlpha(0.20f),
                    Content = new Label
                    {
                        Text = string.IsNullOrWhiteSpace(g.Icon) ? "•" : g.Icon, FontSize = 15,
                        TextColor = gColor, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
                    },
                };
                row.Add(badge);
                var nameLabel = new Label
                {
                    Text = g.Name, FontSize = 15, TextColor = ThemeColors.Text(IsLight),
                    VerticalTextAlignment = TextAlignment.Center,
                };
                row.Add(nameLabel, 1);
                var styleBtn = MakeGhostButton("样式");
                styleBtn.Clicked += async (_, _) =>
                {
                    await ShowGroupStyleAsync(g.Id, pageRoot);
                    RenderGroups();
                    RebuildContent(_currentTab);
                };
                row.Add(styleBtn, 2);
                var renameBtn = MakeGhostButton("重命名");
                renameBtn.Clicked += async (_, _) =>
                {
                    var name = await page.DisplayPromptAsync("重命名分组", "输入新的分组名称", "保存", "取消", null, initialValue: g.Name);
                    if (string.IsNullOrWhiteSpace(name)) return;
                    try { _app.RenameGroup(g.Id, name.Trim()); RenderGroups(); RebuildContent(_currentTab); }
                    catch (Exception ex) { await page.DisplayAlert("无法重命名", ex.Message, "知道了"); }
                };
                row.Add(renameBtn, 3);
                var delBtn = MakeGhostButton("删除");
                delBtn.TextColor = Color.FromArgb(IsLight ? "#C72525" : "#F87171");
                delBtn.Clicked += async (_, _) =>
                {
                    bool ok = await page.DisplayAlert("删除分组", $"删除“{g.Name}”后，其中的任务会变成“无分组”，任务本身不会删除。确定？", "删除", "取消");
                    if (!ok) return;
                    _app.DeleteGroup(g.Id);
                    RenderGroups();
                    RebuildContent(_currentTab);
                };
                row.Add(delBtn, 4);
                card.Content = row;
                list.Children.Add(card);
            }
        }

        addBtn.Clicked += async (_, _) =>
        {
            var name = (newName.Text ?? string.Empty).Trim();
            if (name.Length == 0) return;
            try
            {
                // 新建分组时打开带图标/颜色选择的弹层，而不是裸名称。
                await ShowGroupCreateAsync(pageRoot);
                newName.Text = string.Empty;
                RenderGroups();
            }
            catch (Exception ex) { await page.DisplayAlert("无法创建", ex.Message, "知道了"); }
        };
        addRow.Add(GlassInput(newName, 16, 4, 2));
        addRow.Add(addBtn, 1);
        stack.Children.Add(addRow);
        stack.Children.Add(list);
        RenderGroups();
        page.Content = pageRoot;
        await Navigation.PushAsync(page);
    }
}
