using ProjectLadder.Core;
using Xunit;

namespace ProjectLadder.Core.Tests;

public class InboxServiceTests
{
    private static (InboxService Inbox, TaskService Tasks, FakeRepository Repo) Create()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        return (new InboxService(repo, tasks), tasks, repo);
    }

    [Fact]
    public void CaptureNote_SetsInboxType_IvAndNotes()
    {
        var (inbox, _, _) = Create();
        var item = inbox.CaptureNote("万物皆可递归\n——洗澡时的想法", "Asia/Shanghai");
        Assert.Equal(TaskType.Note, item.Type);
        Assert.Equal("万物皆可递归", item.Title);
        Assert.Equal("万物皆可递归\n——洗澡时的想法", item.Notes);
        Assert.Equal(Importance.IV, item.Importance);
        Assert.Equal(InboxState.Inbox, item.InboxState);
        Assert.Equal("Asia/Shanghai", item.TimeZoneId);
    }

    [Fact]
    public void CaptureNote_TruncatesLongFirstLine()
    {
        var (inbox, _, _) = Create();
        var longText = new string('字', 300);
        var item = inbox.CaptureNote(longText);
        Assert.True(item.Title.Length <= TaskValidator.TitleMaxLength);
        Assert.EndsWith("…", item.Title);
        Assert.Equal(longText, item.Notes);
    }

    [Fact]
    public void CaptureNote_RejectsBlank()
    {
        var (inbox, _, _) = Create();
        Assert.Throws<ValidationException>(() => inbox.CaptureNote("  \n "));
    }

    [Fact]
    public void CaptureBatch_SplitsNonEmptyLines()
    {
        var (inbox, _, _) = Create();
        var count = inbox.CaptureBatch(new[] { "点子一", "  ", "点子二" }, "UTC");
        Assert.Equal(2, count);
        Assert.Equal(2, inbox.CountInbox());
    }

    [Fact]
    public void InboxItems_DoNotAppearInDefaultTaskList()
    {
        var (inbox, tasks, _) = Create();
        tasks.Add(new TaskItem { Title = "正式任务", TimeZoneId = "UTC" });
        inbox.CaptureNote("临时点子", "UTC");

        var normal = tasks.List(new TaskQuery { Status = TaskStatus.Open });
        Assert.Single(normal);
        Assert.Equal("正式任务", normal[0].Title);

        Assert.Single(inbox.ListInbox());
    }

    [Fact]
    public void ToTodo_MovesOutOfInboxAndKeepsAsOpenTodo()
    {
        var (inbox, tasks, _) = Create();
        var item = inbox.CaptureNote("做成项目功能", "Asia/Shanghai");
        var due = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var todo = inbox.ToTodo(item.Id, Importance.II, dueAt: due);
        Assert.Equal(TaskType.Todo, todo.Type);
        Assert.Equal(Importance.II, todo.Importance);
        Assert.Equal(InboxState.Processed, todo.InboxState);
        Assert.Equal(due, todo.DueAt);

        Assert.Empty(inbox.ListInbox());
        Assert.Single(tasks.List(new TaskQuery { Status = TaskStatus.Open }));
    }

    [Fact]
    public void KeepAsNote_MovesOutOfInboxIntoGroup()
    {
        var (inbox, tasks, repo) = Create();
        var group = new Group { Name = "灵感库" };
        repo.InsertGroup(group);
        var item = inbox.CaptureNote("留着以后看", "UTC");
        var kept = inbox.KeepAsNote(item.Id, group.Id);
        Assert.Equal(TaskType.Note, kept.Type);
        Assert.Equal(group.Id, kept.GroupId);
        Assert.Equal(InboxState.Processed, kept.InboxState);
        Assert.Empty(inbox.ListInbox());
    }

    [Fact]
    public void ToTodo_RejectsItemNotInInbox_AndTrashed()
    {
        var (inbox, tasks, _) = Create();
        var normal = tasks.Add(new TaskItem { Title = "正式", TimeZoneId = "UTC" });
        Assert.Throws<ValidationException>(() => inbox.ToTodo(normal.Id));
        var item = inbox.CaptureNote("待删", "UTC");
        tasks.MoveToTrash(item.Id);
        Assert.Throws<ValidationException>(() => inbox.KeepAsNote(item.Id));
        Assert.Empty(inbox.ListInbox());
    }
}
