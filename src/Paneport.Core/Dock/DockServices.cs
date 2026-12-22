// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Steam;

namespace Paneport.Core.Dock;

/// <summary>
/// What a launch on the Dock path is made of (<c>docs/design/dock-host.md</c> section 4). An app head
/// gives it to the launch flow, and the title page reads it from there.
/// </summary>
public sealed class DockServices
{
    /// <summary>Gets the checks that change nothing.</summary>
    public required DockReadinessCheck Readiness { get; init; }

    /// <summary>Gets the download of the client packages.</summary>
    public required DockClientDownload Download { get; init; }

    /// <summary>Gets what unpacks and checks the client in the prefix (S8.2.3).</summary>
    public required IDockClientPreparer Client { get; init; }

    /// <summary>Gets what makes and removes the drive <c>L:</c>.</summary>
    public required IDockLibraryDrive Drive { get; init; }

    /// <summary>Gets what signs Paneport's own Steam service off and on again, and hands the token over.</summary>
    public required IDockSteamHandoff Handoff { get; init; }

    /// <summary>
    /// Gets the token's way to the native host (S8.2.4), the same object that <see cref="Handoff"/> uses.
    /// The launch flow only clears it, also after a failed stop, when the lease stays.
    /// </summary>
    public required IDockTokenChannel Tokens { get; init; }

    /// <summary>Gets the full path of the app's folder that holds <c>dockhost.exe</c>.</summary>
    public required string HostFolder { get; init; }

    /// <summary>
    /// Gets whether the process of a process-started event belongs to the title. Today the answer is
    /// always no: a session holds one process, the Dock host, and the event names no parent. S8.1.4
    /// adds the parent's handle to the event and puts its rule here: a process that has a parent and is
    /// no helper. The launch flow needs nothing else for it.
    /// </summary>
    public Func<HostEventInfo, bool> IsTitleProcess { get; init; } = static _ => false;
}
