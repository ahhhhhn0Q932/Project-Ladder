using Microsoft.Extensions.Logging;
using ProjectLadder.Core.Platform;
using ProjectLadder.Data;

namespace ProjectLadder.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "ladder.sqlite");

        // 平台能力注入（红线：平台 API 只出现在各平台的适配实现中，ViewModel 只经接口访问）
        builder.Services.AddSingleton<IReminderScheduler>(_ => CreateReminderScheduler());
        builder.Services.AddSingleton<INotifier, AppNotifier>();
        builder.Services.AddSingleton<ProjectLadder.Core.Platform.IFilePicker, AppFilePicker>();
        builder.Services.AddSingleton<LadderApp>(sp => new LadderApp(
            dbPath,
            reminderScheduler: sp.GetRequiredService<IReminderScheduler>(),
            notifier: sp.GetRequiredService<INotifier>()));

        builder.Services.AddSingleton<ProjectLadder.App.Views.HomePage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static IReminderScheduler CreateReminderScheduler()
    {
#if ANDROID
        return new Platforms.Android.AndroidReminderScheduler(Microsoft.Maui.ApplicationModel.Platform.CurrentActivity!);
#elif WINDOWS
        return new Services.InAppReminderScheduler();
#else
        return new NullReminderScheduler();
#endif
    }
}

/// <summary>简单的通知实现：通过应用内提示呈现（原生通知横幅在阶段 2 补全权限后启用）。</summary>
public sealed class AppNotifier : INotifier
{
    public void Notify(string taskId, string title, string text) => LastMessage = $"{title}: {text}";
    public void Dismiss(string taskId) { }
    public string? LastMessage { get; private set; }
}

/// <summary>应用内文件选择实现：导出到应用外部存储/下载目录，导入走 MAUI 文件选择器。</summary>
public sealed class AppFilePicker : ProjectLadder.Core.Platform.IFilePicker
{
    public string? PickSavePath(string suggestedFileName, string extension)
        => Path.Combine(FileSystem.Current.AppDataDirectory, "exports", suggestedFileName);

    public string? PickOpenPath(params string[] extensions)
        => null; // UI 层通过 FilePicker.Default.PickAsync 交互选择后直接调用导入服务
}
