using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>收集箱相关命令：capture / inbox。</summary>
internal static partial class Program
{
    private static int CmdCapture(LadderApp app, Args args, List<string> rest)
    {
        var text = args.Get("text") ?? string.Join(' ', rest);
        if (string.IsNullOrWhiteSpace(text) && !Console.IsInputRedirected)
        {
            throw new ValidationException(new[] { "请提供要收集的内容，例如：ladder capture \"洗澡时的灵感\"。" });
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = Console.In.ReadToEnd();
        }

        var tz = args.Get("tz") ?? TimeZoneInfo.Local.Id;
        var lines = text.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0)
        {
            throw new ValidationException(new[] { "收集内容不能为空。" });
        }

        var items = new List<TaskItem>();
        foreach (var line in lines)
        {
            items.Add(app.Inbox.CaptureNote(line, tz));
        }

        Console.WriteLine($"已收集 {items.Count} 条到收集箱（未整理）：");
        foreach (var item in items)
        {
            Console.WriteLine($"  [{item.Id}] {item.Title}");
        }

        return 0;
    }

    private static int CmdInbox(LadderApp app, Args args, List<string> rest)
    {
        var sub = rest.Count > 0 ? rest[0].ToLowerInvariant() : "list";
        if (sub == "list" || sub == "ls")
        {
            var items = app.Inbox.ListInbox();
            if (items.Count == 0)
            {
                Console.WriteLine("收集箱是空的。想到什么随手 `ladder capture \"想法\"` 丢进来。");
                return 0;
            }

            Console.WriteLine($"收集箱（未整理 {items.Count} 条）：");
            foreach (var item in items)
            {
                var time = TimeUtil.InZone(item.CreatedAt, item.TimeZoneId).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                Console.WriteLine($"  [{item.Id}] {item.Title}  （收集于 {time}）");
            }

            Console.WriteLine("处理：ladder inbox todo <ID> 转待办 | ladder inbox keep <ID> 留作笔记 | ladder inbox rm <ID> 删除");
            return 0;
        }

        if (rest.Count < 2)
        {
            throw new ValidationException(new[] { "用法：ladder inbox todo|keep|rm <ID> [选项]" });
        }

        var id = rest[1];
        var tail = rest.Skip(2).ToList();
        switch (sub)
        {
            case "todo":
            {
                var importance = ParseImportance(args.Get("imp") ?? args.Get("importance"));
                Importance? imp = importance == Importance.IV && !args.Has("imp") && !args.Has("importance")
                    ? null : importance;
                var tz = app.Tasks.Get(id)?.TimeZoneId ?? TimeZoneInfo.Local.Id;
                var due = ParseOptionalTime(args.Get("due"), tz);
                var remind = ParseOptionalTime(args.Get("remind"), tz);
                string? groupId = args.Get("group") is { } g ? ResolveGroupId(app, g) : null;
                var task = app.Inbox.ToTodo(id, imp, due, remind, groupId);
                Console.WriteLine($"已转为正式待办：{task.Title}（重要性 {task.Importance.Roman()}）");
                return 0;
            }
            case "keep":
            {
                string? groupId = args.Get("group") is { } g ? ResolveGroupId(app, g) : null;
                var task = app.Inbox.KeepAsNote(id, groupId);
                Console.WriteLine($"已保留为笔记：{task.Title}");
                return 0;
            }
            case "rm":
            case "delete":
            {
                app.Tasks.MoveToTrash(id);
                Console.WriteLine("已从收集箱删除（移入回收站，可恢复）。");
                return 0;
            }
            default:
                Console.Error.WriteLine("未知 inbox 子命令：list / todo / keep / rm");
                return 2;
        }
    }
}
