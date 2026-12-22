// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Sessions;

namespace Paneport.Core.Gates;

/// <summary>
/// The text that a gate page shows and copies into the evidence record (S2.0.2): the gate, the
/// build, the device, the gate's results and the run's memory and thermal lines.
/// </summary>
/// <remarks>
/// The build and the device are the app's own facts, and <see cref="IDeviceInfo"/> never gives the
/// device's name; the results hold states, counts, sizes and times only. The whole text goes
/// through <see cref="PersonalDataRedactor"/> all the same, so that nothing C-0012 section 4
/// forbids leaves with it (C-0004 section 4).
/// </remarks>
public static class GateSummary
{
    /// <summary>Gives the build as the pages show it: configuration, runtime, compilation and interpreter.</summary>
    /// <param name="build">The build stamp.</param>
    /// <returns>Such as <c>Release, CoreCLR 11.0.1, Composite ReadyToRun, interpreter: On, for code that is not precompiled</c>.</returns>
    public static string BuildText(BuildStamp build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return $"{build.Configuration}, {build.Runtime}, {build.CompilationMode}, interpreter: {build.Interpreter}";
    }

    /// <summary>Gives the device line: the model identifier, and the iOS version and build.</summary>
    /// <param name="device">The device.</param>
    /// <returns>Such as <c>Device: iPhone18,1, iOS 26.1 (23B85)</c>.</returns>
    public static string DeviceLine(IDeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return $"Device: {device.ModelIdentifier}, iOS {device.SystemVersion} ({device.SystemBuild})";
    }

    /// <summary>Puts a summary together.</summary>
    /// <param name="gate">The gate's name, as the gate table of <c>docs/evidence/README.md</c> gives it.</param>
    /// <param name="build">The build stamp.</param>
    /// <param name="device">The device.</param>
    /// <param name="results">The gate's result lines.</param>
    /// <param name="metrics">The run's memory and thermal samples; null where there are none.</param>
    /// <param name="redactor">Removes the personal data.</param>
    /// <returns>The lines, separated by line feeds.</returns>
    public static string Compose(
        string gate,
        BuildStamp build,
        IDeviceInfo device,
        IEnumerable<string> results,
        GateRunMetrics? metrics,
        PersonalDataRedactor redactor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gate);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(redactor);
        List<string> lines =
        [
            $"Gate: {gate}",
            $"Build: {BuildText(build)}",
            $"Version: {build.Version}",
            $"Commit: {build.Commit}",
            DeviceLine(device),
            .. results,
            .. (metrics ?? new GateRunMetrics()).Lines(),
        ];
        return redactor.RedactReport(string.Join('\n', lines));
    }
}
