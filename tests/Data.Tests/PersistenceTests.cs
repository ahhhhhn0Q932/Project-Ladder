using Microsoft.Data.Sqlite;
using ProjectLadder.Core;
using TaskStatus = ProjectLadder.Core.TaskStatus;
using ProjectLadder.Data;
using Xunit;

namespace ProjectLadder.Data.Tests;

public sealed class TempDb : IDisposable
{
    public TempDb()
    {
        Directory = Path.Combine(Path.GetTempPath(), "ladder-tests-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        dbPath = Path.Combine(Directory, "ladder.sqlite");
        App = new LadderApp(dbPath, new FixedClock(new DateTimeOffset(2026, 12, 19, 2, 0, 0, TimeSpan.Zero)));
    }

    private readonly string dbPath;
    public string Directory { get; }
    public LadderApp App { get; private set; }

    public void Reopen()
    {
        App.Dispose();
        App = new LadderApp(dbPath, new FixedClock(new DateTimeOffset(2026, 12, 19, 3, 0, 0, TimeSpan.Zero)));
    }

    public void Dispose()
    {
        App.Dispose();
        try
        {
            System.IO.Directory.Delete(Directory, true);
        }
        catch (IOException)
        {
        }
    }
}

public class PersistenceTests
{
    private const string Shanghai = "Asia/Shanghai";

