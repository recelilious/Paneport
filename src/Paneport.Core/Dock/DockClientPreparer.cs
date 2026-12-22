// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// Makes Valve's client ready before a Dock session with <see cref="ClientInstaller"/>
/// (<c>docs/design/dock-host.md</c> section 7.2).
/// </summary>
public sealed class DockClientPreparer : IDockClientPreparer
{
    private readonly ClientInstaller _installer;

    /// <summary>Creates the preparer.</summary>
    /// <param name="installer">The installer over the app's pin table.</param>
    public DockClientPreparer(ClientInstaller installer)
    {
        ArgumentNullException.ThrowIfNull(installer);
        _installer = installer;
    }

    /// <inheritdoc />
    public async Task<DockClientOutcome> PrepareAsync(string buildId, string prefixFolder, CancellationToken cancellationToken)
    {
        var (install, check) = await MakeReadyAsync(
            () => _installer.InstallAsync(buildId, prefixFolder, progress: null, cancellationToken),
            () => _installer.CheckAsync(buildId, prefixFolder, cancellationToken)).ConfigureAwait(false);
        return check is { MayStart: true } ? DockClientOutcome.Ready : OutcomeOf(check is null ? install.Refusal : check.Refusal);
    }

    // Unpacks a build that is not ready, and checks it. A check that finds the build not unpacked gets one
    // more unpacking and one more check, and never a third. No check means that the unpacking was refused.
    internal static async Task<(ClientInstallResult Install, ClientCheckResult? Check)> MakeReadyAsync(
        Func<Task<ClientInstallResult>> installAsync, Func<Task<ClientCheckResult>> checkAsync)
    {
        var install = await installAsync().ConfigureAwait(false);
        if (!install.IsReady)
        {
            return (install, null);
        }

        var check = await checkAsync().ConfigureAwait(false);
        if (check.Refusal != ClientInstallRefusal.NotUnpacked)
        {
            return (install, check);
        }

        install = await installAsync().ConfigureAwait(false);
        return (install, install.IsReady ? await checkAsync().ConfigureAwait(false) : null);
    }

    // The package files themselves, for which the player may need another download, stand apart from what
    // the pinned packages hold, which stays the same however often they are fetched. A refusal that this list does not know
    // counts as another fault.
    internal static DockClientOutcome OutcomeOf(ClientInstallRefusal? refusal) => refusal switch
    {
        ClientInstallRefusal.PackageMissing => DockClientOutcome.PackageMissing,
        ClientInstallRefusal.PackageMismatch or ClientInstallRefusal.PackageUnreadable => DockClientOutcome.PackagesUnusable,
        ClientInstallRefusal.UnsafeName
            or ClientInstallRefusal.NameClash
            or ClientInstallRefusal.SpecialFile
            or ClientInstallRefusal.DamagedEntry
            or ClientInstallRefusal.TooLarge
            or ClientInstallRefusal.LibraryMissing
            or ClientInstallRefusal.LibraryAmbiguous
            or ClientInstallRefusal.LibraryMismatch
            or ClientInstallRefusal.ListMismatch => DockClientOutcome.ContentNotSupported,
        _ => DockClientOutcome.Failed,
    };
}
