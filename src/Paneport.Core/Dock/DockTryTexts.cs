// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Dock;

// What the tester reads on the page of the first try.
internal static class DockTryTexts
{
    // DOCK_EXIT_TRY_DONE and DOCK_EXIT_TRY_TIMEOUT, which only the test build of dockhost.exe returns. The
    // shipped one never does, so they are not in DockExitCode.
    public const int Done = 81;
    public const int Timeout = 82;

    public const string NoCandidate = "No candidate build is set in this test build, so there is nothing to try.";

    public const string Relaunch =
        "This launch of Paneport has used its one Windows session. For another try, close Paneport in the app switcher and open it again. The downloaded packages are kept.";

    public const string SignedIn =
        "This test runs without a Steam sign-in. Sign out of Steam in Settings, close Paneport and open it again.";

    public const string HadSignIn = "Close Paneport and open it again, then start this test first.";

    public const string SessionTaken =
        "This launch's one Windows session belongs to a game or to another test. Close Paneport in the app switcher, open it again and start the try first.";

    public const string NeedsJit = "Enable JIT first, then start the try again.";

    public const string Stopped = "The try was stopped.";

    public const string SteamProgramLeftOut =
        "steam_win64 is in the set for the libraries that it may hold. Its steam.exe is left out when the packages are unpacked, and nothing ever starts it.";

    // Stands before the button of the first round, so that the tap says yes to exactly these packages. A
    // package has the name that Valve gave it, without the hash that the served file carries.
    public static string DescribePackages(ClientBuildPin build)
    {
        var names = build.Packages.Select(package => (Name: package.File.Split(".zip")[0], package.Size)).ToList();
        var text = string.Join('\n', names.Select(package => $"{package.Name}: {LibraryText.Size(package.Size)}")
            .Prepend("Packages of the candidate:")
            .Append($"Total: {LibraryText.Size(names.Sum(package => package.Size))}"));
        return names.Exists(package => package.Name == "steam_win64") ? text + "\n" + SteamProgramLeftOut : text;
    }

    // What stands before the button of the second round.
    public const string FirstRoundFirst = "Round 1 first: round 2 is offered only after the first try has passed with exactly this candidate.";

    public const string FirstRoundDamaged = FirstRoundFirst + " The note that it passed cannot be read.";

    public const string FirstRoundOther = FirstRoundFirst + " The note that it passed belongs to another candidate.";

    public const string FirstRoundPassed = "The first try has passed with this candidate.";

    public const string FirstRoundPassedRelaunch =
        FirstRoundPassed + " Each round needs a new launch: close Paneport in the app switcher, open it again and come back to this page first.";

    public const string FilesDiffer =
        "Round 1 first: the unpacked files are not those with which the first try passed. Run the first try again.";

    public static string DescribeExit(long code) => code switch
    {
        Done => "The library loaded and gave a client object, and the call that ends the client came back. The report has its answer (close-byte).",
        Timeout => "The library did not finish the steps of the try in time.",
        (long)DockExitCode.Arguments => "The program did not accept its arguments. This build may hold the shipped dockhost.exe instead of the test one.",
        (long)DockExitCode.ClientMissing => "The library is not in the client folder, or it cannot be read.",
        (long)DockExitCode.ClientUnknown => "The library is not the file that was unpacked, or no record fits it.",
        (long)DockExitCode.ClientLoad => "Windows' loader refused the library.",
        (long)DockExitCode.ClientInterface => "The library lacks a name, gave no client object, or gave one that does not look as the record says. No call was made on an object. The report says which (export-x1 to export-x3, object, guard).",
        (long)DockExitCode.ClientLoadTimeout => "Loading the library did not end in time.",
        (long)DockExitCode.Internal => "The program noticed a fault of its own.",
        _ => $"The program stopped unexpectedly (exit code {DockTexts.CodeOf(code)}).",
    };

    // Whether the test build of the program ends with a code itself, as far as the code can tell.
    public static bool IsOwnExit(long? code) =>
        code is Done or Timeout || (code is > 0 and <= byte.MaxValue && Enum.IsDefined((DockExitCode)code));

    public static string DescribeSessionEnd(long status) => status == 0
        ? "The Windows session ended, and the program reported no exit code."
        : string.Create(CultureInfo.InvariantCulture, $"The Windows session ended with status {status}, and the program reported no exit code.");
}
