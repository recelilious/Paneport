// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Sessions;

namespace Paneport.Core.Gates;

/// <summary>
/// What the signal gate page keeps of a run in a file, so that the result outlives the app
/// (docs/design/signals.md section 9). Its text holds the build, the times in UTC, the counters and,
/// once the run is over, the verdict. It never holds a device's name, an account or a path: the
/// text goes through <see cref="PersonalDataRedactor"/> when it is made.
/// </summary>
/// <param name="Version">The build's version.</param>
/// <param name="Commit">The build's commit.</param>
/// <param name="Started">When the run started.</param>
/// <param name="Written">When this record was made.</param>
/// <param name="Target">How long the run must last.</param>
/// <param name="Status">How far the run came.</param>
/// <param name="Counters">The counters at that time.</param>
/// <param name="Result">The verdict and every criterion; null while the run lasts.</param>
public sealed record SignalGateRecord(
    string Version,
    string Commit,
    DateTimeOffset Started,
    DateTimeOffset Written,
    TimeSpan Target,
    SignalGateRunStatus Status,
    SignalGateCounters Counters,
    SignalGateResult? Result)
{
    internal const string FirstLine = "Paneport signal gate record, format 1";
    internal const string LastLine = "End of record";
    internal const string StatusName = "Status: ";
    internal const string WrittenName = "Written (UTC): ";
    internal const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>Gets the lines of the build and the device that follow the commit (S2.0.2); empty without them.</summary>
    public IReadOnlyList<string> BuildAndDevice { get; init; } = [];

    /// <summary>Gets the start-up check that the run began with (S10.1.5); null without one.</summary>
    public SignalGateStartup? Startup { get; init; }

    /// <summary>Gets the lines of the run's memory and thermal state that follow the verdict (S2.0.2); empty without them.</summary>
    public IReadOnlyList<string> MemoryAndThermal { get; init; } = [];

    /// <summary>Gives the counters as the page and the record show them, one line each.</summary>
    /// <param name="counters">The counters.</param>
    /// <param name="target">How long the run must last.</param>
    /// <returns>The lines, separated by line feeds.</returns>
    public static string CountersText(SignalGateCounters counters, TimeSpan target)
    {
        ArgumentNullException.ThrowIfNull(counters);
        return string.Join(
            '\n',
            $"Runtime: {(counters.Runtime == SignalGateRuntime.CoreClr ? "CoreCLR" : "Mono")}",
            $"Elapsed: {SignalGate.Clock(counters.Duration)} of {SignalGate.Clock(target)}",
            $"Null-reference exceptions: {Count(counters.ExceptionsThrown)} thrown, {Count(counters.ExceptionsCaught)} caught",
            $"Reads through a null pointer: {Count(counters.NullPointerReads)} made, {Count(counters.NullPointerReadsCaught)} caught",
            $"Guest faults by mark: {Count(counters.GuestFaultsRaisedByMark)} raised, {Count(counters.GuestFaultsHandledByMark)} handled",
            $"Guest faults by address: {Count(counters.GuestFaultsRaisedByAddress)} raised, {Count(counters.GuestFaultsHandledByAddress)} handled",
            $"Faults of managed threads in the reservation: {Count(counters.ManagedReservationFaults)}, round trips: {counters.ReservationRoundTrips.Text()}",
            $"Thread control: {Count(counters.ThreadControlRounds)} rounds, {Count(counters.ThreadControlFailures)} failures, {Count(counters.ThreadControlProgress)} counted by the suspended threads",
            OwnershipText(counters),
            counters.Runtime == SignalGateRuntime.CoreClr
                ? $"Faults passed to the runtime's handler: {Count(counters.RuntimeFaults)} (CoreCLR resolves managed faults through its own port, so this is no criterion)"
                : $"Faults passed to the runtime's handler: {Count(counters.RuntimeFaults)}",
            $"Unexpected faults: {Count(counters.UnexpectedFaults)}",
            string.Create(CultureInfo.InvariantCulture, $"Garbage collections: {counters.GarbageCollections:N0}"),
            $"Collection pauses: {counters.CollectionPauses.Text()}",
            $"Collection suspension times (call time less pause): {counters.CollectionSuspensions.Text()}",
            string.Create(CultureInfo.InvariantCulture, $"Longest heartbeat gap: {counters.LongestHeartbeatGap.TotalSeconds:0.000} s"),
            counters.StayedInForeground ? "Foreground: never left" : "Foreground: left, so the run is invalid");
    }

    /// <summary>Gives the verdict and every criterion as the page and the record show them, one line each.</summary>
    /// <param name="result">The verdict and the criteria.</param>
    /// <param name="target">How long the run had to last.</param>
    /// <returns>The lines, separated by line feeds.</returns>
    public static string ResultText(SignalGateResult result, TimeSpan target)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Verdict: {result.Verdict}\n");
        text.Append(CultureInfo.InvariantCulture, $"Run of {SignalGate.Clock(target)}\n");
        foreach (var criterion in result.Criteria)
        {
            text.Append(CultureInfo.InvariantCulture, $"{(criterion.Met ? "met" : "NOT MET")}: {criterion.Name}: {criterion.Observed}\n");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>Gives the record's text, as the file holds it.</summary>
    /// <param name="redactor">Removes the personal data.</param>
    /// <returns>The lines, each ended by a line feed.</returns>
    public string ToText(PersonalDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        List<string> lines =
        [
            FirstLine,
            StatusName + Status,
            $"Version: {Version}",
            $"Commit: {Commit}",
            .. BuildAndDevice,
            $"Started (UTC): {Utc(Started)}",
            WrittenName + Utc(Written),
            $"Target: {SignalGate.Clock(Target)}",
            CountersText(Counters, Target),
        ];
        if (Startup is { } startup)
        {
            lines.Add("Start-up checks:\n" + startup.Text());
        }

        if (Result is { } result)
        {
            lines.Add(ResultText(result, Target));
        }

        lines.AddRange(MemoryAndThermal);
        lines.Add(LastLine);
        return redactor.RedactReport(string.Join('\n', lines)) + '\n';
    }

    private static string OwnershipText(SignalGateCounters counters) => counters.OwnershipFailures == 0
        ? $"Ownership checks: {Count(counters.OwnershipChecks)} run, none failed"
        : $"Ownership checks: {Count(counters.OwnershipChecks)} run, {Count(counters.OwnershipFailures)} failed, first at {counters.OwnershipFirstFailure}";

    private static string Utc(DateTimeOffset time) => time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static string Count(ulong value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
