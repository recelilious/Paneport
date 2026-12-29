// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Diagnostics;
using Paneport.Core.Memory;

namespace Paneport.Core.Dock;

// The facts of one try, for the evidence record. No line holds a path outside the client folder.
internal sealed class DockTryRecord(ClientBuildPin build, DockTryRound round)
{
    public DockTryRound Round => round;

    // What the check of each package said, in the build's order; shorter when it stopped early.
    public IReadOnlyList<ClientPackageResult> Packages { get; set; } = [];

    public DockTryClient? Client { get; set; }

    public long? ExitCode { get; set; }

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

    public string Stopped => round == DockTryRound.First ? DockTryTexts.Stopped : DockSecondRoundTexts.Stopped;

    // Whether this round passed, so that its note is written.
    public bool HasPassed => Output?.Read() switch
    {
        DockTryReport report => report.SaysThatTheRoundPassed(ExitCode),
        DockSecondRoundReport report => DockSecondRoundTexts.SaysThatTheRoundPassed(report, ExitCode),
        _ => false,
    };

    public string DescribeExit(long code) =>
        round == DockTryRound.First ? DockTryTexts.DescribeExit(code) : DockSecondRoundTexts.DescribeExit(code);

    // What the round came to. The exit code alone says it for the first one, the report for the second.
    public string Conclude(string end) =>
        Output?.Read() is DockSecondRoundReport report ? DockSecondRoundTexts.Conclude(report, ExitCode, end) : end;

    public string Write(string result)
    {
        var text = new StringBuilder();
        void line(string content) => text.Append(content).Append('\n');

        if (round == DockTryRound.Second)
        {
            line("Round 2: a session without an account");
        }

        line($"Candidate: {build.Id}");
        for (var index = 0; index < build.Packages.Count; index++)
        {
            var said = index >= Packages.Count ? "not checked"
                : Packages[index].IsAccepted ? "matches"
                : Packages[index].Reason;
            line($"Package {build.Packages[index].File}: {said}");
        }

        if (Client is { } client)
        {
            line($"Library: from {client.LibraryPackage}, {Number(client.LibrarySize)} bytes");
            line($"Library SHA-256: {client.LibrarySha256}");
            line($"SHA-256 of the list of unpacked files: {client.ListSha256}");
        }

        line($"Result: {result.ReplaceLineEndings(" ")}");
        var second = Output?.Read() as DockSecondRoundReport;
        foreach (var said in second is null ? [] : DockSecondRoundTexts.DescribeRound(second))
        {
            line(said);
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
            line(said);
        }

        if (second is not null)
        {
            line("Nothing of this report is an address, a path or a text of the library.");
            line($"Registry, SteamPID under HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam: {DockRegistryLook.Describe(SteamPidBefore)} before the session, {DockRegistryLook.Describe(SteamPidAfter)} after it. The value is not read.");
        }

        if (Leftovers is { } leftovers)
        {
            line($"Files in the client folder that were not unpacked, before the cleanup: {(leftovers.Count == 0 ? "none" : string.Empty)}".TrimEnd());
            foreach (var name in leftovers)
            {
                line("- " + name);
            }
        }

        if (IsPrefixDeleted is { } deleted)
        {
            line("Windows files of the round: " + (
                !deleted ? "not listed and not deleted, because the session did not stop. The next launch of Paneport deletes them."
                : PrefixProblem is { } problem ? $"not all deleted ({problem}). The next launch of Paneport tries again."
                : "deleted."));
        }

        return text.ToString();
    }

    private static string Seconds(TimeSpan? time) =>
        time is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value.TotalSeconds:0.0} s") : "not reached";

    private static string MiB(ulong? bytes) => bytes is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{value / MemoryLimitCheck.BytesPerMegabyte} MiB")
        : "not known";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
