using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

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
