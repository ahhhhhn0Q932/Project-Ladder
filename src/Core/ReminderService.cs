using ProjectLadder.Core.Platform;

namespace ProjectLadder.Core;

/// <summary>
/// 提醒协调服务：统一负责 tasks.remind_at 与 reminders 表、<see cref="IReminderScheduler"/> 的同步，
/// 以及启动/开机后的重建与触发呈现。平台 API 只在注入的 <see cref="IReminderScheduler"/>/<see cref="INotifier"/> 适配层内执行。
/// 规则：同一未完成任务最多只有一条 Pending 系统提醒；改期、完成、删除、清除提醒时旧闹钟与已展示通知都会被取消。
/// </summary>
public sealed class ReminderService
{
    private readonly ITaskRepository _repo;
    private readonly IClock _clock;
    private readonly IReminderScheduler _scheduler;
    private readonly INotifier _notifier;

    public ReminderService(ITaskRepository repo, IClock clock, IReminderScheduler scheduler, INotifier notifier)
    {
        _repo = repo;
        _clock = clock;
        _scheduler = scheduler;
        _notifier = notifier;
    }

    public IReminderScheduler Scheduler => _scheduler;

    /// <summary>查询某任务已登记的全部提醒记录（含已取消/已触发）。</summary>
    public IReadOnlyList<Reminder> ListForTask(string taskId) => _repo.ListReminders(taskId);
    public INotifier Notifier => _notifier;

    /// <summary>让指定任务的提醒状态与任务当前状态（RemindAt、Open、非 Trashed）保持一致。</summary>
    public void SyncForTask(string taskId)
    {
        var task = _repo.GetTask(taskId);
        var existing = _repo.ListReminders(taskId);
        var pending = existing.Where(r => r.Status == ReminderStatus.Pending).ToList();

        bool shouldBeActive = task is not null
            && task.Status == TaskStatus.Open
            && task.RemindAt is { } remindAt
            && remindAt > _clock.UtcNow;

        if (!shouldBeActive)
        {
            foreach (var r in pending)
            {
                CancelReminderRecord(r);
            }
            _notifier.Dismiss(taskId);
            return;
        }

        DateTimeOffset trigger = task!.RemindAt!.Value;
        // 已有且时间一致的 Pending 记录直接复用，保证幂等不重复排程
        var keep = pending.FirstOrDefault(r => r.TriggerAt == trigger);
        foreach (var r in pending.Where(r => r != keep))
        {
            CancelReminderRecord(r);
        }

        if (keep is null)
        {
            var now = _clock.UtcNow;
            keep = new Reminder
            {
                TaskId = task.Id,
                TriggerAt = trigger,
                Status = ReminderStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 1,
            };
            _scheduler.Schedule(keep, task);
            _repo.InsertReminder(keep);
        }
    }

    /// <summary>任务生命周期事件后的同步入口（供 UI / ViewModel 保存、完成、删除、恢复后调用）。</summary>
    public void OnTaskSaved(TaskItem task) => SyncForTask(task.Id);

    public void OnTaskCompleted(string taskId)
    {
        foreach (var r in _repo.ListReminders(taskId).Where(r => r.Status == ReminderStatus.Pending))
        {
            CancelReminderRecord(r);
        }
        _notifier.Dismiss(taskId);
    }

    public void OnTaskDeleted(string taskId) => OnTaskCompleted(taskId);

    public void OnTaskRestoredOrReopened(string taskId) => SyncForTask(taskId);

    /// <summary>最近一次 RebuildAll 发现的“已错过”提醒。</summary>
    public IReadOnlyList<Reminder> LastMissed { get; private set; } = Array.Empty<Reminder>();

    /// <summary>启动或开机后：用当前任务表数据重建所有未过期提醒（通知标题使用任务标题而非 Id），并清理孤儿/过期提醒。
    /// 有效任务但提醒时间已过的 Pending 记录不静默丢弃，而是标记为已触发并记入 LastMissed。</summary>
    public int RebuildAll()
    {
        var missed = new List<Reminder>();
        var pending = _repo.ListReminders()
            .Where(r => r.Status == ReminderStatus.Pending)
            .ToList();

        int rebuilt = 0;
        var validForBatch = new List<Reminder>();
        foreach (var r in pending)
        {
            var task = _repo.GetTask(r.TaskId);
            bool ok = task is not null
                && task.Status == TaskStatus.Open
                && task.RemindAt is { } at
                && at == r.TriggerAt
                && r.TriggerAt > _clock.UtcNow;

            if (!ok)
            {
                if (task is not null && task.Status == TaskStatus.Open && task.RemindAt is { } ra
                    && ra == r.TriggerAt && r.TriggerAt <= _clock.UtcNow)
                {
                    r.Status = ReminderStatus.Fired;
                    r.UpdatedAt = _clock.UtcNow;
                    r.Version = _repo.CurrentVersion() + 1;
                    _repo.UpdateReminder(r);
                    missed.Add(r);
                }
                else
                {
                    CancelReminderRecord(r);
                }
                continue;
            }

            _scheduler.Schedule(r, task!);
            rebuilt++;
        }

        // 兜底：如果 tasks.remind_at 有未来时间但 reminders 表缺记录（例如导入 JSON 后），一并补齐。
        foreach (var t in _repo.ListTasks(new TaskQuery { Status = TaskStatus.Open }).Where(t => t.RemindAt > _clock.UtcNow))
        {
            bool exists = _repo.ListReminders(t.Id).Any(r => r.Status == ReminderStatus.Pending && r.TriggerAt == t.RemindAt);
            if (!exists)
            {
                SyncForTask(t.Id);
            }
        }
        LastMissed = missed;
        return rebuilt;
    }

    /// <summary>闹钟触发时由广播接收器调用：核对任务仍有效后发出通知并标记已触发，保证同一提醒只通知一次。</summary>
    public bool HandleTrigger(string? reminderId, string taskId)
    {
        var task = _repo.GetTask(taskId);
        if (task is null || task.Status != TaskStatus.Open || task.RemindAt is not { } remindAt || remindAt > _clock.UtcNow)
        {
            if (reminderId is not null)
            {
                var stale = _repo.ListReminders(taskId).FirstOrDefault(r => r.Id == reminderId);
                if (stale is not null) CancelReminderRecord(stale);
            }
            return false;
        }

        // 按当前 RemindAt 找到 Pending 提醒记录，只允许 Pending 状态触发一次
        var record = (reminderId is not null
                ? _repo.ListReminders(taskId).FirstOrDefault(r => r.Id == reminderId)
                : null)
            ?? _repo.ListReminders(taskId).FirstOrDefault(r => r.Status == ReminderStatus.Pending && r.TriggerAt == remindAt);

        if (record is null || record.Status != ReminderStatus.Pending || record.TriggerAt != remindAt)
        {
            return false;
        }

        _notifier.Notify(task.Id, task.Title, "到了你设置的提醒时间");
        record.Status = ReminderStatus.Fired;
        record.UpdatedAt = _clock.UtcNow;
        record.Version = _repo.CurrentVersion() + 1;
        _repo.UpdateReminder(record);
        return true;
    }

    private void CancelReminderRecord(Reminder r)
    {
        try { _scheduler.Cancel(r.Id); } catch { }
        r.Status = ReminderStatus.Cancelled;
        r.UpdatedAt = _clock.UtcNow;
        r.Version = _repo.CurrentVersion() + 1;
        _repo.UpdateReminder(r);
    }
}
