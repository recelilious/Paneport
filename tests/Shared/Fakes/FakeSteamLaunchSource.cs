// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;

namespace Paneport.Tests.Fakes;

// The hold of the downloads that a start without Steam takes, and whether it was given back.
internal sealed class FakeDownloadsHold : IAsyncDisposable
{
    public int Releases { get; private set; }

    public ValueTask DisposeAsync()
    {
        Releases++;
        return ValueTask.CompletedTask;
    }
}

// A Steam side of a launch for the controller's tests of stage M7.2: the preparation a test sets.
internal sealed class FakeSteamLaunchSource : ISteamLaunchSource
{
    public SteamLaunchPreparation? Preparation { get; set; }

    public int Prepares { get; private set; }

    // Sets a preparation with the given decision, for the title as the database merges it and an
    // install in a folder; the program's file is made there. A Direct decision starts the title, any
    // other is refused with its reasons. The database holds the entries that the test wrote.
    public async Task SetAsync(uint appId, SteamLaunchDecision decision, CompatDatabase compat, string installFolder)
    {
        var title = await compat.LoadAsync(TitleId.Steam(appId), CancellationToken.None);
        var program = title.Effective.Executable?.Path ?? "Orchard.exe";
        var file = Path.Combine(installFolder, program);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllBytesAsync(file, [0x4D, 0x5A]);
        Preparation = new SteamLaunchPreparation(decision, title, new SteamInstall(appId, installFolder, "content"));
    }

    // The same for a Direct decision.
    public Task SetDirectAsync(uint appId, CompatDatabase compat, string installFolder) =>
        SetAsync(appId, new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), compat, installFolder);

    // A start without Steam whose checks passed, with the hold of the downloads that came with it.
    public async Task<FakeDownloadsHold> SetWithoutSteamAsync(uint appId, CompatDatabase compat, string installFolder)
    {
        var decision = new SteamLaunchDecision(SteamLaunchVerdict.WithoutSteam, [SteamLaunchReason.SteamApiFound])
        {
            OffersWithoutSteam = true,
        };
        await SetAsync(appId, decision, compat, installFolder);
        var hold = new FakeDownloadsHold();
        var files = new ProgramFilesComparison(ProgramFilesVerdict.Same, string.Empty)
        {
            Files = 3,
            BytesRead = 8192,
            Milliseconds = 17,
        };
        Preparation = Preparation! with { WithoutSteam = new SteamStartWithoutSteam(files, hold) };
        return hold;
    }

    public Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken)
    {
        Prepares++;
        return Task.FromResult(Preparation ?? throw new InvalidOperationException("No preparation is set."));
    }
}
