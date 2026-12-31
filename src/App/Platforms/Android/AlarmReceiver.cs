#if ANDROID
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Resource = ProjectLadder.App.Resource;

namespace ProjectLadder.App.Platforms.Android;

/// <summary>收到闹钟广播时弹出系统通知。通知点击返回主界面。</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class AlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
        {
            return;
        }

        var taskId = intent?.GetStringExtra("task_id") ?? string.Empty;
        var reminderId = intent?.GetStringExtra("reminder_id");
        try
        {
            var dbPath = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder.sqlite");
            using var app = new ProjectLadder.Data.LadderApp(dbPath);
            app.ReminderSync.HandleTrigger(reminderId, taskId);
        }
        catch { }
    }
}
#endif
