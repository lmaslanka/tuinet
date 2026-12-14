namespace Tuinet.Samples.Showcase;

/// <summary>One row of the list. Edited in memory only: nothing is written to disk.</summary>
public sealed class Item
{
    public static readonly string[] Kinds = ["feature", "bugfix", "chore", "docs", "spike"];
    public static readonly string[] Priorities = ["low", "medium", "high", "critical"];

    /// <summary>The largest estimate, in hours.</summary>
    public const int MaxEstimate = 999;

    /// <summary>1-based number, fixed for the item's lifetime (the list can be re-sorted).</summary>
    public int Number { get; init; }

    public required string Name { get; set; }
    public required string Owner { get; set; }
    public string Description { get; set; } = "";
    public int Kind { get; set; }
    public int Priority { get; set; }

    /// <summary>Done so far, 0 to 100 %.</summary>
    public int Progress { get; set; }

    /// <summary>Hours of work, 0 to <see cref="MaxEstimate"/>.</summary>
    public int Estimate { get; set; }

    /// <summary>When it should be done, or null for no date.</summary>
    public DateOnly? Due { get; set; }

    /// <summary>The time of day it's due on <see cref="Due"/>, or null for any time that day. Kept only with a date.</summary>
    public TimeOnly? DueTime { get; set; }

    public bool Enabled { get; set; } = true;
    public bool Notify { get; set; }

    /// <summary>
    /// Whether it's past due at <paramref name="now"/>: once its date and time have passed, or without a time, once its
    /// day has.
    /// </summary>
    public bool IsOverdue(DateTime now) => Due is DateOnly due &&
        (DueTime is TimeOnly time ? due.ToDateTime(time) < now : due < DateOnly.FromDateTime(now));

    /// <summary>
    /// The sample items, due around <paramref name="today"/>: a few overdue, a few without a date, and a few at a time of
    /// day, two of them today (17:00 and 11:30, either side of the demo's 14:00).
    /// </summary>
    public static Item[] Samples(DateOnly today)
    {
        (string Name, string Owner, string Description)[] rows =
        [
            ("parse & validate intent", "ada", "typed intent, schema checks and invariant gates before anything runs"),
            ("prepare workspace", "linus", "clean git worktree and environment, prepared deterministically"),
            ("run agent loop", "grace", "state machine drives the loop; runtimes are swappable"),
            ("verify & return diff", "ken", "graders read the diff and exit codes, never the prose"),
            ("schema registry", "barbara", "typed actions, tool schemas and invariant rules"),
            ("ephemeral workspace", "dennis", "microVM sandbox per task, destroyed afterwards"),
            ("model gateway", "margaret", "token budget, cost tracking and fallback routing"),
            ("token budget", "edsger", "hard ceilings per task with early warnings"),
            ("cost tracking", "frances", "per-call cost attribution rolled up per workflow"),
            ("fallback routing", "john", "retry on a secondary backend when the primary degrades"),
            ("eval fixtures", "radia", "repo fixtures plus task specs for every eval case"),
            ("diff assertions", "donald", "required and banned lines, max files touched"),
            ("no-op consistency", "hedy", "claims must match the physical repo state"),
            ("compiler & test suite", "alan", "AST syntax pass and test runner exit codes"),
            ("atomic commit report", "katherine", "verified merge with zero state contamination"),
            ("rollback log", "leslie", "failed cases captured in a write-ahead log"),
            ("session log", "tim", "timestamped trail of every tool call"),
            ("advisor hooks", "sophie", "second opinion when an error repeats"),
            ("fork layer", "bjarne", "cheap decisions run in code, the rest go to the model"),
            ("telemetry export", "anders", "metrics and traces shipped to the collector"),
        ];

        var items = new Item[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            items[i] = new Item
            {
                Number = i + 1,
                Name = rows[i].Name,
                Owner = rows[i].Owner,
                Description = rows[i].Description,
                Kind = i % Kinds.Length,
                Priority = (i * 7) % Priorities.Length,
                Progress = i * 30 % 110,
                Estimate = 2 + i * 7 % 30,
                Due = i % 5 == 4 ? null : today.AddDays(i is 12 or 15 ? 0 : i * 11 % 37 - 8),
                DueTime = i switch
                {
                    2 or 12 => new TimeOnly(17, 0),
                    7 => new TimeOnly(9, 30),
                    15 => new TimeOnly(11, 30),
                    _ => null,
                },
                Enabled = i % 6 != 5,
                Notify = i % 3 == 0,
            };
        }

        return items;
    }
}
