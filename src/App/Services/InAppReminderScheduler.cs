using ProjectLadder.Core;
using ProjectLadder.Core.Platform;

namespace ProjectLadder.App.Services;

/// <summary>
/// Windows 端提醒调度：应用在运行时通过定时器检查到期提醒并调用 <see cref="INotifier"/> 呈现。
/// 托盘常驻与系统 Toast（Windows App SDK）留待阶段 0/2 技术验证时接入。
/// </summary>
public sealed class InAppReminderScheduler : IReminderScheduler, IDisposable
{
    private readonly Timer _timer;
    private readonly Dictionary<string, Reminder> _scheduled = new();

    public InAppReminderScheduler()
    {
        _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
    }

    public string Schedule(Reminder reminder, TaskItem task)
    {
        _scheduled[reminder.Id] = reminder;
        return reminder.Id;
    }

    public void Cancel(string handle) => _scheduled.Remove(handle);

    public int RebuildAll(IReadOnlyList<Reminder> pendingReminders)
    {
        _scheduled.Clear();
        foreach (var r in pendingReminders)
        {
            if (r.Status == ReminderStatus.Pending)
            {
                _scheduled[r.Id] = r;
            }
        }

        return _scheduled.Count;
    }

    public event EventHandler<Reminder>? DueReminder;

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in _scheduled.ToList())
        {
            if (pair.Value.TriggerAt <= now)
            {
                _scheduled.Remove(pair.Key);
                DueReminder?.Invoke(this, pair.Value);
            }
        }
    }

    public void Dispose() => _timer.Dispose();
}
