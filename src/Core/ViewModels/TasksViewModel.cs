using System.Collections.ObjectModel;
using System.Windows.Input;

namespace ProjectLadder.Core.ViewModels;

/// <summary>主页任务列表用的行模型（纯展示数据，颜色之外带文字与图形标记）。</summary>
public sealed class TaskRowViewModel
{
    public required TaskItem Task { get; init; }

    public string Id => Task.Id;
    public string Title => Task.Title;
    public string StatusMarker => ImportanceInfo.Marker(Task.Status);
    public bool IsDone => Task.Status == TaskStatus.Done;
    public string ImportanceText => $"{Task.Importance.Roman()} {Task.Importance.Marker()}";
    public string ImportanceLabel => Task.Importance.Label();
    public string TypeBadge => Task.Type == TaskType.Note ? "笔记" : string.Empty;
    public string GroupName { get; init; } = "无分组";
    public string DueText { get; private set; } = "无截止日期";

    public static TaskRowViewModel From(TaskItem task, string groupName)
    {
        var vm = new TaskRowViewModel { Task = task, GroupName = groupName };
        if (task.DueAt is { } due)
        {
            var local = TimeUtil.InZone(due, task.TimeZoneId);
            vm.DueText = task.IsAllDay
                ? local.ToString("MM-dd 全天")
                : local.ToString("MM-dd HH:mm");
        }
        else if (task.StartAt is { } start)
        {
            vm.DueText = "计划 " + TimeUtil.InZone(start, task.TimeZoneId).ToString("MM-dd HH:mm");
        }

        return vm;
    }
}

public enum HomeFilterKind
{
    All = 0,
    Today = 1,
    Group = 2,
    Ungrouped = 3,
}

public sealed class GroupFilterOption
{
    public string? GroupId { get; init; }
    public string Label { get; init; } = string.Empty;
    public HomeFilterKind Kind { get; init; }
}

/// <summary>主页任务列表 ViewModel：筛选、搜索、完成、移入回收站、收集箱未整理计数。</summary>
public sealed class TasksViewModel : ObservableObject
{
    private readonly TaskService _tasks;
    private readonly InboxService _inbox;

    public TasksViewModel(TaskService tasks, InboxService inbox)
    {
        _tasks = tasks;
        _inbox = inbox;
        LoadCommand = new RelayCommand(Load);
        RefreshCommand = new RelayCommand(Load);
        ToggleDoneCommand = new RelayCommand<string>(ToggleDone);
        MoveToTrashCommand = new RelayCommand<string>(MoveToTrash);
        MoveToGroupCommand = new RelayCommand<(string TaskId, string? GroupId)>(p => MoveToGroup(p.TaskId, p.GroupId));
        SetFilterCommand = new RelayCommand<GroupFilterOption>(SelectFilter);
    }

    public ObservableCollection<TaskRowViewModel> Tasks { get; } = new();
    public ObservableCollection<GroupFilterOption> Filters { get; } = new();
    public ICommand LoadCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ToggleDoneCommand { get; }
    public ICommand MoveToTrashCommand { get; }
    public ICommand MoveToGroupCommand { get; }
    public ICommand SetFilterCommand { get; }

    public HomeFilterKind CurrentKind { get; private set; } = HomeFilterKind.All;
    public string? CurrentGroupId { get; private set; }

    private string _filterTitle = "全部任务";
    public string FilterTitle
    {
        get => _filterTitle;
        private set => SetProperty(ref _filterTitle, value);
    }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                Load();
            }
        }
    }

    private int _inboxCount;
    public int InboxCount
    {
        get => _inboxCount;
        private set
        {
            if (SetProperty(ref _inboxCount, value))
            {
                OnPropertyChanged(nameof(InboxSummary));
            }
        }
    }

    public string InboxSummary => InboxCount > 0 ? $"收集箱里有 {InboxCount} 条未整理" : "收集箱是空的";
    public bool HasInboxItems => InboxCount > 0;
    public bool IsEmpty => Tasks.Count == 0;

    public void Load()
    {
        var groups = _tasks.ListGroups();
        var groupNames = groups.ToDictionary(g => g.Id, g => g.Name);

        var filterList = new List<GroupFilterOption>
        {
            new() { Kind = HomeFilterKind.All, Label = "全部" },
            new() { Kind = HomeFilterKind.Today, Label = "今日" },
            new() { Kind = HomeFilterKind.Ungrouped, Label = "无分组" },
        };
        filterList.AddRange(groups.Select(g => new GroupFilterOption { Kind = HomeFilterKind.Group, GroupId = g.Id, Label = g.Name }));
        ReplaceItems(Filters, filterList);

        var query = new TaskQuery { Status = TaskStatus.Open, IncludeInbox = false };
        var title = "全部任务";
        switch (CurrentKind)
        {
            case HomeFilterKind.Today:
                query.LocalDate = DateOnly.FromDateTime(DateTime.Now);
                title = "今日任务";
                break;
            case HomeFilterKind.Group when CurrentGroupId is not null:
                query.GroupId = CurrentGroupId;
                title = groupNames.TryGetValue(CurrentGroupId, out var gn) ? gn : "分组";
                break;
            case HomeFilterKind.Ungrouped:
                query.UngroupedOnly = true;
                title = "无分组";
                break;
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            query.SearchText = SearchText;
        }

        var items = _tasks.List(query)
            .Select(t => TaskRowViewModel.From(t, t.GroupId is not null && groupNames.TryGetValue(t.GroupId, out var n) ? n : "无分组"))
            .ToList();
        ReplaceItems(Tasks, items);
        FilterTitle = title;
        InboxCount = _inbox.CountInbox();
        OnPropertyChanged(nameof(HasInboxItems));
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void SelectFilter(GroupFilterOption? option)
    {
        if (option is null)
        {
            return;
        }

        CurrentKind = option.Kind;
        CurrentGroupId = option.GroupId;
        Load();
    }

    public void ToggleDone(string? taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId))
        {
            return;
        }

        var task = _tasks.Get(taskId);
        if (task is null)
        {
            return;
        }

        if (task.Status == TaskStatus.Done)
        {
            _tasks.Reopen(taskId);
        }
        else
        {
            _tasks.Complete(taskId);
        }

        Load();
    }

    public void MoveToTrash(string? taskId)
    {
        if (!string.IsNullOrWhiteSpace(taskId))
        {
            _tasks.MoveToTrash(taskId);
            Load();
        }
    }

    public void MoveToGroup(string taskId, string? groupId)
    {
        _tasks.MoveToGroup(taskId, groupId);
        Load();
    }
}
