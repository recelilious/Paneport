// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;

namespace Paneport.Tests.Fakes;

// A compatibility database over temporary folders, with bundled and device entries of made-up Steam
// titles that a test writes: the bundled layer as a reviewed record, the device layer as what the
// classifier computed.
internal sealed class SteamCompatFiles : IDisposable
{
    private readonly TemporaryFolder? _folder;
    private readonly string _bundledFolder;
    private readonly DeviceLayerStore _device;
    private readonly bool _owns;

    public SteamCompatFiles()
    {
        _folder = new TemporaryFolder();
        _bundledFolder = Path.Combine(_folder.Path, "bundled");
        Directory.CreateDirectory(_bundledFolder);
        _device = new DeviceLayerStore(Path.Combine(_folder.Path, "device"));
        Database = new CompatDatabase(new BundledSnapshot(_bundledFolder), _device);
        _owns = true;
    }

    // The files of a workspace whose controller reads the same database; the workspace owns them.
    public SteamCompatFiles(ImportWorkspace workspace)
    {
        _bundledFolder = workspace.BundledFolder;
        _device = workspace.Device;
        Database = workspace.Compat;
    }

    public CompatDatabase Database { get; }

    // A reviewed record: the main program and what the review says of CEG.
    public SteamCompatFiles Bundled(
        uint appId, CegStatus ceg, string? program = "Orchard.exe", TitleArchitecture architecture = TitleArchitecture.X64)
    {
        var entry = EntryOf(appId) with
        {
            Executable = program is null ? null : new ExecutableSpec { Path = program },
            Architecture = architecture,
            Drm = new DrmClassification { Ceg = ceg },
        };
        File.WriteAllBytes(Path.Combine(_bundledFolder, $"steam-{appId}.json"), TitleEntryJson.Write(entry, CompatLayer.Bundled));
        return this;
    }

    // What a scan stored on the device: the two markers, with CEG left unknown as the device leaves it, and
    // the program that the device starts when it is not the reviewed one.
    public async Task<SteamCompatFiles> DeviceAsync(
        uint appId, bool steamApi, bool steamStub, string? program = null, TitleArchitecture? architecture = null)
    {
        var entry = EntryOf(appId) with
        {
            Executable = program is null ? null : new ExecutableSpec { Path = program },
            Architecture = architecture,
            Drm = new DrmClassification { SteamApi = steamApi, SteamStub = steamStub, Ceg = CegStatus.Unknown },
        };
        await _device.SaveAsync(entry, CancellationToken.None);
        return this;
    }

    // A title that the reviewed record says starts directly, with a clean scan on the device.
    public async Task<SteamCompatFiles> DirectAsync(uint appId)
    {
        Bundled(appId, CegStatus.No);
        return await DeviceAsync(appId, steamApi: false, steamStub: false);
    }

    // A title that needs the Dock path: CEG is not known to be absent, and the Steam API is found.
    public async Task<SteamCompatFiles> DockAsync(uint appId)
    {
        Bundled(appId, CegStatus.Unknown);
        return await DeviceAsync(appId, steamApi: true, steamStub: false);
    }

    public void Dispose()
    {
        if (_owns)
        {
            _device.Dispose();
            _folder?.Dispose();
        }
    }

    private static TitleEntry EntryOf(uint appId) => new()
    {
        Id = new TitleEntryId { SteamAppId = appId, Slug = $"test-title-{appId}" },
        Name = "Test title",
    };
}
