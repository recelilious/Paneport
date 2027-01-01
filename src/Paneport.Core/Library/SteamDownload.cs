// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>A download as the pages show it.</summary>
/// <param name="AppId">The title's app ID.</param>
/// <param name="Name">The title's name.</param>
/// <param name="Status">
/// <see cref="InstallStatus.Queued"/>, <see cref="InstallStatus.Downloading"/>,
/// <see cref="InstallStatus.Paused"/> or <see cref="InstallStatus.Failed"/>.
/// </param>
public sealed record SteamDownload(uint AppId, string Name, InstallStatus Status)
{
    /// <summary>Gets whether it updates an installed title.</summary>
    public bool IsUpdate { get; init; }

    /// <summary>Gets the bytes that are written.</summary>
    public long WrittenBytes { get; init; }

    /// <summary>Gets the bytes to write in all, or null before the manifests are read.</summary>
    public long? TotalBytes { get; init; }

    /// <summary>Gets the bytes written in a second, over the last few seconds; 0 unless it downloads.</summary>
    public long BytesPerSecond { get; init; }

    /// <summary>Gets what it does when it does not fetch, such as waiting for Steam, or why it stopped; null when there is nothing to say.</summary>
    public string? Note { get; init; }

    /// <summary>Gets what of the session it waits for, or that it waits for Wi-Fi, which <see cref="Note"/> then says.</summary>
    public DownloadWait WaitsFor { get; init; }

    /// <summary>Gets whether every chunk is written and the files are being checked and moved, which cannot be paused or cancelled.</summary>
    public bool IsFinishing { get; init; }

    /// <summary>Gets the part that is written, from 0 to 1.</summary>
    public double Progress => TotalBytes is > 0 and var total ? Math.Clamp((double)WrittenBytes / total, 0, 1) : 0;
}
