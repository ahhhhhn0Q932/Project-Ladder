using System.Globalization;
using System.Text;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>命令行入口：参数分发与全局错误处理。各命令实现见 Commands/ 下的 partial Program 文件。</summary>
internal static partial class Program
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
                case "capture":
                    return CmdCapture(app, args, rest);
                case "inbox":
                    return CmdInbox(app, args, rest);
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

            收集箱（随手收集点子，稍后整理）：
              capture "<想法>"                         快速收集到收集箱（多行自动拆条，或管道输入）
              inbox                                    查看未整理的收集条目
              inbox todo <ID> [--imp I..IV] [--due ...] [--group 分组]
                                                       转为正式待办并移出收集箱
              inbox keep <ID> [--group 分组]           保留为笔记并移出收集箱
              inbox rm <ID>                            从收集箱删除（进回收站）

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
