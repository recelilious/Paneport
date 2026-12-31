// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Unpacks and checks the candidate of the first try with <see cref="ClientInstaller"/>.</summary>
public sealed class DockTryUnpacker : IDockTryUnpacker
{
    private readonly ClientInstaller _installer;

    /// <summary>Creates the unpacker.</summary>
    /// <param name="installer">
    /// The installer over <see cref="DockTryCandidate.Table"/>. One instance does both the unpacking and the
    /// check, because it remembers what it unpacked of a candidate and no other instance knows it.
    /// </param>
    public DockTryUnpacker(ClientInstaller installer)
    {
        ArgumentNullException.ThrowIfNull(installer);
        _installer = installer;
    }

    /// <inheritdoc />
    public async Task<DockTryUnpacking> UnpackAsync(ClientBuildPin build, string prefixFolder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        var (install, check) = await DockClientPreparer.MakeReadyAsync(
            () => _installer.InstallAsync(build.Id, prefixFolder, progress: null, cancellationToken),
            () => _installer.CheckAsync(build.Id, prefixFolder, cancellationToken)).ConfigureAwait(false);
        return check is { MayStart: true } && install.Observed is { } observed
            ? new DockTryUnpacking(new DockTryClient(
                observed.LibraryPackage,
                observed.Unpacked.Library.Size,
                observed.Unpacked.Library.Sha256,
                observed.Unpacked.ListSha256,
                observed.Paths))
            {
                Details = install.Details,
            }
            : new DockTryUnpacking(null, check?.Reason ?? install.Reason) { Details = install.Details };
    }
}
