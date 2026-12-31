// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;

namespace Paneport.Core.Launch;

/// <summary>
/// The latest scan of a Steam title's install folder in this run of the app
/// (docs/design/steam-classification.md sections 5 and 6).
/// </summary>
/// <param name="AppId">The title's app ID.</param>
/// <param name="Content">The installed content that was scanned, as <see cref="SteamInstall.Content"/> gives it.</param>
/// <param name="Result">The classification, or null when the scan failed.</param>
public sealed record SteamScan(uint AppId, string Content, ClassificationResult? Result)
{
    /// <summary>Gets whether the folder could not be read, so nothing was classified.</summary>
    public bool Failed => Result is null;

    /// <summary>
    /// Gets whether the result was not stored, because this build cannot read the title's device
    /// entry, such as one that a newer build wrote (docs/design/steam-classification.md section 7).
    /// </summary>
    public bool DeviceEntryRejected { get; init; }

    /// <summary>
    /// Gets the <c>.exe</c> files of the folder, which the user may choose from, relative to it
    /// with forward slashes, those nearest its top first.
    /// </summary>
    public IReadOnlyList<string> Programs { get; init; } = [];

    /// <summary>Gets what the scan cost, or null when it failed.</summary>
    public SteamScanCost? Cost { get; init; }

    // The main program that the scan read, or null where none was known. It is kept for this run
    // only: the stored markers cannot tell for which program they are.
    internal string? Program { get; init; }

    // The program that the title starts by itself, which the scan judged too where the user chose
    // another, or null where none was known.
    internal string? OwnProgram { get; init; }
}
