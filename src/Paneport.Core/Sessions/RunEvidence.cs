// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Sessions;

/// <summary>
/// What the diagnostics export of the device test flavor holds (S5.0.2), as it was read.
/// <see cref="EvidenceReport"/> makes the text from it and removes what C-0012 section 4 forbids.
/// </summary>
public sealed record RunEvidence
{
    /// <summary>Gets when the export was made, in UTC.</summary>
    public required DateTimeOffset MadeAt { get; init; }

    /// <summary>Gets the build's rows of the Diagnostics page.</summary>
    public required IReadOnlyList<DiagnosticsRow> Build { get; init; }

    /// <summary>Gets the device's rows of the Diagnostics page.</summary>
    public required IReadOnlyList<DiagnosticsRow> Device { get; init; }

    /// <summary>Gets the entitlements' rows of the Diagnostics page.</summary>
    public required IReadOnlyList<DiagnosticsRow> Entitlements { get; init; }

    /// <summary>Gets the host's rows: its version, its import mode and where it was loaded from.</summary>
    public required IReadOnlyList<DiagnosticsRow> Host { get; init; }

    /// <summary>Gets the JIT status at the export, or null when the host could not tell.</summary>
    public JitStatus? Jit { get; init; }

    /// <summary>Gets the JIT states that the app saw, oldest first.</summary>
    public IReadOnlyList<JitTimelineEntry> JitTimeline { get; init; } = [];

    /// <summary>Gets when the debugger detached, in UTC, or null when it did not.</summary>
    public DateTimeOffset? DetachedAt { get; init; }

    /// <summary>Gets the rows of the console's summary of the run that began last.</summary>
    public IReadOnlyList<DiagnosticsRow> Summary { get; init; } = [];

    /// <summary>Gets the scans, oldest first.</summary>
    public IReadOnlyList<ScanEntry> Scans { get; init; } = [];

    /// <summary>Gets the changes of the app's life cycle and the other moments, oldest first.</summary>
    public IReadOnlyList<MomentEntry> Moments { get; init; } = [];

    /// <summary>Gets the memory and thermal samples, oldest first.</summary>
    public IReadOnlyList<MemorySample> Memory { get; init; } = [];

    /// <summary>
    /// Gets the sample with the highest footprint of every sample that the memory monitor took, or
    /// null to take it from <see cref="Memory"/>, which keeps about one sample for each 10 seconds.
    /// </summary>
    public MemorySample? PeakMemory { get; init; }

    /// <summary>
    /// Gets the highest thermal state of every sample that the memory monitor took, or null to take
    /// it from <see cref="Memory"/>.
    /// </summary>
    public ThermalState? HighestThermal { get; init; }

    /// <summary>Gets the console's lines, with their times, oldest first.</summary>
    public IReadOnlyList<string> Console { get; init; } = [];

    /// <summary>Gets how many older console lines were no longer kept.</summary>
    public int ConsoleLinesRemoved { get; init; }

    /// <summary>
    /// Gets the folders whose full paths become relative, such as the app's container and its bundle,
    /// each with the name that stands for it in the export.
    /// </summary>
    public IReadOnlyList<(string Folder, string Name)> Folders { get; init; } = [];
}
