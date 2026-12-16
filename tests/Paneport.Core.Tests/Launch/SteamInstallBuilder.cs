// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;

namespace Paneport.Core.Tests.Launch;

// A synthetic Steam install under a temporary library, for the tests of stage M7.2
// (docs/design/steam-classification.md section 12): the install folder from SyntheticFolder and
// its app manifest, which a test can rewrite to simulate an update.
internal sealed class SteamInstallBuilder : IDisposable
{
    private readonly TemporaryFolder _root = new();
    private readonly ILog _log;
    private AppManifest _manifest;

    public SteamInstallBuilder(uint appId, string kind, ILog log, string installDir = "Copper Orchard")
    {
        _log = log;
        Folders = new LibraryFolders(_root.FileOf("library"), _root.FileOf("downloads"));
        AppId = appId;
        InstallFolder = Folders.InstallFolderOf(installDir);
        SyntheticFolder.Write(InstallFolder, kind);
        _manifest = new AppManifest(
            appId,
            "Copper Orchard",
            installDir,
            BuildId: 1000,
            Language: "english",
            UpdateNeeded: false,
            LastUpdated: DateTimeOffset.UnixEpoch,
            SizeOnDisk: 1024,
            Depots: [new AppManifestDepot(1, 111, 10), new AppManifestDepot(2, 222, 10)]);
    }

    public uint AppId { get; }

    public LibraryFolders Folders { get; }

    public string InstallFolder { get; }

    public string FileOf(string name) => _root.FileOf(name);

    // Writes the app manifest as it stands now.
    public Task SaveManifestAsync() =>
        new InstalledTitles(Folders, new PhysicalFileSystem(), _log).SaveAsync(_manifest, CancellationToken.None);

    // Rewrites the app manifest with another build and depot manifest, as an update does.
    public Task UpdateManifestAsync(uint buildId, ulong firstManifestId)
    {
        _manifest = _manifest with
        {
            BuildId = buildId,
            Depots = [new AppManifestDepot(1, firstManifestId, 10), .. _manifest.Depots.Skip(1)],
        };
        return SaveManifestAsync();
    }

    public AppManifest Manifest => _manifest;

    // Replaces the depots in the order given.
    public Task SetDepotsAsync(params AppManifestDepot[] depots)
    {
        _manifest = _manifest with { Depots = depots };
        return SaveManifestAsync();
    }

    // Adds a file to the install folder, such as a Steam API library that an update brings.
    public void AddFile(string name, byte[] content)
    {
        var path = Path.Combine(InstallFolder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    public void Dispose() => _root.Dispose();
}
