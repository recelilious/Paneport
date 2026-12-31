// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Diagnostics;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;

namespace Paneport.Core.Dock;

// The facts of one try, for the evidence record. No line holds a path outside the client folder.
internal sealed class DockTryRecord(ClientBuildPin build, DockTryRound round)
{
    public DockTryRound Round => round;

    // What the check of each package said, in the build's order; shorter when it stopped early.
    public IReadOnlyList<ClientPackageResult> Packages { get; set; } = [];

    public DockTryClient? Client { get; set; }

    // How the packages write the names of their entries, and which of these refused the build.
    public IReadOnlyList<string> Entries { get; set; } = [];

    public long? ExitCode { get; set; }

    // Whether the program was started.
    public bool Launched { get; set; }

    // What Wine's loader said while the program ran. Null without a session, and in the third round.
    public DockLoaderLines? Loader { get; set; }

    // Null when no session began.
    public DockReportReader? Output { get; set; }

    public TimeSpan? Download { get; set; }

    public TimeSpan? Unpacking { get; set; }

    public TimeSpan? SessionStart { get; set; }

    public TimeSpan? Program { get; set; }

    public MemoryStatus? Before { get; set; }

    public MemoryStatus? After { get; set; }

    public ulong PeakBytes { get; set; }

    // The JIT pool that the host granted.
    public uint? PoolMiB { get; set; }

    // Null when the folder was not looked at.
    public IReadOnlyList<string>? Leftovers { get; set; }

    // Whether the registry holds the value of the running client, in the second round. Null while nobody knows.
    public bool? SteamPidBefore { get; set; }

    public bool? SteamPidAfter { get; set; }

    // Whether the prefix of the second round was to be deleted after it, and what went wrong with that.
    // Null when no such prefix was made.
    public bool? IsPrefixDeleted { get; set; }

    public string? PrefixProblem { get; set; }

    public string Stopped => round switch
    {
        DockTryRound.First => DockTryTexts.Stopped,
        DockTryRound.Second => DockSecondRoundTexts.Stopped,
        _ => DockThirdRoundTexts.Stopped,
    };

    public bool IsThird => round is DockTryRound.SignIn or DockTryRound.Licenses;

    // What follows is of the third round alone.

    // Whether T7 overwrites the token after the answer, not right after U1.
    public bool WipesAfterAnswer { get; set; }

    // What Paneport's own service says of the known app, for "licenses".
    public DockKnownApp? KnownApp { get; set; }

    // Whether the service signed on again afterwards, in a sentence, or null when it never signed
    // off.
    public string? SignedOn { get; set; }

    // The third round's texts pass the redactor, and no line keeps the account's name.
    public PersonalDataRedactor? Redactor { get; set; }

    public string? AccountName { get; set; }

    // A text that can hold something of this iPhone or of the account, as it may be shown.
    public string Clean(string text)
    {
        if (!IsThird || Redactor is null)
        {
            return text;
        }

        return (AccountName is { } name ? Redactor.With(name) : Redactor).Redact(text);
    }

    // Whether this round passed, so that its note is written.
    public bool HasPassed => Output?.Read() switch
    {
        DockTryReport report => report.SaysThatTheRoundPassed(ExitCode),
        DockSecondRoundReport report => DockSecondRoundTexts.SaysThatTheRoundPassed(report, ExitCode),
        DockThirdRoundReport report => report.HasPassed && ExitCode == DockTryTexts.Done
            && report.Mode == (round == DockTryRound.SignIn ? "sign-in" : "licenses"),
        _ => false,
    };

    public string DescribeExit(long code) => round switch
    {
        DockTryRound.First => DockTryTexts.DescribeExit(code),
        DockTryRound.Second => DockSecondRoundTexts.DescribeExit(code),
        _ => DockThirdRoundTexts.DescribeExit(code),
    };

    // What the round came to. The exit code alone says it for the first one, the report for the
    // others.
    public string Conclude(string end) => Output?.Read() switch
    {
        DockSecondRoundReport report => DockSecondRoundTexts.Conclude(report, ExitCode, end),
        DockThirdRoundReport report => DockThirdRoundTexts.Conclude(report, ExitCode, end),
        _ => end,
    };

