// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// A run of the memory page: its name in the record, its button, and its numbers. The rates are the
// ones that docs/design/memory.md section 11 names.
internal sealed record MemoryRunPlan(string Id, string Title, MemoryRunKind Kind, int MebibytesPerSecond, TimeSpan ReadingInterval)
{
    // A reading falls every 20 MiB at the fastest rate, so the last one before the end is close to it.
    private static readonly TimeSpan s_fillInterval = TimeSpan.FromMilliseconds(10);

    // A game shares its cores with the readings, and the shortest wait that they judge is 250 ms.
    private static readonly TimeSpan s_watchInterval = TimeSpan.FromMilliseconds(50);

    public static IReadOnlyList<MemoryRunPlan> All { get; } =
    [
        new("canary", "Run the tier canary", MemoryRunKind.TierCanary, 0, s_fillInterval),
        new("fill-free", "Fill to 90 %, then free", MemoryRunKind.FillAndFree, 500, s_fillInterval),
        new("fill-100", "Fill at 100 MiB/s until iOS closes the app", MemoryRunKind.FillUntilClosed, 100, s_fillInterval),
        new("fill-500", "Fill at 500 MiB/s until iOS closes the app", MemoryRunKind.FillUntilClosed, 500, s_fillInterval),
        new("fill-2000", "Fill at 2000 MiB/s until iOS closes the app", MemoryRunKind.FillUntilClosed, 2000, s_fillInterval),
        new("watch", "Watch while a game runs", MemoryRunKind.Watch, 0, s_watchInterval),
    ];

    public bool Fills => MebibytesPerSecond > 0;

    // The button of a run in the record, or its name when this build has no such run.
    public static string TitleOf(string id) => All.FirstOrDefault(plan => plan.Id == id)?.Title ?? id;
}
