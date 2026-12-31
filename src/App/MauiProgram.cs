using Microsoft.Extensions.Logging;
using ProjectLadder.Core.Platform;
using ProjectLadder.Data;

namespace ProjectLadder.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
#if ANDROID
        // 去掉 Android Entry/Editor 默认下划线，交由外层圆角玻璃卡片承担输入框外观。
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoUnderline", (handler, view) =>
        {
            handler.PlatformView.Background = null;
            handler.PlatformView.SetBackgroundColor(global::Android.Graphics.Color.Transparent);
        });
        Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("NoUnderline", (handler, view) =>
        {
            handler.PlatformView.Background = null;
            handler.PlatformView.SetBackgroundColor(global::Android.Graphics.Color.Transparent);
        });
#endif
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // 平台能力注入（红线：平台 API 只出现在各平台的适配实现中，ViewModel 只经接口访问）
        builder.Services.AddSingleton<IReminderScheduler>(_ => CreateReminderScheduler());
        builder.Services.AddSingleton<INotifier, AppNotifier>();
        builder.Services.AddSingleton<ProjectLadder.Core.Platform.IFilePicker, AppFilePicker>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static IReminderScheduler CreateReminderScheduler()
    {
#if ANDROID
        return new Platforms.Android.AndroidReminderScheduler(Android.App.Application.Context);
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

/// <summary>应用内文件选择实现：导出到应用数据目录，导入走 MAUI 文件选择器。</summary>
public sealed class AppFilePicker : ProjectLadder.Core.Platform.IFilePicker
{
    public string? PickSavePath(string suggestedFileName, string extension)
        => Path.Combine(FileSystem.Current.AppDataDirectory, "exports", suggestedFileName);

    public string? PickOpenPath(params string[] extensions)
        => null;

    public async Task<string?> PickJsonAsync()
    {
        var file = await Microsoft.Maui.Storage.FilePicker.Default.PickAsync(
            new PickOptions { PickerTitle = "选择导出的 JSON 文件" });
        if (file is null) return null;

        using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
