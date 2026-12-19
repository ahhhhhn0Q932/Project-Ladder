using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>完成/回收站/恢复 相关命令（partial Program 的一部分）。</summary>
internal static partial class Program
{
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
}
