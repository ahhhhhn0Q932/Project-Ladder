using System.Collections.ObjectModel;
using System.Windows.Input;

namespace ProjectLadder.Core.ViewModels;

public sealed class QuadrantColumnViewModel
{
    public required Quadrant Quadrant { get; init; }
    public required string Title { get; init; }
    public ObservableCollection<TaskRowViewModel> Items { get; } = new();
}

/// <summary>四象限视图：按重要性显式映射的四象限分组展示，可完成或切换重要性。</summary>
public sealed class QuadrantViewModel : ObservableObject
{
    private readonly TaskService _tasks;
    public QuadrantViewModel(TaskService tasks)
    {
        _tasks = tasks;
        LoadCommand = new RelayCommand(Load);
        Quadrants = new ObservableCollection<QuadrantColumnViewModel>
        {
            new() { Quadrant = Quadrant.UrgentImportant, Title = "I 紧急且重要 (!!)" },
            new() { Quadrant = Quadrant.ImportantNotUrgent, Title = "II 重要不紧急 (!)" },
            new() { Quadrant = Quadrant.UrgentNotImportant, Title = "III 紧急不重要 (>)" },
            new() { Quadrant = Quadrant.NotUrgentNotImportant, Title = "IV 不紧急不重要 (-)" },
        };
    }

    public ObservableCollection<QuadrantColumnViewModel> Quadrants { get; }
    public ICommand LoadCommand { get; }

    public void Load()
    {
        var groups = _tasks.ListGroups().ToDictionary(g => g.Id, g => g.Name);
        foreach (var col in Quadrants)
        {
            var items = _tasks.List(new TaskQuery
                {
                    Status = TaskStatus.Open,
                    Quadrant = col.Quadrant,
                    IncludeInbox = false,
                })
                .Select(t => TaskRowViewModel.From(t, t.GroupId is not null && groups.TryGetValue(t.GroupId, out var n) ? n : "无分组"))
                .ToList();
            ReplaceItems(col.Items, items);
        }
    }

    public void Complete(string taskId) => _tasks.Complete(taskId);
    public void SetImportance(string taskId, Importance importance)
    {
        var task = _tasks.Get(taskId);
        if (task is null) return;
        task.Importance = importance;
        _tasks.Update(task);
    }
}

/// <summary>回收站 ViewModel：列出已软删除任务，支持恢复或永久删除（30 天过期清理）。</summary>
public sealed class TrashViewModel : ObservableObject
{
    private readonly TaskService _tasks;
    public TrashViewModel(TaskService tasks) => _tasks = tasks;

    public ObservableCollection<TaskRowViewModel> Items { get; } = new();
    public bool IsEmpty => Items.Count == 0;

    public void Load()
    {
        var groups = _tasks.ListGroups().ToDictionary(g => g.Id, g => g.Name);
        var list = _tasks.List(new TaskQuery { Status = TaskStatus.Trashed, IncludeInbox = true })
            .OrderByDescending(t => t.DeletedAt)
            .Select(t => TaskRowViewModel.From(t, t.GroupId is not null && groups.TryGetValue(t.GroupId, out var n) ? n : "无分组"))
            .ToList();
        ReplaceItems(Items, list);
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void Restore(string id)
    {
        _tasks.Restore(id);
        Load();
    }

    public void Purge(string id)
    {
        _tasks.Purge(id);
        Load();
    }

    public int PurgeExpired()
    {
        var n = _tasks.PurgeExpiredTrash(TimeSpan.FromDays(30));
        Load();
        return n;
    }
}
