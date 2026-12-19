using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>导入导出与备份 相关命令（partial Program 的一部分）。</summary>
internal static partial class Program
{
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
        var data = JsonTransfer.Parse(json);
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

        app.DbBackup.BackupDatabase(rest[0]);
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
        app.DbBackup.RestoreDatabase(rest[0], safety);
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
}
