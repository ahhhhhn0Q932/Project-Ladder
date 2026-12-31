using ProjectLadder.Core;
using ProjectLadder.Core.Platform;

namespace ProjectLadder.Core.Tests;

public class ReminderServiceTests
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeScheduler : IReminderScheduler
    {
        public List<(string Handle, string Title, DateTimeOffset TriggerAt)> Scheduled { get; } = new();
        public List<string> Cancelled { get; } = new();
        public HashSet<string> ActiveHandles { get; } = new();
        public Func<string, Exception?>? FailScheduleForTask { get; set; }

        public string Schedule(Reminder reminder, TaskItem task)
        {
            if (FailScheduleForTask is { } f && f(task.Id) is { } ex) throw ex;
            Scheduled.Add((reminder.Id, task.Title, reminder.TriggerAt));
            ActiveHandles.Add(reminder.Id);
            return reminder.Id;
        }

        public void Cancel(string handle)
        {
            Cancelled.Add(handle);
            ActiveHandles.Remove(handle);
        }

        public int RebuildAll(IReadOnlyList<Reminder> pendingReminders) => pendingReminders.Count;
    }

    private sealed class FakeNotifier : INotifier
    {
        public List<(string TaskId, string Title)> Sent { get; } = new();
        public List<string> Dismissed { get; } = new();
        public void Notify(string taskId, string title, string text) => Sent.Add((taskId, title));
        public void Dismiss(string taskId) => Dismissed.Add(taskId);
    }

    private static (ReminderService Svc, FakeRepository Repo, FixedClock Clock, FakeScheduler Scheduler, FakeNotifier Notifier, TaskService Tasks) Build()
    {
        var repo = new FakeRepository();
        var clock = new FixedClock();
        var scheduler = new FakeScheduler();
        var notifier = new FakeNotifier();
        var svc = new ReminderService(repo, clock, scheduler, notifier);
        return (svc, repo, clock, scheduler, notifier, new TaskService(repo, clock));
    }

    [Fact]
    public void AddWithFutureRemind_CreatesSinglePendingAndSchedules()
    {
        var (svc, _, clock, sch, _, tasks) = Build();
        var task = tasks.Add(new TaskItem { Title = "交作业", RemindAt = clock.UtcNow.AddHours(2) });
        svc.SyncForTask(task.Id);
        svc.SyncForTask(task.Id); // 幂等：重复同步不产生第二条

        Assert.Single(sch.ActiveHandles);
        Assert.Single(sch.Scheduled);
        var pending = Assert.Single(svc.ListForTask(task.Id).Where(r => r.Status == ReminderStatus.Pending));
        Assert.Equal(task.RemindAt, pending.TriggerAt);
        Assert.Equal("交作业", sch.Scheduled[0].Title);
    }

    [Fact]
    public void ChangeRemindTime_CancelsOldAlarmAndSchedulesNewOne()
    {
        var (svc, _, clock, sch, _, tasks) = Build();
        var task = tasks.Add(new TaskItem { Title = "吃药", RemindAt = clock.UtcNow.AddHours(1) });
        svc.SyncForTask(task.Id);

        task.RemindAt = clock.UtcNow.AddHours(3);
        tasks.Update(task);
        svc.SyncForTask(task.Id);

        Assert.Single(sch.ActiveHandles);
        Assert.True(sch.Cancelled.Count >= 1);
        Assert.Equal(clock.UtcNow.AddHours(3), sch.Scheduled.Last().TriggerAt);
    }

    [Fact]
    public void ClearRemindTime_CancelsPendingAndDismissesNotification()
    {
        var (svc, _, clock, sch, notif, tasks) = Build();
        var task = tasks.Add(new TaskItem { Title = "关提醒", RemindAt = clock.UtcNow.AddHours(1) });
        svc.SyncForTask(task.Id);

        task.RemindAt = null;
        tasks.Update(task);
        svc.SyncForTask(task.Id);

        Assert.Empty(sch.ActiveHandles);
        Assert.Equal(ReminderStatus.Cancelled, Assert.Single(svc.ListForTask(task.Id)).Status);
        Assert.Contains(task.Id, notif.Dismissed);
    }

    [Fact]
    public void CompleteDelete_ReopenRestore_ToggleRemindersCorrectly()
    {
        var (svc, _, clock, sch, _, tasks) = Build();
        var t1 = tasks.Add(new TaskItem { Title = "复习", RemindAt = clock.UtcNow.AddHours(4) });
        svc.SyncForTask(t1.Id);
        Assert.Single(sch.ActiveHandles);

        // 完成取消提醒
        tasks.Complete(t1.Id);
        svc.OnTaskCompleted(t1.Id);
        Assert.Empty(sch.ActiveHandles);

        // 取消完成但仍是未来时间则重新调度
        tasks.Reopen(t1.Id);
        svc.OnTaskRestoredOrReopened(t1.Id);
        Assert.Single(sch.ActiveHandles);

        // 删除进回收站取消提醒
        tasks.MoveToTrash(t1.Id);
        svc.OnTaskDeleted(t1.Id);
        Assert.Empty(sch.ActiveHandles);

        // 恢复后重排
        tasks.Restore(t1.Id);
        svc.OnTaskRestoredOrReopened(t1.Id);
        Assert.Single(sch.ActiveHandles);
    }

    [Fact]
    public void RebuildAfterRestart_UsesTaskTitleAndSkipsPastOrCompleted()
    {
        var (svc, repo, clock, sch, _, tasks) = Build();
        var future = tasks.Add(new TaskItem { Title = "未来任务标题", RemindAt = clock.UtcNow.AddHours(5) });
        tasks.Add(new TaskItem { Title = "过去任务", RemindAt = clock.UtcNow.AddMinutes(-5) });
        var done = tasks.Add(new TaskItem { Title = "已完成", RemindAt = clock.UtcNow.AddHours(5) });
        tasks.Complete(done.Id);

        // 模拟重启：全新进程只依赖持久化表（先手动写入表记录模拟旧版本只有 tasks.remind_at）
        repo.InsertReminder(new Reminder { TaskId = future.Id, TriggerAt = future.RemindAt!.Value, Status = ReminderStatus.Pending });
        // 给过去任务也插一条过期 pending，验证会被清理取消
        var pastTask = repo.ListTasks().First(t => t.Title == "过去任务");
        repo.InsertReminder(new Reminder { TaskId = pastTask.Id, TriggerAt = clock.UtcNow.AddMinutes(-5), Status = ReminderStatus.Pending });

        sch.ActiveHandles.Clear();
        sch.Scheduled.Clear();
        int n = svc.RebuildAll();

        Assert.Equal(1, n);
        Assert.Single(sch.ActiveHandles);
        Assert.Equal("未来任务标题", sch.Scheduled[0].Title);
        Assert.NotEqual(future.Id, sch.Scheduled[0].Title);
        _ = done;
    }

    [Fact]
    public void HandleTrigger_FiresOnceWithTaskTitle_AndSkipsDoneTask()
    {
        var (svc, _, clock, _, notif, tasks) = Build();
        var task = tasks.Add(new TaskItem { Title = "背单词", RemindAt = clock.UtcNow.AddMinutes(30) });
        svc.SyncForTask(task.Id);

        clock.UtcNow = clock.UtcNow.AddMinutes(31);
        Assert.True(svc.HandleTrigger(null, task.Id));
        Assert.False(svc.HandleTrigger(null, task.Id)); // 第二次不重复通知
        Assert.Equal("背单词", Assert.Single(notif.Sent).Title);

        // 已完成的任务到期不通知
        var t2 = tasks.Add(new TaskItem { Title = "已完成的", RemindAt = clock.UtcNow.AddMinutes(5) });
        svc.SyncForTask(t2.Id);
        tasks.Complete(t2.Id);
        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        Assert.False(svc.HandleTrigger(null, t2.Id));
        Assert.Single(notif.Sent);
    }
}


