#if ANDROID
using Android.App;
using Android.Content;
using ProjectLadder.Core;

namespace ProjectLadder.App.Platforms.Android;

/// <summary>开机完成后读取提醒表，重建未过期的系统闹钟（重启后提醒恢复的基础）。</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter(new[] { Intent.ActionBootCompleted })]
public sealed class BootCompletedReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || !string.Equals(intent?.Action, Intent.ActionBootCompleted, StringComparison.Ordinal))
        {
            return;
        }

        var dbPath = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder.sqlite");
        if (!System.IO.File.Exists(dbPath))
        {
            return;
        }

        var ctx = context.ApplicationContext ?? context;
        using var app = new ProjectLadder.Data.LadderApp(dbPath,
            reminderScheduler: new AndroidReminderScheduler(ctx),
            notifier: new AndroidNotifier(ctx));
        app.ReminderSync.RebuildAll();
    }
}
#endif
