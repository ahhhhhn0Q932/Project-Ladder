#if ANDROID
using Android.App;
using Android.Content;
using Android.OS;
using ProjectLadder.Core;
using ProjectLadder.Core.Platform;
using System.Globalization;

// Android 各版本 API 在运行时通过版本分支判断；此处告警由检查器按最低版本给出。
#pragma warning disable CA1416

namespace ProjectLadder.App.Platforms.Android;

/// <summary>
/// Android 提醒调度实现：使用 AlarmManager（优先 setExactAndAllowWhileIdle；若系统收回精确闹钟权限，
/// 自动降级为 setAndAllowWhileIdle，避免抛 SecurityException）。
/// 通知横幅的创建（PendingIntent -> BroadcastReceiver -> NotificationManager）在阶段 0/2 补齐开机广播后接入。
/// </summary>
public sealed class AndroidReminderScheduler : IReminderScheduler
{
    private readonly Context _context;

    public AndroidReminderScheduler(Context context)
    {
        _context = context.ApplicationContext ?? context;
    }

    public string Schedule(Reminder reminder, TaskItem task)
    {
        var alarmManager = (AlarmManager?)_context.GetSystemService(Context.AlarmService)
            ?? throw new InvalidOperationException("无法获取系统闹钟服务 AlarmManager");

        var triggerMillis = reminder.TriggerAt.ToUniversalTime().ToUnixTimeMilliseconds();
        var intent = BuildAlarmIntent(reminder, task);

        // 阶段 1：先尝试精确闹钟；Android 12+ 若未授予 SCHEDULE_EXACT_ALARM 则回退非精确闹钟。
        try
        {
            if (Build.VERSION.SdkInt < BuildVersionCodes.S || alarmManager.CanScheduleExactAlarms())
            {
                alarmManager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerMillis, intent);
            }
            else
            {
                alarmManager.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerMillis, intent);
            }
        }
        catch (Java.Lang.SecurityException)
        {
            alarmManager.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerMillis, intent);
        }

        return reminder.Id;
    }

    public void Cancel(string handle)
    {
        var alarmManager = (AlarmManager?)_context.GetSystemService(Context.AlarmService);
        if (alarmManager is null)
        {
            return;
        }

        var intent = new Intent(_context, Java.Lang.Class.FromType(typeof(AlarmReceiver)))!;
        var pending = PendingIntent.GetBroadcast(_context, HandleToRequestCode(handle), intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        if (pending is not null)
        {
            alarmManager.Cancel(pending);
            pending.Cancel();
        }
    }

    public int RebuildAll(IReadOnlyList<Reminder> pendingReminders)
    {
        var count = 0;
        foreach (var reminder in pendingReminders.Where(r => r.Status == ReminderStatus.Pending && r.TriggerAt > DateTimeOffset.UtcNow))
        {
            var task = LookupTask(reminder.TaskId);
            Schedule(reminder, task);
            count++;
        }

        return count;
    }

    private TaskItem LookupTask(string taskId)
    {
        try
        {
            var dbPath = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "ladder.sqlite");
            if (!System.IO.File.Exists(dbPath)) return new TaskItem { Id = taskId, Title = "任务提醒" };
            using var db = new ProjectLadder.Data.LadderDatabase(dbPath);
            var repo = new ProjectLadder.Data.SqliteTaskRepository(db, new ProjectLadder.Core.SystemClock());
            var found = repo.GetTask(taskId);
            return found ?? new TaskItem { Id = taskId, Title = "任务提醒" };
        }
        catch
        {
            return new TaskItem { Id = taskId, Title = "任务提醒" };
        }
    }

    private PendingIntent BuildAlarmIntent(Reminder reminder, TaskItem task)
    {
        var intent = new Intent(_context, Java.Lang.Class.FromType(typeof(AlarmReceiver)));
        intent.PutExtra("task_id", task.Id);
        intent.PutExtra("reminder_id", reminder.Id);
        intent.PutExtra("title", task.Title);
        return PendingIntent.GetBroadcast(_context, HandleToRequestCode(reminder.Id), intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

#pragma warning restore CA1416

    private static int HandleToRequestCode(string handle)
        => Math.Abs(handle.GetHashCode(StringComparison.Ordinal)) % 100000000;
}
#endif
