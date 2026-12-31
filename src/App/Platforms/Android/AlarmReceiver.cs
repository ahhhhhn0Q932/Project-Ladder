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

        var title = intent?.GetStringExtra("title") ?? "提醒";
        var channel = new NotificationChannel("reminders", "任务提醒", NotificationImportance.High);
        var manager = NotificationManagerCompat.From(context);
        manager.CreateNotificationChannel(channel);

        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        var pending = launchIntent is null ? null
            : PendingIntent.GetActivity(context, 0, launchIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var notification = new NotificationCompat.Builder(context, "reminders")
            .SetContentTitle("Project-Ladder 提醒")
            .SetContentText(title)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetAutoCancel(true)
            .SetContentIntent(pending)
            .Build();

        manager.Notify(Math.Abs(title.GetHashCode()) % 1000000, notification);
    }
}
#endif