public class MissedReminderTests
{
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeScheduler : IReminderScheduler
    {
        public List<string> Scheduled { get; } = new();
        public List<string> Cancelled { get; } = new();
        public string Schedule(Reminder reminder, TaskItem task) { Scheduled.Add(reminder.Id); return reminder.Id; }
        public void Cancel(string handle) => Cancelled.Add(handle);
        public int RebuildAll(IReadOnlyList<Reminder> pending) => pending.Count;
    }

    private sealed class FakeNotifier : INotifier
    {
        public void Notify(string taskId, string title, string text) { }
        public void Dismiss(string taskId) { }
    }

    [Fact]
    public void RebuildAll_RecordsMissedReminders_InsteadOfCancelling()
    {
        var repo = new FakeRepository();
        var clock = new Clock();
        var tasks = new TaskService(repo, clock);
        var scheduler = new FakeScheduler();
        var service = new ReminderService(repo, clock, scheduler, new FakeNotifier());

        var task = tasks.Add(new TaskItem { Title = "过期提醒任务", RemindAt = clock.UtcNow.AddMinutes(-30), TimeZoneId = "UTC" });
        repo.InsertReminder(new Reminder { TaskId = task.Id, TriggerAt = task.RemindAt!.Value, Status = ReminderStatus.Pending });

        int rebuilt = service.RebuildAll();

        Assert.Equal(0, rebuilt);
        var missed = Assert.Single(service.LastMissed);
        Assert.Equal(task.Id, missed.TaskId);
        Assert.Equal(ReminderStatus.Fired, missed.Status);
        Assert.Empty(scheduler.Cancelled);
    }
}