    public string Write(string result)
    {
        var text = new StringBuilder();
        void line(string content) => text.Append(content).Append('\n');

        if (round == DockTryRound.Second)
        {
            line("Round 2: a session without an account");
        }
        else if (IsThird)
        {
            line("Round 3: signing in with your account (" + round switch
            {
                DockTryRound.SignIn => "sign in and off",
                _ when WipesAfterAnswer => "licenses, the token overwritten after the answer",
                _ => "licenses, the token overwritten right after U1",
            } + ")");
        }

        line($"Candidate: {build.Id}");
        for (var index = 0; index < build.Packages.Count; index++)
        {
            var said = index >= Packages.Count ? "not checked"
                : Packages[index].IsAccepted ? "matches"
                : Clean(Packages[index].Reason);
            line($"Package {build.Packages[index].File}: {said}");
        }

        if (Client is { } client)
        {
            line($"Library: from {client.LibraryPackage}, {Number(client.LibrarySize)} bytes");
            line($"Library SHA-256: {client.LibrarySha256}");
            line($"SHA-256 of the list of unpacked files: {client.ListSha256}");
        }

        foreach (var said in Entries)
        {
            line(Clean(said));
        }

        line($"Result: {Clean(result).ReplaceLineEndings(" ")}");
        var second = Output?.Read() as DockSecondRoundReport;
        var third = Output?.Read() as DockThirdRoundReport;
        foreach (var said in second is not null ? DockSecondRoundTexts.DescribeRound(second)
            : third is not null ? DockThirdRoundTexts.DescribeRound(third, ExitCode)
            : [])
        {
            line(said);
        }

        if (round == DockTryRound.Licenses && third is not null)
        {
            line($"The app that every account is expected to hold, its license: {Compare(KnownApp?.IsOwned, third.KnownAppIsOwned)}");
            line($"The same app, its name: {Compare(KnownApp?.HasExpectedName, third.KnownAppHasName)}");
        }

        if (SignedOn is { } signedOn)
        {
            line($"Paneport's own sign-in afterwards: {Clean(signedOn)}");
        }

        line($"Exit code: {(ExitCode is { } code ? DockTexts.CodeOf(code) : "none")}");
        var report = Output?.Read();
        if (report is not null)
        {
            line(report.DescribeExit(ExitCode));
        }

        line($"Times: download {Seconds(Download)}, unpacking {Seconds(Unpacking)}, session start {Seconds(SessionStart)}, program {Seconds(Program)}");
        if (SessionStart is not null)
        {
            line($"Footprint: {MiB(Before?.Budget.FootprintBytes)} before, {MiB(PeakBytes == 0 ? null : PeakBytes)} at the peak of four readings a second, {MiB(After?.Budget.FootprintBytes)} after");
            line($"Memory limit: {MiB(Before?.Budget.LimitBytes)}");
            line($"JIT pool: {(PoolMiB is { } pool ? $"{Number(pool)} MiB granted" : "not known")}; the host does not report how much of it is used");
        }

        foreach (var said in report?.Describe(ExitCode) ?? [])
        {
            // Every other line of a report is one of a closed set of words and small numbers.
            line(said.StartsWith("- module: ", StringComparison.Ordinal) ? Clean(said) : said);
        }

        if (third is not null)
        {
            line("Nothing of the account is in this record: no name, no number or title of its apps, no count, no ID and no token.");
        }

        if (second is not null)
        {
            line("Nothing of this report is an address, a path or a text of the library.");
            line($"Registry, SteamPID under HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam: {DockRegistryLook.Describe(SteamPidBefore)} before the session, {DockRegistryLook.Describe(SteamPidAfter)} after it. The value is not read.");
        }

        // Before a program is started, Wine's loader has nothing to say of it.
        if (Launched && Loader is { } loader)
        {
            foreach (var said in loader.Describe())
            {
                line(said);
            }
        }

        if (Leftovers is { } leftovers)
        {
            line($"Files in the client folder that were not unpacked, before the cleanup: {(leftovers.Count == 0 ? "none" : string.Empty)}".TrimEnd());
            foreach (var name in leftovers)
            {
                line("- " + Clean(name));
            }
        }

        if (IsPrefixDeleted is { } deleted)
        {
            line("Windows files of the round: " + (
                !deleted ? "not listed and not deleted, because the session did not stop. The next launch of Paneport deletes them."
                : PrefixProblem is { } problem ? $"not all deleted ({Clean(problem)}). The next launch of Paneport tries again."
                : "deleted."));
        }

        // Whatever way it came in, the account's name does not leave with the record.
        var written = text.ToString();
        return IsThird && AccountName is { Length: >= 3 } account
            ? written.Replace(account, "<redacted>", StringComparison.OrdinalIgnoreCase)
            : written;
    }

    // "differs" is only said where Paneport's own service confirmed it and the program did not.
    private static string Compare(bool? own, bool? program) => (own, program) switch
    {
        (true, true) => "fits",
        (true, false) => "differs",
        _ => "not compared",
    };

    private static string Seconds(TimeSpan? time) =>
        time is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value.TotalSeconds:0.0} s") : "not reached";

    private static string MiB(ulong? bytes) => bytes is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{value / MemoryLimitCheck.BytesPerMegabyte} MiB")
        : "not known";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
