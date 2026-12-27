// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Foundation;

namespace Paneport.IOS.Pages;

// Only on test/native-shelf: what happens to a cover, with its time since the launch, and the switch for the covers
// of pull request 281.
internal static class CoverTrace
{
    private static readonly Stopwatch s_clock = Stopwatch.StartNew();
    private static readonly List<string> s_lines = [];
    private static string s_last = string.Empty;
    private static int s_again;

    public static bool Old { get; } = NSProcessInfo.ProcessInfo.Arguments.Contains("--old-covers");

    public static bool Early { get; } = NSProcessInfo.ProcessInfo.Arguments.Contains("--early");

    public static IReadOnlyList<string> Lines => s_lines;

    public static void Say(string what)
    {
        if (what == s_last)
        {
            s_again++;
            s_lines[^1] = $"{s_lines[^1].Split(" [x")[0]} [x{s_again + 1}, last at {s_clock.ElapsedMilliseconds}]";
            return;
        }

        s_last = what;
        s_again = 0;
        s_lines.Add($"{s_clock.ElapsedMilliseconds} {what}");
    }
}
