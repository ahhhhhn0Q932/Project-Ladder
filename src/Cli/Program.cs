using System.Globalization;
using System.Text;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>命令行参数解析结果：命令 + 位置参数 + 选项（可重复）。</summary>
internal sealed class Args
{
    public List<string> Positionals { get; } = new();
    public Dictionary<string, List<string>> Options { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Has(string name) => Options.ContainsKey(name);

    public string? Get(string name)
        => Options.TryGetValue(name, out var list) && list.Count > 0 ? list[^1] : null;

    public IReadOnlyList<string> GetAll(string name)
        => Options.TryGetValue(name, out var list) ? list : Array.Empty<string>();

    public string? GetLast(params string[] names)
    {
        foreach (var name in names)
        {
            if (Options.TryGetValue(name, out var list) && list.Count > 0)
            {
                return list[^1];
            }
        }

        return null;
    }

    public static Args Parse(string[] raw)
    {
        var args = new Args();
        for (var i = 0; i < raw.Length; i++)
        {
            var token = raw[i];
            if (token.StartsWith("--", StringComparison.Ordinal) && token.Length > 2)
            {
                var body = token[2..];
                var eq = body.IndexOf('=');
                if (eq >= 0)
                {
                    AddOption(args, body[..eq], body[(eq + 1)..]);
                }
                else if (IsFlag(body))
                {
                    AddOption(args, body, "true");
                }
                else if (i + 1 < raw.Length)
                {
                    AddOption(args, body, raw[++i]);
                }
                else
                {
                    throw new ValidationException(new[] { $"选项 --{body} 缺少取值。" });
                }
            }
            else
            {
                args.Positionals.Add(token);
            }
        }

        return args;
    }

    private static void AddOption(Args args, string name, string value)
    {
        if (!args.Options.TryGetValue(name, out var list))
        {
            list = new List<string>();
            args.Options[name] = list;
        }

        list.Add(value);
    }

    private static bool IsFlag(string name) => name.ToLowerInvariant() is
        "all" or "today" or "trash" or "done" or "open" or "force" or "yes" or "dry-run" or "all-day"
        or "ungrouped" or "no-notes" or "help" or "version" or "verbose" or "csv" or "json";
}

internal static class Program
{
    private static readonly string[] ImportanceNames = { "", "I", "II", "III", "IV" };

    private static int Main(string[] argv)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var args = Args.Parse(argv);
            if (args.Positionals.Count == 0 || args.Has("help") || args.Has("h"))
            {
                PrintHelp();
                return 0;
            }

            if (args.Has("version"))
            {
                Console.WriteLine("Project-Ladder 0.1.0 (阶段 1 本地 MVP)");
                return 0;
            }

            var command = args.Positionals[0].ToLowerInvariant();
            var rest = args.Positionals.Skip(1).ToList();
            var dbPath = ResolveDb(args.Get("db"));
            using var app = new LadderApp(dbPath);

