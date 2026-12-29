// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The groups of the result numbers with which Steam answers a sign-in (docs/design/dock-interfaces.md
// section 7.5).
internal enum DockSteamResultKind
{
    Good,
    Refused,
    SteamGuard,
    Elsewhere,
    Connection,
    TooMany,
    SomethingElse,

    // The record's "other" group, and every number that it does not have.
    Other,
}

// Whether Steam itself did not let the third round in, or let it go again, and with what number. An end by
// the player, by a time limit of ours or by the end of the session is none of it. Too many tries (84 and 87)
// are Steam's answer whatever ended the round, because they hold the next try back for a day.
internal readonly record struct DockSteamResult(bool IsFromSteam, int? Result)
{
    public DockSteamResultKind Kind => KindOf(Result);

    public static DockSteamResultKind KindOf(int? result) => result switch
    {
        1 => DockSteamResultKind.Good,
        5 or 15 or 17 or 18 or 21 or 27 or 43 or 65 or 71 or 73 or 126 => DockSteamResultKind.Refused,
        63 or 66 or 85 or 88 => DockSteamResultKind.SteamGuard,
        6 or 34 or 50 => DockSteamResultKind.Elsewhere,
        3 or 16 or 20 or 35 or 48 => DockSteamResultKind.Connection,
        84 or 87 => DockSteamResultKind.TooMany,
        118 or 119 => DockSteamResultKind.SomethingElse,
        _ => DockSteamResultKind.Other,
    };

    // report is the third round's, and process the exit code of the program, or null when it gave none.
    public static DockSteamResult Of(DockThirdRoundReport report, long? process)
    {
        // Without the end of the report, the exit code is all that says it.
        if (report.State != DockTryReportState.Valid || !report.Facts.ContainsKey("ended-at"))
        {
            return new(process == (int)DockExitCode.SignIn, null);
        }

        // The answer can come in the same turn as a wrong message or the end of the session, or after the wait
        // for it was over.
        var later = report.Number("later-end");
        if (KindOf(report.RefusalResult) == DockSteamResultKind.TooMany)
        {
            return new(true, report.RefusalResult);
        }

        if (KindOf(later) == DockSteamResultKind.TooMany)
        {
            return new(true, later);
        }

        return report.Fact("ended-at") switch
        {
            // A number of no group, after which the client signed in all the same, is no refusal.
            "u2" when report.SaysSignedIn && KindOf(report.RefusalResult) == DockSteamResultKind.Other => new(false, null),
            "u2" => new(true, report.RefusalResult),
            "e3" => new(true, later),
            "session-end" => new(false, null),
            DockThirdRoundReport.Unknown => new(process == (int)DockExitCode.SignIn, null),
            _ when report.Fact("refusal") is "e2" or "e3" => new(true, report.RefusalResult),
            "e5" when later is not null => new(true, later),

            // An E2 or E3 of another size before the sign-in was complete is a refusal whose number nobody read.
            "sizes-in" when report.Fact("size-event-in") is "e2" or "e3" && report.Fact("e5-seen") != "complete" => new(true, null),
            _ => new(false, null),
        };
    }
}
