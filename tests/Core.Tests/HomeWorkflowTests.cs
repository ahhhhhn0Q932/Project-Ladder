using ProjectLadder.Core.ViewModels;

namespace ProjectLadder.Core.Tests;

public class HomeWorkflowTests
{
    private readonly FakeRepository _repo = new();
    private readonly TaskService _tasks;
    private readonly InboxService _inbox;
    private readonly TasksViewModel _home;

    public HomeWorkflowTests()
    {
        _tasks = new TaskService(_repo, new TestClock());
        _inbox = new InboxService(_repo, _tasks);
        _home = new TasksViewModel(_tasks, _inbox);
    }

    [Fact]
    public void CompletedFilter_CanReopenAndDoesNotLeakOtherStatuses()
    {
        var done = _tasks.Add(new TaskItem { Title = "完成" });
        _tasks.Add(new TaskItem { Title = "待处理" });
        _tasks.Add(new TaskItem { Title = "已归档", Status = TaskStatus.Archived });
        _tasks.MoveToTrash(_tasks.Add(new TaskItem { Title = "已删除" }).Id);
        _inbox.CaptureNote("想法");
        _home.Load();
        _home.ToggleDone(done.Id);
        Assert.Equal("待处理", Assert.Single(_home.Tasks).Title);

        _home.SelectFilter(_home.Filters.Single(f => f.Kind == HomeFilterKind.Completed));
        Assert.True(Assert.Single(_home.Tasks).IsDone);
        _home.ToggleDone(done.Id);
        Assert.Empty(_home.Days);
        Assert.Equal(TaskStatus.Open, _tasks.Get(done.Id)!.Status);
        _home.SelectFilter(_home.Filters.Single(f => f.Kind == HomeFilterKind.All));
        Assert.Equal(2, _home.Tasks.Count);
    }

    [Fact]
    public void GroupedDays_PreferDueInTaskTimeZone_ThenStart_ThenUndated()
    {
        var instant = new DateTimeOffset(2026, 12, 31, 17, 30, 0, TimeSpan.Zero);
        _tasks.Add(new TaskItem { Title = "未安排" });
        _tasks.Add(new TaskItem { Title = "计划", StartAt = instant.AddHours(2), TimeZoneId = "Asia/Shanghai" });
        _tasks.Add(new TaskItem { Title = "跨年", StartAt = instant.AddDays(-1), DueAt = instant, TimeZoneId = "Asia/Shanghai" });
        _tasks.Add(new TaskItem { Title = "UTC", DueAt = instant });
        _home.Load();

        Assert.Equal(new DateOnly?[] { new(2026, 12, 31), new(2027, 1, 1), null }, _home.Days.Select(g => g.Date));
        Assert.Equal(new[] { "跨年", "计划" }, _home.Days[1].Select(r => r.Title));
        Assert.Equal("未安排", Assert.Single(_home.Days[2]).Title);
    }

    [Fact]
    public void Search_RespectsGroupAndNotes_AndClearsWithoutLosingFilter()
    {
        var group = new Group { Name = "工作" };
        _repo.InsertGroup(group);
        _tasks.Add(new TaskItem { Title = "周报", Notes = "Sprint", GroupId = group.Id });
        _tasks.Add(new TaskItem { Title = "开会", GroupId = group.Id });
        _tasks.Add(new TaskItem { Title = "Sprint" });
        _home.SearchText = "  sprint ";
        Assert.Equal(2, _home.Tasks.Count);
        _home.SelectFilter(_home.Filters.Single(f => f.GroupId == group.Id));
        Assert.Equal("周报", Assert.Single(Assert.Single(_home.Days)).Title);
        _home.SearchText = "没有匹配";
        Assert.Empty(_home.Days);
        _home.SearchText = "";
        Assert.Equal(2, _home.Tasks.Count);
        Assert.Equal(group.Id, _home.CurrentGroupId);
    }

    [Fact]
    public void TodayFilter_UsesDeviceLocalDate_NotTaskTimeZoneDate()
    {
        // 设备时区固定为 Asia/Shanghai：设备本地时间 2027-01-01 20:00（UTC 2027-01-01 12:00）。
        var deviceNow = new DateTimeOffset(2027, 1, 1, 20, 0, 0, TimeSpan.FromHours(8));
        // 任务 A：UTC 2027-01-01 02:00 截止（任务时区 UTC 本地 1 月 1 日；但在设备时区是 1 月 1 日 10:00，同属今天）
        // 任务 B：UTC 2027-01-01 18:00 截止（UTC 本地 1 月 1 日；但在设备时区是 1 月 2 日 02:00，已是明天，不应出现在今天）
        var taskA = _tasks.Add(new TaskItem
        {
            Title = "A-设备今天",
            DueAt = new DateTimeOffset(2027, 1, 1, 2, 0, 0, TimeSpan.Zero),
            TimeZoneId = "UTC",
        });
        _tasks.Add(new TaskItem
        {
            Title = "B-设备明天",
            DueAt = new DateTimeOffset(2027, 1, 1, 18, 0, 0, TimeSpan.Zero),
            TimeZoneId = "UTC",
        });

        var shanghai = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "China Standard Time" : "Asia/Shanghai");
        var vm = new TasksViewModel(_tasks, _inbox, clock: new FixedOffsetClock(deviceNow), deviceTimeZone: shanghai);
        vm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.Today, Label = "今日" });

        Assert.Equal(taskA.Id, Assert.Single(vm.Tasks).Id);
    }

    private sealed class FixedOffsetClock : IClock
    {
        private readonly DateTimeOffset _now;
        public FixedOffsetClock(DateTimeOffset now) => _now = now;
        public DateTimeOffset UtcNow => _now.ToUniversalTime();
    }

    [Fact]
    public void Inbox_DismissKeepsDraft_SaveClearsItAndHandlesMixedLineEndings()
    {
        var vm = new InboxViewModel(_inbox, _tasks);
        vm.OpenDrawer();
        vm.InputText = "第一条\r\n  \r第二条\r第三条";
        vm.CloseDrawer();
        vm.OpenDrawer();
        Assert.True(vm.CaptureCurrentInput());
        Assert.Equal(3, vm.RemainingCount);
        Assert.True(vm.DrawerOpen);
        vm.CloseDrawer();
        vm.OpenDrawer();
        Assert.Empty(vm.InputText);
    }

    [Fact]
    public void Inbox_InvalidLastLineKeepsDraft_AndRetryDoesNotDuplicateFirstLine()
    {
        var vm = new InboxViewModel(_inbox, _tasks);
        vm.OpenDrawer();
        var draft = "第一行\n" + new string('字', TaskValidator.NotesMaxLength + 1);
        vm.InputText = draft;
        Assert.False(vm.CaptureCurrentInput());
        Assert.Equal(draft, vm.InputText);
        Assert.Empty(_repo.Tasks);
        Assert.Contains("笔记", vm.Feedback);
        vm.InputText = "第一行\n修正后";
        Assert.True(vm.CaptureCurrentInput());
        Assert.Equal(2, vm.RemainingCount);
    }
}
