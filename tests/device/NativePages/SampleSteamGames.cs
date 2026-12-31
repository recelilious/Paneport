// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// The Steam titles whose pages show what start-without-steam.md section 6 says of a start without
// Steam: one that may be tried, one that copy protection may keep closed, and one that an older
// Paneport downloaded. Their entries, scans and files are invented. This is the titles'
// classification and their launch source: nothing of the checks before a start is made here, and
// SampleRuntime runs nothing.
internal sealed class SampleSteamGames : ISteamClassification, ISteamLaunchSource
{
    private const string Program = "Game.exe";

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
        SampleGames.AddProgram(folder, Program);
        SaveOne(reviewed, own, SampleTitles.TriableAppId, SampleTitles.Triable, "copper-orchard", CegStatus.No);
        SaveOne(reviewed, own, SampleTitles.ProtectedAppId, SampleTitles.Protected, "salt-wind", CegStatus.Yes);

        // No reviewed entry and no facts of Steam's, so nobody knows whether it has copy
        // protection.
        SaveOne(reviewed: null, own, SampleTitles.OlderAppId, SampleTitles.OlderDownload, "observatory", ceg: null);
    }

    public SteamScan? LatestOf(uint appId) => _scans.GetValueOrDefault(appId);

    public bool IsScanning(uint appId) => false;

    public Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken) =>
        Task.FromResult(LatestOf(appId));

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
        var drm = new DrmClassification { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown };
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
            Drm = drm,
            WithoutSteam = IsChosen && appId == SampleTitles.TriableAppId ? true : null,
        });
        _scans[appId] = new SteamScan(appId, "sample", new ClassificationResult(drm, [], PeMachine.Amd64));
    }

    private sealed class Hold : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