            switch (command)
            {
                case "init":
                    Console.WriteLine($"数据库已就绪：{app.DatabasePath}");
                    return 0;
                case "add":
                    return CmdAdd(app, args, rest);
                case "list":
                    return CmdList(app, args);
                case "show":
                    return CmdShow(app, rest);
                case "done":
                    return CmdDone(app, rest, args);
                case "undo":
                    return CmdUndo(app, rest);
                case "rm":
                case "delete":
                    return CmdTrash(app, rest);
                case "restore":
                    return CmdRestore(app, rest);
                case "purge":
                    return CmdPurge(app, rest, args);
                case "trash":
                    return CmdTrashList(app, args);
                case "group":
                    return CmdGroup(app, args, rest);
                case "export":
                    return CmdExport(app, args, rest);
                case "import":
                    return CmdImport(app, args, rest);
                case "backup":
                    return CmdBackup(app, args, rest);
                case "restore-db":
                    return CmdRestoreDb(app, args, rest);
                default:
                    Console.Error.WriteLine($"未知命令：{command}。用 --help 查看帮助。");
                    return 2;
            }
        }
        catch (ValidationException ex)
        {
            Console.Error.WriteLine("校验失败：");
            foreach (var error in ex.Errors)
            {
                Console.Error.WriteLine("  - " + error);
            }

            return 1;
        }
        catch (Exception ex) when (ex is LadderException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("错误：" + ex.Message);
            return 1;
        }
    }

    private static string ResolveDb(string? explicitDb)
    {
        if (!string.IsNullOrWhiteSpace(explicitDb))
        {
            return explicitDb;
        }

        var env = Environment.GetEnvironmentVariable("LADDER_DB");
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(home))
        {
            home = Environment.GetEnvironmentVariable("HOME") ?? ".";
        }

        return Path.Combine(home, "project-ladder", "ladder.sqlite");
    }

    // ---------- add ----------

    private static int CmdAdd(LadderApp app, Args args, List<string> rest)
    {
        var title = args.Get("title") ?? rest.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ValidationException(new[] { "请提供任务标题，例如：ladder add \"买牛奶\" --due \"2026-12-19 18:00\"。" });
        }

        var task = new TaskItem
        {
            Title = title,
            Type = ParseType(args.Get("type")),
            Importance = ParseImportance(args.Get("imp") ?? args.Get("importance")),
            TimeZoneId = args.Get("tz") ?? TimeZoneInfo.Local.Id,
            Notes = args.Get("notes") ?? string.Empty,
            IsAllDay = args.Has("all-day"),
        };

        var groupRef = args.Get("group");
        if (!string.IsNullOrWhiteSpace(groupRef))
        {
            task.GroupId = ResolveGroupId(app, groupRef);
        }

        var start = ParseOptionalTime(args.Get("start"), task.TimeZoneId);
        var due = ParseOptionalTime(args.Get("due"), task.TimeZoneId);
        var remind = ParseOptionalTime(args.Get("remind"), task.TimeZoneId);
        task.StartAt = start;
        task.DueAt = due;
        task.RemindAt = remind;

        if (args.Get("duration") is { } durText)
        {
            if (!int.TryParse(durText, out var dur) || dur < 1)
            {
                throw new ValidationException(new[] { "持续时间必须是正整数（分钟）。" });
            }

            task.DurationMinutes = dur;
        }

        if (args.Get("repeat") is { } repeatText)
        {
            if (!RepeatRule.TryParse(repeatText, out var rule, out var error))
            {
                throw new ValidationException(new[] { error! });
            }

            task.RepeatRule = rule;
        }

        if (task.IsAllDay)
        {
            // --all-day 需要给 --date 或 --due 的日期部分。
            var dateSource = args.Get("date") ?? args.Get("due");
            if (dateSource is null)
            {
                throw new ValidationException(new[] { "全天任务请同时提供 --date 2026-12-19 或 --due 的日期部分。" });
            }

            var date = ParseDateOnly(dateSource, task.TimeZoneId);
            LadderApp.ApplyAllDay(task, date);
        }

        app.Tasks.Add(task);
        Console.WriteLine($"已新增[{task.Id}] {task.Title}");
        return 0;
    }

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

    // ---------- complete / reopen / trash ----------

    private static int CmdDone(LadderApp app, List<string> rest, Args args)
    {
        var id = RequireId(rest, "done");
        var task = app.Tasks.Complete(id, force: args.Has("force"));
        Console.WriteLine($"已完成：{task.Title}");
        return 0;
    }

    private static int CmdUndo(LadderApp app, List<string> rest)
    {
        var id = RequireId(rest, "undo");
        var task = app.Tasks.Reopen(id);
        Console.WriteLine($"已恢复为未完成：{task.Title}");
        return 0;
    }

    private static int CmdTrash(LadderApp app, List<string> rest)
    {
        var id = RequireId(rest, "rm");
        var deletedAt = app.Tasks.MoveToTrash(id);
        Console.WriteLine($"已移入回收站（{deletedAt:yyyy-MM-dd HH:mm} UTC），可用 ladder restore {id} 恢复。");
        return 0;
    }

    private static int CmdRestore(LadderApp app, List<string> rest)
    {
        var id = RequireId(rest, "restore");
        var task = app.Tasks.Restore(id);
        Console.WriteLine($"已恢复：{task.Title}");
        return 0;
    }

    private static int CmdPurge(LadderApp app, List<string> rest, Args args)
    {
        var id = RequireId(rest, "purge");
        var task = app.Tasks.Get(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}" });
        if (!args.Has("yes"))
        {
            Console.Error.WriteLine($"永久删除不可恢复：{task.Title}。确认请加 --yes。");
            return 1;
        }

        var removed = app.Tasks.Purge(id);
        Console.WriteLine(removed ? $"已永久删除：{task.Title}" : "任务不存在。");
        return 0;
    }

    private static int CmdTrashList(LadderApp app, Args args)
    {
        if (args.Has("purge-expired"))
        {
            var removed = app.Tasks.PurgeExpiredTrash(TimeSpan.FromDays(30));
            Console.WriteLine($"已清理超过 30 天的回收站任务：{removed} 条。");
            return 0;
        }

        return CmdList(app, MergeArgs(args, "--trash"));
    }

    private static Args MergeArgs(Args args, string flag)
    {
        if (!args.Options.ContainsKey(flag.TrimStart('-')))
        {
            args.Options[flag.TrimStart('-')] = new List<string> { "true" };
        }

        return args;
    }

    // ---------- groups ----------

    private static int CmdGroup(LadderApp app, Args args, List<string> rest)
    {
        var sub = rest.Count > 0 ? rest[0].ToLowerInvariant() : "list";
        var tail = rest.Skip(1).ToList();
        switch (sub)
        {
            case "list":
            {
                var groups = app.Tasks.ListGroups();
                if (groups.Count == 0)
                {
                    Console.WriteLine("（还没有分组）");
                    return 0;
                }

                var counts = app.Tasks.List(new TaskQuery { Status = null })
                    .GroupBy(t => t.GroupId ?? string.Empty)
                    .ToDictionary(g => g.Key, g => g.Count());
                foreach (var group in groups)
                {
                    Console.WriteLine($"{group.Name}  ({group.Id})  任务数 {(counts.TryGetValue(group.Id, out var c) ? c : 0)}");
                }

                return 0;
            }
            case "add":
            {
                var name = args.Get("name") ?? tail.FirstOrDefault();
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new ValidationException(new[] { "请提供分组名，例如：ladder group add 工作。" });
                }

                var group = app.AddGroup(name, args.Get("color"));
                Console.WriteLine($"已新增分组：{group.Name}  ({group.Id})");
                return 0;
            }
            case "rename":
            {
                if (tail.Count < 2)
                {
                    throw new ValidationException(new[] { "用法：ladder group rename <分组名或ID> <新名字>" });
                }

                var group = app.RenameGroup(ResolveGroupId(app, tail[0]), tail[1]);
                Console.WriteLine($"已重命名分组：{group.Name}");
                return 0;
            }
            case "rm":
            case "delete":
            {
                if (tail.Count < 1)
                {
                    throw new ValidationException(new[] { "用法：ladder group rm <分组名或ID>" });
                }

                var group = app.Repository.GetGroup(ResolveGroupId(app, tail[0]));
                var removed = app.DeleteGroup(group!.Id);
                Console.WriteLine(removed ? $"已删除分组：{group.Name}（组内任务变为无分组，未删除）" : "分组不存在。");
                return 0;
            }
            default:
                Console.Error.WriteLine("未知 group 子命令：list / add / rename / rm");
                return 2;
        }
    }

    // ---------- export / import / backup ----------

    private static int CmdExport(LadderApp app, Args args, List<string> rest)
    {
        if (rest.Count < 1)
        {
            throw new ValidationException(new[] { "用法：ladder export <文件路径.json>" });
        }

        app.Backups.ExportJson(rest[0]);
        var count = app.Backups.Export().Tasks.Count;
        Console.WriteLine($"已导出 {count} 条任务到 {Path.GetFullPath(rest[0])}");
        return 0;
    }

    private static int CmdImport(LadderApp app, Args args, List<string> rest)
    {
        if (rest.Count < 1)
        {
            throw new ValidationException(new[] { "用法：ladder import <文件路径.json> [--mode merge|replace] [--dry-run]" });
        }

        var json = File.ReadAllText(rest[0]);
        var data = BackupService.ParseJson(json);
        var modeText = (args.Get("mode") ?? "merge").ToLowerInvariant();
        var mode = modeText switch
        {
            "merge" => ImportMode.Merge,
            "replace" or "overwrite" => ImportMode.Replace,
            _ => throw new ValidationException(new[] { "导入模式只能是 merge（合并）或 replace（覆盖）。" }),
        };

        var preflight = app.Backups.Preflight(data, mode);
        Console.WriteLine($"导入预检（{(mode == ImportMode.Merge ? "合并" : "覆盖")}）：{preflight.GroupCount} 个分组，{preflight.TaskCount} 条任务。");
        if (mode == ImportMode.Merge)
        {
            Console.WriteLine($"预计写入或更新 {preflight.NewCount} 条，保留本地较新的 {preflight.KeptLocalCount} 条。");
        }
        else
        {
            Console.WriteLine("覆盖模式会清空本地现有任务与分组（导入前会自动备份数据库）。");
        }

        if (!preflight.IsValid)
        {
            Console.Error.WriteLine("预检未通过：");
            foreach (var error in preflight.Errors)
            {
                Console.Error.WriteLine("  - " + error);
            }

            return 1;
        }

        if (args.Has("dry-run"))
        {
            Console.WriteLine("（仅预检，未写入数据。去掉 --dry-run 执行导入。）");
            return 0;
        }

        var backupDir = args.Get("backup-dir")
            ?? Path.Combine(Path.GetDirectoryName(app.DatabasePath)!, "backups");
        var result = app.Backups.Import(data, mode, backupDir);
        Console.WriteLine($"导入完成：分组 {result.GroupsImported} 个，任务 {result.TasksImported} 条，跳过 {result.TasksSkipped} 条。");
        if (result.BackupPath is not null)
        {
            Console.WriteLine($"导入前备份：{result.BackupPath}");
        }

        return 0;
    }

    private static int CmdBackup(LadderApp app, Args args, List<string> rest)
    {
        if (rest.Count < 1)
        {
            throw new ValidationException(new[] { "用法：ladder backup <目标.sqlite>" });
        }

        app.Backups.BackupDatabase(rest[0]);
        Console.WriteLine($"已备份数据库到 {Path.GetFullPath(rest[0])}");
        return 0;
    }

    private static int CmdRestoreDb(LadderApp app, Args args, List<string> rest)
    {
        if (rest.Count < 1)
        {
            throw new ValidationException(new[] { "用法：ladder restore-db <备份.sqlite> --yes" });
        }

        if (!args.Has("yes"))
        {
            Console.Error.WriteLine("恢复数据库会覆盖当前全部数据。请先备份，再加 --yes 确认。");
            return 1;
        }

        var safety = Path.Combine(Path.GetDirectoryName(app.DatabasePath)!, "backups", $"pre-restore-{DateTime.Now:yyyyMMdd-HHmmss}.sqlite");
        app.Backups.RestoreDatabase(rest[0], safety);
        Console.WriteLine($"已从 {Path.GetFullPath(rest[0])} 恢复；恢复前副本：{safety}");
        return 0;
    }

    // ---------- helpers ----------

    private static string RequireId(List<string> rest, string command)
    {
        if (rest.Count < 1 || string.IsNullOrWhiteSpace(rest[0]))
        {
            throw new ValidationException(new[] { $"用法：ladder {command} <任务ID>" });
        }

        return rest[0];
    }

    private static string ResolveGroupId(LadderApp app, string reference)
    {
        var groups = app.Tasks.ListGroups();
        var byId = groups.FirstOrDefault(g => g.Id == reference);
        if (byId is not null)
        {
            return byId.Id;
        }

        var byName = groups.Where(g => string.Equals(g.Name, reference, StringComparison.Ordinal)).ToList();
        if (byName.Count == 1)
        {
            return byName[0].Id;
        }

        if (byName.Count > 1)
        {
            throw new ValidationException(new[] { $"有多个同名分组「{reference}」，请改用分组 ID。" });
        }

        throw new ValidationException(new[] { $"分组不存在：{reference}（可用 ladder group list 查看）。" });
    }

    private static TaskType ParseType(string? text) => (text ?? "todo").ToLowerInvariant() switch
    {
        "todo" => TaskType.Todo,
        "note" => TaskType.Note,
        _ => throw new ValidationException(new[] { "任务类型只能是 todo 或 note。" }),
    };

    private static Importance ParseImportance(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Importance.IV;
        }

        return text.Trim().ToUpperInvariant() switch
        {
            "1" or "I" => Importance.I,
            "2" or "II" => Importance.II,
            "3" or "III" => Importance.III,
            "4" or "IV" => Importance.IV,
            _ => throw new ValidationException(new[] { "重要性只能是 I / II / III / IV（或 1–4）。" }),
        };
    }

    private static DateTimeOffset? ParseOptionalTime(string? text, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var zone = TimeUtil.ResolveZone(timeZoneId);
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset)
            && System.Text.RegularExpressions.Regex.IsMatch(text, @"(Z|[+-]\d{2}:?\d{2})$"))
        {
            return withOffset.ToUniversalTime();
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(unspecified))
            {
                unspecified = unspecified.AddHours(1);
            }

            return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
        }

        throw new ValidationException(new[] { $"时间格式无法识别：{text}（例：2026-12-19 18:00，或 2026-12-19T18:00:00+08:00）。" });
    }

    private static DateOnly ParseDateOnly(string text, string timeZoneId)
    {
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return date;
        }

        throw new ValidationException(new[] { $"日期格式无法识别：{text}（例：2026-12-19）。" });
    }

    private static string FormatTime(DateTimeOffset utc, string timeZoneId)
    {
        var local = TimeUtil.InZone(utc, timeZoneId);
        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    private static string StatusName(TaskStatus status) => status switch
    {
        TaskStatus.Open => "未完成",
        TaskStatus.Done => "已完成",
        TaskStatus.Archived => "已归档",
        _ => "回收站",
    };

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Project-Ladder 0.1.0 — 本地待办（阶段 1）

            用法：ladder <命令> [参数...]
            全局选项：--db <sqlite路径>（默认取 $LADDER_DB，否则 ~/.local/share/project-ladder/ladder.sqlite）

            任务：
              init                                   初始化数据库
              add "<标题>" [--type todo|note] [--group 分组] [--imp I|II|III|IV]
                  [--start "2026-12-19 09:00"] [--due "2026-12-19 18:00"]
                  [--remind "2026-12-19 17:30"] [--duration 30] [--repeat daily|weekly:MO,WE|monthly:15|yearly:04-15]
                  [--notes "正文"] [--tz Asia/Shanghai] [--all-day --date 2026-12-19]
              list [--all|--done|--trash] [--today] [--group 分组|--ungrouped]
                  [--quadrant 1..4] [--search 关键字] [--no-notes]
              show <ID>
              done <ID> [--force]    mark complete
              undo <ID>              取消完成
              rm <ID>                移入回收站（可恢复）
              restore <ID>           从回收站恢复
              purge <ID> --yes       永久删除（仅限回收站中的任务）
              trash [--purge-expired] 查看回收站 / 清理超过 30 天的项目

            分组：
              group list
              group add <名字> [--color 红]
              group rename <旧名或ID> <新名>
              group rm <名字或ID>     删除分组（任务变为无分组，不删除任务）

            导入导出：
              export <文件.json>                     导出可读 JSON
              import <文件.json> [--mode merge|replace] [--dry-run] [--backup-dir 目录]
              backup <文件.sqlite>                   完整 SQLite 备份
              restore-db <文件.sqlite> --yes         从 SQLite 备份恢复

              例：ladder add "写周报" --imp II --due "2026-12-19 18:00"
                  ladder list --today
                  ladder export /sdcard/Download/ladder.json
            """);
    }
}
