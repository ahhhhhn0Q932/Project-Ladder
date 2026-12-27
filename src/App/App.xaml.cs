using ProjectLadder.App.Views;
using ProjectLadder.Data;

namespace ProjectLadder.App;

public class App : Application
{
    public static string CrashLogPath { get; private set; } = string.Empty;

    public App(LadderApp ladderApp)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try
            {
                File.WriteAllText(CrashLogPath, e.ExceptionObject?.ToString() ?? "unknown");
            }
            catch { }
        };

        try
        {
            MainPage = new NavigationPage(new HomePage(ladderApp))
            {
                BarTextColor = ThemeColors.Text(false),
                BackgroundColor = ThemeColors.Page(false),
            };
        }
        catch (Exception ex)
        {
            try
            {
                CrashLogPath = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder-crash.log");
                File.WriteAllText(CrashLogPath, ex.ToString());
            }
            catch { }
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
                            new Label { Text = "启动时遇到问题（已记录，不会闪退）", FontSize = 18, TextColor = ThemeColors.Brand },
                            new Label { Text = ex.GetType().Name + ": " + ex.Message, TextColor = ThemeColors.Text(false) },
                            new Label { Text = ex.StackTrace ?? "", FontSize = 11, TextColor = ThemeColors.Muted(false) },
                        }
                    }
                }
            };
        }
    }
}
