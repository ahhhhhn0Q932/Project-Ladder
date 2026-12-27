using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>分组管理 相关命令（partial Program 的一部分）。</summary>
internal static partial class Program
{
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

                var counts = app.Tasks.List(new TaskQuery { Status = null, IncludeInbox = true })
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
}