    private static TaskItem Sample(string title = "买牛奶") => new()
    {
        Title = title,
        Importance = Importance.II,
        TimeZoneId = Shanghai,
        Notes = "两盒\n低脂",
        DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(18), Shanghai),
        RemindAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(17), Shanghai),
        DurationMinutes = 30,
    };

    [Fact]
    public void Add_AndReopen_PersistsAllFields()
    {
        using var tmp = new TempDb();
        var saved = tmp.App.Tasks.Add(Sample());
        tmp.Reopen();
        var loaded = tmp.App.Tasks.Get(saved.Id);
        Assert.NotNull(loaded);
        Assert.Equal("买牛奶", loaded!.Title);
        Assert.Equal(Importance.II, loaded.Importance);
        Assert.Equal(Shanghai, loaded.TimeZoneId);
        Assert.Equal(saved.DueAt, loaded.DueAt);
        Assert.Equal(saved.RemindAt, loaded.RemindAt);
        Assert.Equal(30, loaded.DurationMinutes);
        Assert.Equal("两盒\n低脂", loaded.Notes);
        Assert.Equal(TimeSpan.Zero, loaded.DueAt!.Value.Offset);
    }

    [Fact]
    public void Schema_HasExpectedVersion_AndWAL()
    {
        using var tmp = new TempDb();
        using var conn = tmp.App.Database.Open();
        Assert.Equal(1, LadderDatabase.CurrentSchemaVersion(conn));
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        Assert.Equal("wal", cmd.ExecuteScalar()?.ToString()!.ToLowerInvariant());
        cmd.CommandText = "PRAGMA foreign_keys;";
        Assert.Equal(1L, Convert.ToInt64(cmd.ExecuteScalar()));
    }

    [Fact]
    public void Migration_IsIdempotent_OnReopen()
    {
        using var tmp = new TempDb();
        tmp.App.Tasks.Add(Sample());
        tmp.Reopen();
        tmp.Reopen();
        Assert.Single(tmp.App.Tasks.List());
    }

    [Fact]
    public void GroupCrud_AndTaskGroupFilter()
    {
        using var tmp = new TempDb();
        var work = tmp.App.AddGroup("工作");
        var home = tmp.App.AddGroup("生活");
        var a = tmp.App.Tasks.Add(Sample("写周报"));
        tmp.App.Tasks.MoveToGroup(a.Id, work.Id);
        tmp.App.Tasks.Add(Sample("买菜"));

        var inWork = tmp.App.Tasks.List(new TaskQuery { GroupId = work.Id });
        Assert.Single(inWork);
        Assert.Equal("写周报", inWork[0].Title);

        var ungrouped = tmp.App.Tasks.List(new TaskQuery { UngroupedOnly = true });
        Assert.Single(ungrouped);

        var renamed = tmp.App.RenameGroup(home.Id, "家里");
        Assert.Equal("家里", renamed.Name);

        Assert.True(tmp.App.DeleteGroup(work.Id));
        Assert.Null(tmp.App.Tasks.Get(a.Id)!.GroupId); // 任务保留，变为无分组
    }

    [Fact]
    public void GroupName_Validation_AndDuplicateAllowedWithDifferentIds()
    {
        using var tmp = new TempDb();
        Assert.Throws<ValidationException>(() => tmp.App.AddGroup("  "));
        var g1 = tmp.App.AddGroup("工作");
        var g2 = tmp.App.AddGroup("工作");
        Assert.NotEqual(g1.Id, g2.Id);
    }

    [Fact]
    public void Complete_Trash_Restore_Persist()
    {
        using var tmp = new TempDb();
        var task = tmp.App.Tasks.Add(Sample());
        tmp.App.Tasks.Complete(task.Id);
        tmp.Reopen();
        Assert.Equal(TaskStatus.Done, tmp.App.Tasks.Get(task.Id)!.Status);
        Assert.NotNull(tmp.App.Tasks.Get(task.Id)!.CompletedAt);

        tmp.App.Tasks.MoveToTrash(task.Id);
        tmp.Reopen();
        Assert.Equal(TaskStatus.Trashed, tmp.App.Tasks.Get(task.Id)!.Status);
        Assert.Single(tmp.App.Tasks.List(new TaskQuery { Status = TaskStatus.Trashed }));

        tmp.App.Tasks.Restore(task.Id);
        tmp.Reopen();
        Assert.Equal(TaskStatus.Open, tmp.App.Tasks.Get(task.Id)!.Status);
    }

    [Fact]
    public void Tasks_Ordering_ByDueThenImportance()
    {
        using var tmp = new TempDb();
        var late = Sample("晚");
        late.DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 25), TimeSpan.FromHours(9), Shanghai);
        late.RemindAt = null;
        var earlyLow = Sample("早低");
        earlyLow.Importance = Importance.IV;
        earlyLow.DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(9), Shanghai);
        earlyLow.RemindAt = null;
        var earlyHigh = Sample("早高");
        earlyHigh.Importance = Importance.I;
        earlyHigh.DueAt = earlyLow.DueAt;
        earlyHigh.RemindAt = null;
        tmp.App.Tasks.Add(late);
        tmp.App.Tasks.Add(earlyLow);
        tmp.App.Tasks.Add(earlyHigh);
        var list = tmp.App.Tasks.List();
        Assert.Equal(new[] { "早高", "早低", "晚" }, list.Select(t => t.Title).ToArray());
    }

    [Fact]
    public void QueryByQuadrant_AndSearch_AndLocalDate()
    {
        using var tmp = new TempDb();
        var t1 = Sample("写周报");
        t1.Importance = Importance.I;
        t1.DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(9), Shanghai);
        t1.RemindAt = null;
        var t2 = Sample("买猫粮");
        t2.Importance = Importance.II;
        t2.DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 21), TimeSpan.FromHours(9), Shanghai);
        t2.RemindAt = null;
        tmp.App.Tasks.Add(t1);
        tmp.App.Tasks.Add(t2);

        Assert.Single(tmp.App.Tasks.List(new TaskQuery { Quadrant = Quadrant.UrgentImportant }));
        Assert.Single(tmp.App.Tasks.List(new TaskQuery { SearchText = "猫粮" }));
        Assert.Single(tmp.App.Tasks.List(new TaskQuery { LocalDate = new DateOnly(2026, 12, 20) }));
    }

    [Fact]
    public void AllDayTask_StoredAsLocalMidnight_ShowsSameLocalDate()
    {
        using var tmp = new TempDb();
        var task = Sample("会议");
        task.IsAllDay = true;
        LadderApp.ApplyAllDay(task, new DateOnly(2026, 12, 20));
        var saved = tmp.App.Tasks.Add(task);
        var loaded = tmp.App.Tasks.Get(saved.Id)!;
        Assert.True(loaded.IsAllDay);
        Assert.Equal(new DateOnly(2026, 12, 20), loaded.LocalDueDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 16, 0, 0, TimeSpan.Zero), loaded.DueAt);
    }

    [Fact]
    public void ChangeLog_WrittenForEachOperation()
    {
        using var tmp = new TempDb();
        var task = tmp.App.Tasks.Add(Sample());
        tmp.App.Tasks.Complete(task.Id);
        tmp.App.Tasks.MoveToTrash(task.Id);
        tmp.App.Tasks.Restore(task.Id);
        var log = tmp.App.Repository.ListChangeLog();
        var ops = log.Select(l => l.Operation).ToArray();
        Assert.Contains("create", ops);
        Assert.Contains("complete", ops);
        Assert.Contains("trash", ops);
        Assert.Contains("restore", ops);
    }

    [Fact]
    public void ForeignKey_InvalidGroupReference_AtServiceLayerThrows()
    {
        using var tmp = new TempDb();
        var task = Sample();
        task.GroupId = Guid.NewGuid().ToString();
        Assert.Throws<ValidationException>(() => tmp.App.Tasks.Add(task));
    }

    [Fact]
    public void PredecessorChain_PersistsAndCompletesInOrder()
    {
        using var tmp = new TempDb();
        var first = tmp.App.Tasks.Add(Sample("第一步"));
        var second = Sample("第二步");
        second.PredecessorId = first.Id;
        tmp.App.Tasks.Add(second);
        tmp.Reopen();
        var loaded = tmp.App.Tasks.List().Single(t => t.Title == "第二步");
        Assert.Equal(first.Id, loaded.PredecessorId);
        Assert.Throws<PredecessorNotDoneException>(() => tmp.App.Tasks.Complete(loaded.Id));
        tmp.App.Tasks.Complete(first.Id);
        Assert.Equal(TaskStatus.Done, tmp.App.Tasks.Complete(loaded.Id).Status);
    }
}
