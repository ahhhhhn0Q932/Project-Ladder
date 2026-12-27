using System.Collections.ObjectModel;
using System.Windows.Input;

namespace ProjectLadder.Core.ViewModels;

/// <summary>收集箱条目卡片（展示标题与原文）。</summary>
public sealed class InboxCardViewModel
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Notes { get; init; }
    public required string TimeText { get; init; }
}

/// <summary>
/// 收集箱 ViewModel：
/// 1) 抽屉快速收集（存入后清空输入但不关闭，支持连续收集）；
/// 2) 整理模式逐条处理（转待办 / 留作笔记 / 删除 / 跳过），处理完自动前进到下一条。
/// </summary>
public sealed class InboxViewModel : ObservableObject
{
    private readonly InboxService _inbox;
    private readonly TaskService _tasks;

    public InboxViewModel(InboxService inbox, TaskService tasks)
    {
        _inbox = inbox;
        _tasks = tasks;
        CaptureCommand = new RelayCommand(() => CaptureCurrentInput(), () => !string.IsNullOrWhiteSpace(InputText));
        ToTodoCommand = new RelayCommand(ToTodoCurrent);
        KeepNoteCommand = new RelayCommand(KeepNoteCurrent);
        DiscardCommand = new RelayCommand(DiscardCurrent);
        SkipCommand = new RelayCommand(SkipCurrent);
        LoadCommand = new RelayCommand(Load);
    }

    public ICommand CaptureCommand { get; }
    public ICommand ToTodoCommand { get; }
    public ICommand KeepNoteCommand { get; }
    public ICommand DiscardCommand { get; }
    public ICommand SkipCommand { get; }
    public ICommand LoadCommand { get; }

    public ObservableCollection<InboxCardViewModel> Items { get; } = new();

    private string _inputText = string.Empty;
    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetProperty(ref _inputText, value))
            {
                OnPropertyChanged(nameof(CanCapture));
            }
        }
    }

    public bool CanCapture => !string.IsNullOrWhiteSpace(InputText);

    private string _feedback = string.Empty;
    public string Feedback
    {
        get => _feedback;
        private set => SetProperty(ref _feedback, value);
    }

    private bool _drawerOpen;
    public bool DrawerOpen
    {
        get => _drawerOpen;
        set => SetProperty(ref _drawerOpen, value);
    }

    public int RemainingCount => Items.Count;

    /// <summary>当前待整理的条目（跳过只是移到队尾，不会隐藏，处理完其他条目后自动轮回到它）。</summary>
    public InboxCardViewModel? CurrentCard
    {
        get
        {
            _skipIds.RemoveWhere(id => Items.All(i => i.Id != id));
            return Items.FirstOrDefault(i => !_skipIds.Contains(i.Id)) ?? Items.FirstOrDefault();
        }
    }

    private readonly HashSet<string> _skipIds = new();

    public bool HasCurrentCard => CurrentCard is not null;
    public bool IsListEmpty => Items.Count == 0;

    public void Load()
    {
        var all = _inbox.ListInbox()
            .OrderBy(t => t.CreatedAt)
            .Select(t => new InboxCardViewModel
            {
                Id = t.Id,
                Title = t.Title,
                Notes = t.Notes,
                TimeText = TimeUtil.InZone(t.CreatedAt, t.TimeZoneId).ToString("MM-dd HH:mm"),
            })
            .ToList();
        ReplaceItems(Items, all);
        RefreshState();
    }

    public void OpenDrawer()
    {
        InputText = string.Empty;
        Feedback = string.Empty;
        DrawerOpen = true;
    }

    public void CloseDrawer() => DrawerOpen = false;

    /// <summary>存入收集箱：支持一次输入多行按行拆条；成功后清空输入但保持抽屉打开（连续收集）。</summary>
    public bool CaptureCurrentInput()
    {
        if (string.IsNullOrWhiteSpace(InputText))
        {
            Feedback = "先写点什么再存吧";
            return false;
        }

        var lines = InputText.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        foreach (var line in lines)
        {
            _inbox.CaptureNote(line);
        }

        Feedback = $"已收进收集箱（这次 {lines.Count} 条），还可以继续写";
        InputText = string.Empty; // 保持 DrawerOpen = true，不关闭抽屉
        OnPropertyChanged(nameof(CanCapture));
        Load();
        // 抽屉打开时 Load 也会刷收集箱列表，反馈文字保留给用户确认
        OnPropertyChanged(nameof(Feedback));
        return true;
    }

    public void ToTodoCurrent() => ProcessCurrent(id => _inbox.ToTodo(id), "已转为待办");
    public void KeepNoteCurrent() => ProcessCurrent(id => _inbox.KeepAsNote(id), "已保留为笔记");
    public void DiscardCurrent() => ProcessCurrent(id => { _tasks.MoveToTrash(id); }, "已丢进回收站");

    public void SkipCurrent()
    {
        if (CurrentCard is not null)
        {
            _skipIds.Add(CurrentCard.Id);
        }

        RefreshState();
    }

    private void ProcessCurrent(Action<string> action, string message)
    {
        var card = CurrentCard;
        if (card is null)
        {
            Feedback = "收集箱已经整理完了";
            RefreshState();
            return;
        }

        action(card.Id);
        _skipIds.Remove(card.Id);
        Feedback = message;
        Load();
        RefreshState();
    }

    private void RefreshState()
    {
        OnPropertyChanged(nameof(CurrentCard));
        OnPropertyChanged(nameof(HasCurrentCard));
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(RemainingCount));
    }
}
