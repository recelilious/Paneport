// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// The Steam titles whose pages show what start-without-steam.md section 6 says of a start without
// Steam: one that may be tried, one that has copy protection, and one that an older Paneport
// downloaded, whose program nobody knows yet. Their entries, scans and files are invented. This is
// the titles' classification and their launch source: nothing of the checks before a start is made
// here, and SampleRuntime runs nothing.
internal sealed class SampleSteamGames : ISteamClassification, ISteamLaunchSource
{
    private const string Program = "Game.exe";

    // What the folder of each of them holds, as a scan lists it.
    private static readonly string[] s_programs = [Program, "Setup.exe", "Tools/Editor.exe"];

    private readonly Dictionary<uint, SteamScan> _scans = [];
    private CompatDatabase? _compat;
    private string _folder = string.Empty;

    public event EventHandler<uint>? Classified
    {
        add { }
        remove { }
    }

    public event EventHandler<uint>? ScanningChanged
    {
        add { }
        remove { }
    }

    // Whether the player has already chosen to try the first of them without Steam.
    public bool IsChosen { get; init; }

    public void Save(CompatDatabase compat, string reviewed, string own, string folder)
    {
        (_compat, _folder) = (compat, folder);
        foreach (var program in s_programs)
        {
            SampleGames.AddProgram(folder, program);
        }

        SaveOne(reviewed, own, SampleTitles.TriableAppId, SampleTitles.Triable, "copper-orchard", CegStatus.No);
        SaveOne(reviewed, own, SampleTitles.ProtectedAppId, SampleTitles.Protected, "salt-wind", CegStatus.Yes);

        // No reviewed entry and no facts of Steam's, so nobody knows whether it has copy
        // protection.
        SaveOne(reviewed: null, own, SampleTitles.OlderAppId, SampleTitles.OlderDownload, "observatory", ceg: null);
    }

    public SteamScan? LatestOf(uint appId) => _scans.GetValueOrDefault(appId);

    public bool IsScanning(uint appId) => false;

    // A choice of the program empties what was stored of the title's files, which a scan stores
    // again.
    public async Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken)
    {
        var device = _compat!.Device;
        if ((await device.LoadAsync(TitleId.Steam(appId), cancellationToken)).Entry is { Drm: null } entry)
        {
            await device.SaveAsync(
                entry with { Drm = Found(), Architecture = TitleArchitecture.X64 }, cancellationToken);
            _scans[appId] = Scanned(appId);
        }

        return LatestOf(appId);
    }

    public async Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken)
    {
        var title = await _compat!.LoadAsync(TitleId.Steam(appId), cancellationToken);
        var decision = SteamLaunchDecision.Decide(installed: true, updatePending: false, title, LatestOf(appId));
        var files = new ProgramFilesComparison(ProgramFilesVerdict.Same, string.Empty);
        return new SteamLaunchPreparation(decision, title, new SteamInstall(appId, _folder, "sample"))
        {
            WithoutSteam = decision.Verdict == SteamLaunchVerdict.WithoutSteam
                ? new SteamStartWithoutSteam(files, new Hold())
                : null,
        };
    }

    // What a scan stored of the title's files, and the reviewed entry where the app brings one.
    private void SaveOne(
        string? reviewed, string own, uint appId, string name, string slug, CegStatus? ceg)
    {
        var id = new TitleEntryId { SteamAppId = appId, Slug = slug };
        if (reviewed is not null)
        {
            SampleGames.Save(reviewed, CompatLayer.Bundled, new TitleEntry
            {
                Id = id,
                Name = name,
                Executable = new ExecutableSpec { Path = Program },
                Architecture = TitleArchitecture.X64,
                Drm = new DrmClassification { Ceg = ceg },
                Rating = CompatRating.Untested,
            });
        }

        SampleGames.Save(own, CompatLayer.Device, new TitleEntry
        {
            Id = id,
            Drm = Found(),
            WithoutSteam = IsChosen && appId == SampleTitles.TriableAppId ? true : null,
        });
        _scans[appId] = Scanned(appId);
    }

    private static DrmClassification Found() =>
        new() { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown };

    private static SteamScan Scanned(uint appId) =>
        new(appId, "sample", new ClassificationResult(Found(), [], PeMachine.Amd64)) { Programs = s_programs };

    private sealed class Hold : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
