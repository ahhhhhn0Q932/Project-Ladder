using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using ProjectLadder.Core;
using ProjectLadder.Sync;

namespace ProjectLadder.App.Views;

/// <summary>云同步设置页（子页面）与 Markdown 教程阅读弹层。</summary>
public partial class HomePage
{
    private string SyncConfigPath => System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "sync-config.json");

    private async Task OpenSyncSettingsAsync()
    {
        var page = new ContentPage
        {
            Title = "云同步",
            BackgroundColor = IsLight ? Color.FromArgb("#EEF3F1") : Color.FromArgb("#0E1114"),
        };
        var stack = new VerticalStackLayout { Padding = 16, Spacing = 14 };
        page.Content = new ScrollView
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        };

        var cfg = SyncConfig.Load(SyncConfigPath);

        // ---- 教程入口（顶部醒目） ----
        var tutBtn = MakePrimaryButton("📖 查看云同步教程（坚果云 / GitHub）");
        tutBtn.Clicked += async (_, _) =>
        {
            UiKit.Pulse(tutBtn);
            await ShowTutorialAsync(page);
        };
        stack.Children.Add(tutBtn);

        // ---- 通道选择 ----
        var provider = cfg.Provider;
        var channelLabel = new Label
        {
            FontSize = 15, FontAttributes = FontAttributes.Bold,
            TextColor = ThemeColors.Text(IsLight),
        };
        void UpdateChannelLabel()
        {
            channelLabel.Text = provider == "github" ? "当前通道：GitHub（Gist）" : "当前通道：WebDAV（坚果云 / 其他网盘）";
        }
        UpdateChannelLabel();

        var chooseBtn = MakeGhostButton("切换通道（WebDAV / GitHub）");
        chooseBtn.Clicked += async (_, _) =>
        {
            var c = await DisplayActionSheet("选择云同步方式", "取消", null, "WebDAV（坚果云等）", "GitHub（Gist）");
            if (c is null or "取消") return;
            provider = c.StartsWith("GitHub") ? "github" : "webdav";
            UpdateChannelLabel();
            UiKit.Pulse(chooseBtn);
        };
        var chanCard = UiKit.GlassCard(ThemeColors.CardStrong(IsLight), ThemeColors.Border(IsLight), IsLight, 16, 14);
        chanCard.Content = new VerticalStackLayout { Spacing = 10, Children = { channelLabel, chooseBtn } };
        stack.Children.Add(chanCard);

        // ---- 表单 ----
        Entry Field(string label, string value, string placeholder, bool password = false)
        {
            var e = new Entry
            {
                Text = value, Placeholder = placeholder, IsPassword = password,
                TextColor = ThemeColors.Text(IsLight), PlaceholderColor = ThemeColors.Muted(IsLight),
                BackgroundColor = ThemeColors.Input(IsLight), FontSize = 14, MinimumHeightRequest = 46,
            };
            stack.Children.Add(new Label { Text = label, FontSize = 12, TextColor = ThemeColors.Muted(IsLight), Margin = new Thickness(4, 4, 0, -8) });
            stack.Children.Add(UiKit.GlassCard(ThemeColors.CardStrong(IsLight), ThemeColors.Border(IsLight), IsLight, 14, 4, content: e));
            return e;
        }

        var urlEntry = Field("服务器地址（WebDAV 地址；GitHub 留空）", cfg.ServerUrl, "https://dav.jianguoyun.com/dav/");
        var userEntry = Field("用户名 / 账号", cfg.UserName, "坚果云邮箱 或 GitHub 用户名");
        var passEntry = Field("应用密码 / Token（非登录密码）", cfg.Password, "坚果云应用密码 或 ghp_…", true);
        var folderEntry = Field("远程文件夹名", cfg.RemoteFolder, "Project-Ladder");

        // ---- 操作 ----
        var statusLabel = new Label { Text = "配置仅保存在本机。", FontSize = 12, TextColor = ThemeColors.Muted(IsLight) };
        var saveBtn = MakePrimaryButton("保存配置");
        saveBtn.Clicked += (_, _) =>
        {
            CollectCfg(cfg, provider, urlEntry, userEntry, passEntry, folderEntry);
            cfg.Save(SyncConfigPath);
            statusLabel.Text = "已保存配置。";
            UiKit.Pulse(saveBtn);
        };

        SyncConfig CollectAndSave()
        {
            CollectCfg(cfg, provider, urlEntry, userEntry, passEntry, folderEntry);
            cfg.Save(SyncConfigPath);
            return cfg;
        }

        var testBtn = MakeGhostButton("测试连接");
        testBtn.Clicked += async (_, _) =>
        {
            statusLabel.Text = "正在测试连接…";
            try
            {
                var msg = await new CloudSyncService(_app, CollectAndSave()).TestConnectionAsync();
                statusLabel.Text = msg;
                await DisplayAlert("测试结果", msg, "好的");
            }
            catch (Exception ex)
            {
                statusLabel.Text = "测试失败";
                await DisplayAlert("连接失败", ex.Message, "知道了");
            }
        };

        var pushBtn = MakePrimaryButton("上传到云端（覆盖云端备份）");
        pushBtn.Clicked += async (_, _) =>
        {
            var svc = new CloudSyncService(_app, CollectAndSave());
            statusLabel.Text = "正在上传…";
            try
            {
                var msg = await svc.PushAsync();
                statusLabel.Text = msg;
                await DisplayAlert("上传完成", msg, "好的");
            }
            catch (Exception ex)
            {
                statusLabel.Text = "上传失败";
                await DisplayAlert("上传失败", ex.Message, "知道了");
            }
        };

        var pullBtn = MakeGhostButton("从云端下载合并（本地较新保留）");
        pullBtn.Clicked += async (_, _) =>
        {
            if (!await DisplayAlert("下载合并", "将从云端拉取备份并按时间合并到本地（本地较新的记录保留）。确定继续？", "下载合并", "取消")) return;
            var svc = new CloudSyncService(_app, CollectAndSave());
            statusLabel.Text = "正在下载合并…";
            try
            {
                var msg = await svc.PullAsync();
                statusLabel.Text = msg;
                RefreshAll();
                await DisplayAlert("同步完成", msg, "好的");
            }
            catch (Exception ex)
            {
                statusLabel.Text = "同步失败";
                await DisplayAlert("同步失败", ex.Message, "知道了");
            }
        };

        var clearBtn = MakeGhostButton("清除云同步配置");
        clearBtn.Clicked += (_, _) =>
        {
            cfg = new SyncConfig { Provider = provider, RemoteFolder = "Project-Ladder" };
            cfg.Save(SyncConfigPath);
            urlEntry.Text = cfg.ServerUrl; userEntry.Text = ""; passEntry.Text = ""; folderEntry.Text = cfg.RemoteFolder;
            statusLabel.Text = "已清除凭据与配置。";
        };

        var btnGrid = new Grid
        {
            RowSpacing = 10, ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
        };
        btnGrid.Add(testBtn, 0, 0); btnGrid.Add(saveBtn, 1, 0);
        btnGrid.Add(pushBtn, 0, 1); btnGrid.Add(pullBtn, 1, 1);
        btnGrid.Add(clearBtn, 0, 2, 1, 1);
        stack.Children.Add(btnGrid);
        stack.Children.Add(statusLabel);

        // 新增内容动画适配：页面推入后区块依次淡入上移
        UiKit.FadeSlideIn(tutBtn, 0);
        UiKit.FadeSlideIn(chanCard, 50);
        UiKit.FadeSlideIn(btnGrid, 120);
        UiKit.FadeSlideIn(statusLabel, 170);
        await Navigation.PushAsync(page);
    }

    private static void CollectCfg(SyncConfig cfg, string provider, Entry url, Entry user, Entry pass, Entry folder)
    {
        cfg.Provider = provider;
        cfg.ServerUrl = url.Text ?? string.Empty;
        cfg.UserName = user.Text ?? string.Empty;
        cfg.Password = pass.Text ?? string.Empty;
        cfg.RemoteFolder = string.IsNullOrWhiteSpace(folder.Text) ? "Project-Ladder" : folder.Text.Trim();
    }

    /// <summary>教程阅读：用 Markdig 把 Markdown 渲染成原生控件，放进不透明的整页浮层（挂在 _page 上，居中，非嵌入）。</summary>
    private async Task ShowTutorialAsync(ContentPage page)
    {
        string markdown;
        try
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("SyncTutorial.md");
            using var reader = new StreamReader(stream);
            markdown = await reader.ReadToEndAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("教程加载失败", ex.Message, "知道了");
            return;
        }

        var overlay = new Grid { BackgroundColor = Color.FromRgba(0, 0, 0, 0.55) };
        var panelFill = IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#1B1F24");
        var panel = new Border
        {
            BackgroundColor = panelFill,
            Stroke = ThemeColors.Border(IsLight),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            Padding = new Thickness(20, 16, 20, 14),
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(14, 0),
            MaximumHeightRequest = 560,
            Shadow = UiKit.GlassShadow(IsLight, elevated: true),
        };
        var inner = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            RowSpacing = 8,
        };
        inner.Add(new Label { Text = "云同步配置教程", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = ThemeColors.Text(IsLight) });

        var content = MarkdownRenderer.Render(markdown, IsLight);
        inner.Add(new ScrollView
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        }, 0, 1);

        var closeBtn = MakePrimaryButton("关闭教程");
        closeBtn.Clicked += (_, _) => DismissPageOverlay(overlay);
        inner.Add(closeBtn, 0, 2);

        panel.Content = inner;
        overlay.Children.Add(panel);
        overlay.Opacity = 0;
        PresentPageOverlay(overlay, fadeIn: false);
        UiKit.Fade(overlay, 1, 160);
        await Task.CompletedTask;
    }
}
