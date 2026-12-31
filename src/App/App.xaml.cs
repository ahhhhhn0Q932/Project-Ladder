using ProjectLadder.App.Views;
using ProjectLadder.Data;

namespace ProjectLadder.App;

public class App : Application
{
    private static string GetLogPath()
    {
        try { return System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder-crash.log"); }
        catch { return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ladder-crash.log"); }
    }

    public App(ProjectLadder.Core.Platform.IFilePicker files)
    {
        try { AppDomain.CurrentDomain.UnhandledException += (_, e) => SafeWrite(e.ExceptionObject?.ToString() ?? "unknown"); } catch { }
        BuildSafeUi(files);
    }

    private void BuildSafeUi(ProjectLadder.Core.Platform.IFilePicker files)
    {
        try
        {
            var dbPath = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder.sqlite");
#if ANDROID
            var ctx = Android.App.Application.Context;
            var ladderApp = new LadderApp(dbPath, files: files,
                reminderScheduler: new Platforms.Android.AndroidReminderScheduler(ctx),
                notifier: new Platforms.Android.AndroidNotifier(ctx));
            try
            {
                ladderApp.ReminderSync.RebuildAll();
                var missedCount = ladderApp.ReminderSync.LastMissed.Count;
                if (missedCount > 0)
                {
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        try
                        {
                            await Task.Delay(600);
                            if (MainPage is not null)
                                await MainPage.DisplayAlert("有错过的提醒", $"有 {missedCount} 条提醒在应用未运行时到点了。请到任务列表查看。", "知道了");
                        }
                        catch { }
                    });
                }
            }
            catch { }
#else
            var ladderApp = new LadderApp(dbPath, files: files);
#endif
            MainPage = new NavigationPage(new HomePage(ladderApp))
            {
                BarTextColor = ThemeColors.Text(false),
                BackgroundColor = ThemeColors.Page(false),
            };
        }
        catch (Exception ex)
        {
            SafeWrite(ex.ToString());
            MainPage = new ContentPage
            {
                BackgroundColor = ThemeColors.Page(false),
                Content = new ScrollView
                {
                    Content = new VerticalStackLayout
                    {
                        Padding = 20,
                        Spacing = 12,
                        Children =
                        {
                            new Label { Text = "启动诊断（未闪退）", FontSize = 18, TextColor = ThemeColors.Brand },
                            new Label { Text = ex.GetType().FullName + ": " + ex.Message, TextColor = ThemeColors.Text(false) },
                            new Label { Text = ex.InnerException?.Message ?? "", TextColor = ThemeColors.Text(false) },
                            new Label { Text = ex.StackTrace ?? "", FontSize = 10, TextColor = ThemeColors.Muted(false) },
                        }
                    }
                }
            };
        }
    }

    private static void SafeWrite(string text)
    {
        try { File.WriteAllText(GetLogPath(), text); } catch { }
    }
}
