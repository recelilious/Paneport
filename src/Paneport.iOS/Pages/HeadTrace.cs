// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;

namespace Paneport.IOS.Pages;

// Never merged: what happens to the head of a title's page, and when.
internal static class HeadTrace
{
    private static readonly List<string> s_notes = [];
    private static long s_from;

    // Which repair is tried.
    public static int Way { get; set; }

    public static string Text => string.Join("; ", s_notes);

    public static void Start()
    {
        s_notes.Clear();
        s_from = Stopwatch.GetTimestamp();
    }

    public static void Note(string text) =>
        s_notes.Add($"{Stopwatch.GetElapsedTime(s_from).TotalMilliseconds:0} {text}");
}
