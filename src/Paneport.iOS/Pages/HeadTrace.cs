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

    // What happens once: right after the cell was made, after it was asked for its size, or before it is displayed.
    public static Action? OnceMade { get; set; }

    public static Action? OnceAsked { get; set; }

    public static Action? BeforeItShows { get; set; }

    public static string Text => string.Join("; ", s_notes);

    public static void Run(Action? once)
    {
        if (once is not null)
        {
            Note("the model changes");
            once();
        }
    }

    public static void Start()
    {
        s_notes.Clear();
        s_from = Stopwatch.GetTimestamp();
    }

    public static void Note(string text) =>
        s_notes.Add($"{Stopwatch.GetElapsedTime(s_from).TotalMilliseconds:0} {text}");
}
