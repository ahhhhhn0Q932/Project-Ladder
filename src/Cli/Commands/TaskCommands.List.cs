using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>查询与详情 相关命令（partial Program 的一部分）。</summary>
internal static partial class Program
{
    // ---------- list / show ----------

    private static int CmdList(LadderApp app, Args args)
    {
        var query = new TaskQuery();
        if (args.Has("trash"))
        {
            query.Status = TaskStatus.Trashed;
        }
        else if (args.Has("all"))
        {
            query.Status = null;
        }
        else if (args.Has("done"))
        {
            query.Status = TaskStatus.Done;
        }
        else
        {
            query.Status = TaskStatus.Open;
        }

        if (args.Get("group") is { } groupRef)
        {
            query.GroupId = ResolveGroupId(app, groupRef);
        }
        else if (args.Has("ungrouped"))
        {
            query.UngroupedOnly = true;
        }

        if (args.Get("quadrant") is { } qText)
        {
            if (!Enum.TryParse<Quadrant>(qText, true, out var quadrant))
            {
                throw new ValidationException(new[] { "象限参数只能是 1–4 或 UrgentImportant / ImportantNotUrgent / UrgentNotImportant / NotUrgentNotImportant。" });
            }

            query.Quadrant = quadrant;
        }

        if (args.Get("search") is { } search)
        {
            query.SearchText = search;
        }

        if (args.Has("today"))
        {
            query.LocalDate = DateOnly.FromDateTime(DateTime.Now);
        }

        query.IncludeNotes = !args.Has("no-notes");

        var groups = app.Tasks.ListGroups().ToDictionary(g => g.Id, g => g.Name);
        var tasks = app.Tasks.List(query);
        if (tasks.Count == 0)
        {
            Console.WriteLine("（没有符合条件的任务）");
            return 0;
        }

        Console.WriteLine($"{"状态",-4} {"重要性",-6} {"截止",-16} {"分组",-10} 标题 / ID");
        foreach (var task in tasks)
        {
            var group = task.GroupId is not null && groups.TryGetValue(task.GroupId, out var name) ? name : "无分组";
            var due = task.DueAt is null ? "—" : FormatTime(task.DueAt.Value, task.TimeZoneId);
            var title = task.Title + (task.Type == TaskType.Note ? " [笔记]" : string.Empty)
                + (task.RepeatRule is null ? string.Empty : " [重复]");
            Console.WriteLine($"{ImportanceInfo.Marker(task.Status),-4} {task.Importance.Roman(),-6} {due,-16} {group,-10} {title}  ({task.Id})");
        }

        return 0;
    }

    private static int CmdShow(LadderApp app, List<string> rest)
    {
        var id = RequireId(rest, "show");
        var task = app.Tasks.Get(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}" });
        PrintTask(app, task);
        return 0;
    }

    private static void PrintTask(LadderApp app, TaskItem task)
    {
        var group = task.GroupId is null ? "无分组"
            : app.Repository.GetGroup(task.GroupId)?.Name ?? "(分组已不存在)";
        Console.WriteLine($"ID：        {task.Id}");
        Console.WriteLine($"标题：      {task.Title}");
        Console.WriteLine($"类型：      {(task.Type == TaskType.Todo ? "待办" : "笔记")}");
        Console.WriteLine($"状态：      {StatusName(task.Status)}");
        Console.WriteLine($"重要性：    {task.Importance.Label()}（颜色辅助：{task.Importance.ColorName()}，标记 {task.Importance.Marker()}）");
        Console.WriteLine($"四象限：    {task.Quadrant.Label()}");
        Console.WriteLine($"分组：      {group}");
        Console.WriteLine($"时区：      {task.TimeZoneId}");
        Console.WriteLine($"开始时间：  {(task.StartAt is null ? "未设置" : FormatTime(task.StartAt.Value, task.TimeZoneId))}");
        Console.WriteLine($"截止时间：  {(task.DueAt is null ? "未设置" : FormatTime(task.DueAt.Value, task.TimeZoneId))}{(task.IsAllDay ? "（全天）" : string.Empty)}");
        Console.WriteLine($"提醒时间：  {(task.RemindAt is null ? "未设置" : FormatTime(task.RemindAt.Value, task.TimeZoneId))}");
        Console.WriteLine($"持续时间：  {(task.DurationMinutes is null ? "未设置" : task.DurationMinutes + " 分钟")}");
        Console.WriteLine($"重复规则：  {task.RepeatRule?.ToJson() ?? "不重复"}{(task.RepeatSeriesId is null ? string.Empty : $"（系列 {task.RepeatSeriesId}）")}");
        Console.WriteLine($"前置任务：  {task.PredecessorId ?? "无"}");
        Console.WriteLine($"创建时间：  {FormatTime(task.CreatedAt, task.TimeZoneId)}");
        Console.WriteLine($"修改时间：  {FormatTime(task.UpdatedAt, task.TimeZoneId)}");
        if (task.CompletedAt is { } completed)
        {
            Console.WriteLine($"完成时间：  {FormatTime(completed, task.TimeZoneId)}");
        }

        if (task.DeletedAt is { } deleted)
        {
            Console.WriteLine($"删除时间：  {FormatTime(deleted, task.TimeZoneId)}");
        }

        if (!string.IsNullOrEmpty(task.Notes))
        {
            Console.WriteLine("笔记：");
            Console.WriteLine(task.Notes);
        }
    }
}
