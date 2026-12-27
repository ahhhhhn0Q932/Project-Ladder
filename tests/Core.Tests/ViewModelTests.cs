using ProjectLadder.Core;
using ProjectLadder.Core.ViewModels;
using Xunit;

namespace ProjectLadder.Core.Tests;

public class ViewModelTests
{
    [Fact]
    public void TasksViewModel_DefaultListHidesInboxItems_AndShowsInboxCount()
    {
        var repo = new FakeRepository();
        var clock = new TestClock();
        var tasks = new TaskService(repo, clock);
        var inbox = new InboxService(repo, tasks);
        tasks.Add(new TaskItem { Title = "正式任务", TimeZoneId = "UTC", DueAt = DateTimeOffset.UtcNow.AddDays(2) });
        inbox.CaptureNote("临时点子", "UTC");
        inbox.CaptureNote("第二个点子", "UTC");

        var vm = new TasksViewModel(tasks, inbox);
        vm.Load();

        Assert.Single(vm.Tasks);
        Assert.Equal("正式任务", vm.Tasks[0].Title);
        Assert.Equal(2, vm.InboxCount);
        Assert.Equal("收集箱里有 2 条未整理", vm.InboxSummary);
    }

    [Fact]
    public void TasksViewModel_FiltersByToday_Group_AndSearch()
    {
        var repo = new FakeRepository();
        var clock = new TestClock();
        var tasks = new TaskService(repo, clock);
        var inbox = new InboxService(repo, tasks);
        var group = new Group { Name = "工作" };
        repo.InsertGroup(group);
        var todayLocal = DateOnly.FromDateTime(DateTime.Now);
        tasks.Add(new TaskItem
        {
            Title = "今天的周报",
            GroupId = group.Id,
            TimeZoneId = "UTC",
            DueAt = TimeUtil.FromLocalDate(todayLocal, TimeSpan.FromHours(12), "UTC"),
        });
        tasks.Add(new TaskItem { Title = "明天的计划", TimeZoneId = "UTC", DueAt = TimeUtil.FromLocalDate(todayLocal.AddDays(1), TimeSpan.Zero, "UTC") });

        var vm = new TasksViewModel(tasks, inbox);
        vm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.Today, Label = "今日" });
        Assert.Single(vm.Tasks);
        Assert.Equal("今日任务", vm.FilterTitle);

        vm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.Group, GroupId = group.Id, Label = "工作" });
        Assert.Single(vm.Tasks);
        Assert.Equal("工作", vm.FilterTitle);

        vm.SelectFilter(new GroupFilterOption { Kind = HomeFilterKind.All, Label = "全部" });
        Assert.Equal(2, vm.Tasks.Count);
        vm.SearchText = "计划";
        Assert.Single(vm.Tasks);
    }

    [Fact]
    public void TasksViewModel_ToggleDone_CompletesAndRemovesFromOpenList()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        var vm = new TasksViewModel(tasks, new InboxService(repo, tasks));
        var t = tasks.Add(new TaskItem { Title = "待办", TimeZoneId = "UTC" });
        vm.Load();
        Assert.True(vm.IsEmpty == false);

        vm.ToggleDone(t.Id);
        Assert.True(vm.IsEmpty);
        Assert.Equal(TaskStatus.Done, tasks.Get(t.Id)!.Status);
    }

    [Fact]
    public void InboxViewModel_Capture_ClearsInput_KeepsDrawerOpen_AndSupportsMultiLine()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        var inbox = new InboxService(repo, tasks);
        var vm = new InboxViewModel(inbox, tasks);

        vm.OpenDrawer();
        Assert.True(vm.DrawerOpen);
        vm.InputText = "点子 1\n点子 2\n点子 3";
        Assert.True(vm.CanCapture);

        Assert.True(vm.CaptureCurrentInput());
        Assert.Equal(string.Empty, vm.InputText); // 输入清空
        Assert.True(vm.DrawerOpen);               // 抽屉不关闭，方便连续收集
        Assert.Equal(3, vm.Items.Count);          // 三行拆成三条

        Assert.False(vm.CaptureCurrentInput());   // 空白输入不能收集
        Assert.True(vm.DrawerOpen);
    }

    [Fact]
    public void InboxViewModel_ProgressiveProcessing_AdvancesCard_AndRoutesToThreeDestinations()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        var inbox = new InboxService(repo, tasks);
        var a = inbox.CaptureNote("A", "UTC");
        var b = inbox.CaptureNote("B", "UTC");
        var c = inbox.CaptureNote("C", "UTC");

        var vm = new InboxViewModel(inbox, tasks);
        vm.Load();
        Assert.Equal(3, vm.RemainingCount);
        Assert.Equal(a.Id, vm.CurrentCard!.Id);

        // 跳过 A，当前变成 B
        vm.SkipCurrent();
        Assert.Equal(b.Id, vm.CurrentCard!.Id);

        // B 转待办
        vm.ToTodoCurrent();
        Assert.Equal(TaskType.Todo, tasks.Get(b.Id)!.Type);
        Assert.Equal(InboxState.Processed, tasks.Get(b.Id)!.InboxState);
        // C 留笔记
        vm.KeepNoteCurrent();
        Assert.Equal(TaskType.Note, tasks.Get(c.Id)!.Type);
        Assert.Equal(InboxState.Processed, tasks.Get(c.Id)!.InboxState);
        // 当前回到被跳过的 A，A 丢弃
        Assert.Equal(a.Id, vm.CurrentCard!.Id);
        vm.DiscardCurrent();

        Assert.Equal(TaskStatus.Trashed, tasks.Get(a.Id)!.Status);
        Assert.False(vm.HasCurrentCard);
        Assert.Equal(0, vm.RemainingCount);
    }

    [Fact]
    public void QuadrantViewModel_GroupsByImportance_AndSetImportanceMovesItem()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        var vm = new QuadrantViewModel(tasks);
        var t1 = tasks.Add(new TaskItem { Title = "I", Importance = Importance.I, TimeZoneId = "UTC" });
        tasks.Add(new TaskItem { Title = "II", Importance = Importance.II, TimeZoneId = "UTC" });
        vm.Load();

        Assert.Single(vm.Quadrants[0].Items);
        Assert.Single(vm.Quadrants[1].Items);

        vm.SetImportance(t1.Id, Importance.III);
        vm.Load();
        Assert.Empty(vm.Quadrants[0].Items);
        Assert.Single(vm.Quadrants[2].Items);
    }

    [Fact]
    public void TrashViewModel_RestoreAndPurge_WorkOnTrashedTasks()
    {
        var repo = new FakeRepository();
        var tasks = new TaskService(repo, new TestClock());
        var t = tasks.Add(new TaskItem { Title = "误删的", TimeZoneId = "UTC" });
        tasks.MoveToTrash(t.Id);

        var vm = new TrashViewModel(tasks);
        vm.Load();
        Assert.Single(vm.Items);

        vm.Restore(t.Id);
        Assert.Empty(vm.Items);
        Assert.Equal(TaskStatus.Open, tasks.Get(t.Id)!.Status);

        tasks.MoveToTrash(t.Id);
        vm.Load();
        vm.Purge(t.Id);
        Assert.Null(tasks.Get(t.Id));
    }
}
