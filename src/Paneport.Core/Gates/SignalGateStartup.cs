// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;

namespace Paneport.Core.Gates;

/// <summary>
/// The start-up check of the signal gate (L2 step 11 and, on CoreCLR, the proposal for C-0005
/// section 4, "What each runtime needs at start"): the facts that the host reports about its
/// runtime and the state of the signals before a run starts. The page shows each check; the
/// record and the verdict hold them, so that the evidence states them
/// (docs/design/coreclr-signals.md section 14).
/// </summary>
public sealed record SignalGateStartup
{
    /// <summary>The signals that the host's constructor took when its library was loaded, for which CoreCLR needs the last-resort handler.</summary>
    public static readonly IReadOnlyList<string> RequiredLastResort = ["SIGSEGV", "SIGBUS", "SIGILL", "SIGFPE", "SIGABRT"];

    /// <summary>The comparison of the ownership check that names the exception port of the thread that started the host.</summary>
    public const int ThreadPortComparison = 1000;

    /// <summary>The comparison of the ownership check that names the task's exception ports.</summary>
    public const int TaskPortsComparison = 1001;

    /// <summary>The value of a check that could not run.</summary>
    public const int CouldNotRun = -1;

    /// <summary>Gets the runtime that the host decided on; the verdict follows it.</summary>
    public SignalGateRuntime Runtime { get; init; }

    /// <summary>Gets why the host's facts were not read, such as an exception's type; null when they were.</summary>
    public string? FactsNotRead { get; init; }

    /// <summary>Gets the names of the signals that the host's constructor took when its library was loaded.</summary>
    public IReadOnlyList<string> LastResort { get; init; } = [];

    /// <summary>Gets a value indicating whether the thread that started the host had an exception port for bad access.</summary>
    public bool ThreadBadAccessPort { get; init; }

    /// <summary>Gets a value indicating whether SIGUSR1 had a handler other than the dispatcher's when the host started.</summary>
    public bool Sigusr1Handler { get; init; }

    /// <summary>Gets the number of the first signal whose handler is not the dispatcher's; 0 when all six have it, <see cref="CouldNotRun"/> when the check failed.</summary>
    public int ReplacedSignal { get; init; }

    /// <summary>Gets the first comparison of the ownership check that failed, as the check numbers it; 0 when all hold, <see cref="CouldNotRun"/> when the check failed.</summary>
    public int OwnershipFailure { get; init; }

    /// <summary>Gets the call that turned off Mono's crash chaining and what it did; null on CoreCLR, which has no such call.</summary>
    public string? CrashChaining { get; init; }

    /// <summary>Gets a value indicating whether <see cref="CrashChaining"/> says that the call turned it off.</summary>
    public bool CrashChainingOff { get; init; }

    /// <summary>Gives a signal's name, or its number when it is not one of the six.</summary>
    /// <param name="signal">The signal's number on iOS.</param>
    /// <returns>Such as <c>SIGSEGV</c>.</returns>
    public static string SignalName(int signal) => signal switch
    {
        4 => "SIGILL",
        5 => "SIGTRAP",
        6 => "SIGABRT",
        8 => "SIGFPE",
        10 => "SIGBUS",
        11 => "SIGSEGV",
        _ => string.Create(CultureInfo.InvariantCulture, $"signal {signal}"),
    };

    /// <summary>Gives what a comparison of the ownership check names.</summary>
    /// <param name="comparison">The number that the check returned.</param>
    /// <returns>A signal's name or a port.</returns>
    public static string ComparisonName(int comparison) => comparison switch
    {
        ThreadPortComparison => "the exception port of the thread that started the host",
        TaskPortsComparison => "the task's exception ports",
        CouldNotRun => "the check could not run",
        _ => SignalName(comparison),
    };

    /// <summary>Lists each check with what it found, in the order the page shows them.</summary>
    /// <returns>The checks.</returns>
    public IReadOnlyList<SignalGateCriterion> Checks()
    {
        if (FactsNotRead is not null)
        {
            return [new SignalGateCriterion("Start-up facts", false, $"not read ({FactsNotRead})")];
        }

        List<SignalGateCriterion> checks = [];
        if (Runtime == SignalGateRuntime.CoreClr)
        {
            var missing = RequiredLastResort.Except(LastResort).ToArray();
            checks.Add(new("Runtime", true, "CoreCLR, as the host decided"));
            checks.Add(new(
                "Exception port of the thread that started the host",
                ThreadBadAccessPort,
                ThreadBadAccessPort ? "it has one for bad access" : "it has none for bad access"));
            checks.Add(new(
                "SIGUSR1",
                Sigusr1Handler,
                Sigusr1Handler ? "it has a handler other than the dispatcher's" : "it has no handler besides the dispatcher's"));
            checks.Add(new(
                "Last-resort handler at load",
                missing.Length == 0,
                missing.Length == 0
                    ? "installed for " + string.Join(", ", RequiredLastResort)
                    : "not installed for " + string.Join(", ", missing)));
        }
        else
        {
            checks.Add(new("Runtime", true, "Mono, as the host decided"));
            checks.Add(new(
                "Crash chaining",
                CrashChainingOff,
                CrashChaining ?? "the call was not made"));
        }

        checks.Add(new(
            "Dispatcher at start",
            ReplacedSignal == 0,
            ReplacedSignal == 0
                ? "installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT"
                : $"not installed: {ComparisonName(ReplacedSignal)} has another handler"));
        checks.Add(new(
            "Signal and port ownership at start",
            OwnershipFailure == 0,
            OwnershipFailure == 0
                ? "every comparison holds"
                : $"fails at {ComparisonName(OwnershipFailure)}"));
        return checks;
    }

    /// <summary>Gives the checks as the page and the record show them, one line each.</summary>
    /// <returns>The lines, separated by line feeds.</returns>
    public string Text()
    {
        var text = new StringBuilder();
        foreach (var check in Checks())
        {
            text.Append(CultureInfo.InvariantCulture, $"{(check.Met ? "met" : "NOT MET")}: {check.Name}: {check.Observed}\n");
        }

        return text.ToString().TrimEnd();
    }
}
