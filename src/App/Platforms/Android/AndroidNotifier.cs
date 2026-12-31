#if ANDROID
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using ProjectLadder.Core.Platform;
using Resource = ProjectLadder.App.Resource;

namespace ProjectLadder.App.Platforms.Android;

/// <summary>Android 系统通知呈现适配层：统一按 taskId 生成/撤销通知 ID（同一任务只保留一条通知）。</summary>
public sealed class AndroidNotifier : INotifier
{
    private readonly Context _context;
    public AndroidNotifier(Context context) => _context = context.ApplicationContext ?? context;

    public void Notify(string taskId, string title, string text)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && AndroidX.Core.Content.ContextCompat.CheckSelfPermission(_context, global::Android.Manifest.Permission.PostNotifications)
                != global::Android.Content.PM.Permission.Granted)
        {
            return;
        }

        var manager = NotificationManagerCompat.From(_context);
        var channel = new NotificationChannel("reminders", "任务提醒", NotificationImportance.High);
        manager.CreateNotificationChannel(channel);

        var launchIntent = _context.PackageManager?.GetLaunchIntentForPackage(_context.PackageName!);
        var pending = launchIntent is null ? null
            : PendingIntent.GetActivity(_context, HandleToId(taskId), launchIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var notification = new NotificationCompat.Builder(_context, "reminders")
            .SetContentTitle("Project-Ladder 提醒")
            .SetContentText(string.IsNullOrWhiteSpace(title) ? "任务提醒" : title)
            .SetSmallIcon(Resource.Mipmap.appicon)
            .SetAutoCancel(true)
            .SetContentIntent(pending)
            .Build();
        manager.Notify(HandleToId(taskId), notification);
    }

    public void Dismiss(string taskId)
        => NotificationManagerCompat.From(_context).Cancel(HandleToId(taskId));

    internal static int HandleToId(string value) => Math.Abs(value.GetHashCode(StringComparison.Ordinal)) % 1000000000;
}
#endif
