using ProjectLadder.Core;
using Xunit;

namespace ProjectLadder.Core.Tests;

public class RepeatOccurrenceTests
{
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    }

    private static (TaskService Tasks, FakeRepository Repo, Clock Clock) Build()
    {
        var repo = new FakeRepository();
        var clock = new Clock();
        return (new TaskService(repo, clock), repo, clock);
    }

    private static TaskItem Daily(DateTimeOffset anchor) => new()
    {
        Title = "每日任务",
        DueAt = anchor,
        TimeZoneId = "UTC",
        RepeatRule = new RepeatRule { Frequency = RepeatFrequency.Daily },
    };

    [Fact]
    public void ThisOnly_MarksOccurrenceDone_AndAdvancesToNextOccurrence()
    {
        var (tasks, repo, _) = Build();
        var anchor = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = tasks.Add(Daily(anchor));

        var updated = tasks.CompleteThisOccurrenceOnly(task.Id);

        Assert.Equal(TaskStatus.Open, updated.Status);
        Assert.Equal(anchor, tasks.ListOccurrences(task.Id).Single().OccurrenceAt);
        Assert.Equal(OccurrenceStatus.Done, tasks.ListOccurrences(task.Id).Single().Status);
        Assert.Equal(anchor.AddDays(1), updated.DueAt);
    }

    [Fact]
    public void ThisOnly_DoesNotTouchOtherOccurrences_AndSeries_CompletesTask()
    {
        var (tasks, _, _) = Build();
        var anchor = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = tasks.Add(Daily(anchor));

        tasks.CompleteThisOccurrenceOnly(task.Id);
        var current = tasks.Get(task.Id)!;
        Assert.Equal(TaskStatus.Open, current.Status);

        var done = tasks.CompleteWholeSeries(task.Id);
        Assert.Equal(TaskStatus.Done, done.Status);
    }

    [Fact]
    public void ReopenOccurrence_ClearsThisOnlyCompletion()
    {
        var (tasks, _, _) = Build();
        var anchor = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = tasks.Add(Daily(anchor));
        tasks.CompleteThisOccurrenceOnly(task.Id);
        Assert.True(tasks.IsOccurrenceDone(task.Id, anchor));

        Assert.True(tasks.ReopenOccurrence(task.Id, anchor));
        Assert.False(tasks.IsOccurrenceDone(task.Id, anchor));
    }

    [Fact]
    public void PeekNextOccurrence_ReturnsNextAfterCurrentAnchor()
    {
        var (tasks, _, _) = Build();
        var anchor = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = tasks.Add(Daily(anchor));
        Assert.Equal(anchor.AddDays(1), tasks.PeekNextOccurrence(task.Id));
    }

    [Fact]
    public void AdvanceRepeatOnce_ShiftsStartAndRemindAlongWithDue()
    {
        var (tasks, _, _) = Build();
        var anchor = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = tasks.Add(new TaskItem
        {
            Title = "带开始和提醒",
            StartAt = anchor.AddHours(-2),
            DueAt = anchor,
            RemindAt = anchor.AddMinutes(-30),
            TimeZoneId = "UTC",
            RepeatRule = new RepeatRule { Frequency = RepeatFrequency.Daily },
        });
        var updated = tasks.CompleteThisOccurrenceOnly(task.Id);
        Assert.Equal(anchor.AddDays(1), updated.DueAt);
        Assert.Equal(anchor.AddDays(1).AddHours(-2), updated.StartAt);
        Assert.Equal(anchor.AddDays(1).AddMinutes(-30), updated.RemindAt);
    }

    [Fact]
    public void NonRepeatingTask_CompleteThisOnlyFallsBackToPlainComplete()
    {
        var (tasks, _, _) = Build();
        var task = tasks.Add(new TaskItem { Title = "普通任务", DueAt = DateTimeOffset.UtcNow });
        var done = tasks.CompleteThisOccurrenceOnly(task.Id);
        Assert.Equal(TaskStatus.Done, done.Status);
        Assert.Empty(tasks.ListOccurrences(task.Id));
    }
}
