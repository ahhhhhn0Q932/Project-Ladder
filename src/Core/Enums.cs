namespace ProjectLadder.Core;

/// <summary>任务类型：待办 / 笔记。</summary>
public enum TaskType
{
    Todo = 0,
    Note = 1,
}

/// <summary>任务状态。删除为软删除（回收站 + 同步墓碑）。</summary>
public enum TaskStatus
{
    Open = 0,
    Done = 1,
    Archived = 2,
    Trashed = 3,
}

/// <summary>四级重要性：I 紧急且重要（红）、II 重要不紧急（黄）、III 紧急不重要（蓝）、IV 不紧急不重要（灰蓝）。</summary>
public enum Importance
{
    I = 1,
    II = 2,
    III = 3,
    IV = 4,
}

/// <summary>四象限。由 <see cref="Importance"/> 显式映射得到，不依赖日期的文字描述。</summary>
public enum Quadrant
{
    UrgentImportant = 1,
    ImportantNotUrgent = 2,
    UrgentNotImportant = 3,
    NotUrgentNotImportant = 4,
}

/// <summary>收集箱状态：普通任务为 Normal；刚收集未整理的为 Inbox；已整理移出的为 Processed。</summary>
public enum InboxState
{
    Normal = 0,
    Inbox = 1,
    Processed = 2,
}

public enum RepeatFrequency
{
    None = 0,
    Daily = 1,
    Weekly = 2,
    Monthly = 3,
    Yearly = 4,
}

public enum ReminderStatus
{
    Pending = 0,
    Fired = 1,
    Dismissed = 2,
    Cancelled = 3,
}

public enum OccurrenceStatus
{
    Pending = 0,
    Done = 1,
    Skipped = 2,
}

/// <summary>重要性 / 象限的展示信息：颜色只是辅助，必须同时提供文字或图形标记。</summary>
public static class ImportanceInfo
{
    public static Quadrant ToQuadrant(this Importance importance) => importance switch
    {
        Importance.I => Quadrant.UrgentImportant,
        Importance.II => Quadrant.ImportantNotUrgent,
        Importance.III => Quadrant.UrgentNotImportant,
        _ => Quadrant.NotUrgentNotImportant,
    };

    public static string Roman(this Importance importance) => importance switch
    {
        Importance.I => "I",
        Importance.II => "II",
        Importance.III => "III",
        _ => "IV",
    };

    public static string Label(this Importance importance) => importance switch
    {
        Importance.I => "I 紧急且重要",
        Importance.II => "II 重要不紧急",
        Importance.III => "III 紧急不重要",
        _ => "IV 不紧急不重要",
    };

    public static string ColorName(this Importance importance) => importance switch
    {
        Importance.I => "红",
        Importance.II => "黄",
        Importance.III => "蓝",
        _ => "灰蓝",
    };

    /// <summary>文字/图形标记，保证不靠颜色也能区分。</summary>
    public static string Marker(this Importance importance) => importance switch
    {
        Importance.I => "!!",
        Importance.II => "!",
        Importance.III => ">",
        _ => "-",
    };

    public static string Label(this Quadrant quadrant) => quadrant switch
    {
        Quadrant.UrgentImportant => "紧急且重要",
        Quadrant.ImportantNotUrgent => "重要不紧急",
        Quadrant.UrgentNotImportant => "紧急不重要",
        _ => "不紧急不重要",
    };

    public static string Marker(this TaskStatus status) => status switch
    {
        TaskStatus.Open => "[ ]",
        TaskStatus.Done => "[x]",
        TaskStatus.Archived => "[a]",
        _ => "[~]",
    };
}
