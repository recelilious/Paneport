// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Launch;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;
using static Paneport.Core.Tests.Library.LibraryWorkspace;

namespace Paneport.Core.Tests.Texts;

/// <summary>
/// With Chinese texts, the page's sentence is Chinese and the log stays English
/// (<c>docs/design/app-shell.md</c> section 5.1).
/// </summary>
public sealed class ChineseLogTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARefusedImportIsSaidInChineseAndLoggedInEnglish()
    {
        using var chinese = EnglishTexts.Chinese();
        using var workspace = new ImportWorkspace();

        // A first import, so that the log holds lines of the importer.
        await workspace.ImportAsync("Orchard", "clean");
        workspace.FreeBytes = 10;
        var candidate = await workspace.Importer.InspectAsync(workspace.Outside("Lantern", "clean"), Token);

        var refusal = await Assert.ThrowsAsync<ImportException>(
            () => workspace.Importer.ImportAsync(candidate, "game.exe", "Lantern", null, Token));

        Assert.Equal(AddTexts.NotEnoughSpaceToCopy, refusal.Message);
        AssertChinese(refusal.Message);
        AssertEnglish(workspace.Log);
    }

    [Fact]
    public async Task AFailedDownloadIsSaidInChineseAndLoggedInEnglish()
    {
        using var chinese = EnglishTexts.Chinese();
        await using var workspace = new LibraryWorkspace();
        // Content that names a file outside the install folder, which the run refuses and logs.
        workspace.Offer(new SyntheticDepot().AddFile("..\\outside.bin", 1500, seed: 1));
        workspace.LogOn();
        var library = await workspace.StartAsync();
        using var watcher = new StateWatcher(library);

        await library.InstallAsync(AppId, Token);
        var state = await watcher.WhenAsync(state => state.IsStatus(AppId, InstallStatus.Failed));

        var note = state.DownloadOf(AppId)!.Note!;
        Assert.Equal(DownloadTexts.UnsafePath, note);
        AssertChinese(note);
        AssertEnglish(workspace.Log);
    }

    [Fact]
    public async Task ARefusedLaunchIsSaidInChineseAndLoggedInEnglish()
    {
        using var chinese = EnglishTexts.Chinese();
        using var workspace = new ImportWorkspace();
        var host = new FakeRuntimeHost { JitStatus = new JitStatus { State = JitState.Ready } };
        var session = new FakeGameSession();
        var jit = new JitFlow(host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, workspace.Log);
        var controller = new GameSessionController(
            workspace.Compat,
            workspace.Importer,
            host,
            jit,
            new FakePrefixInstaller(),
            session,
            session,
            new FakeSettingsStore(),
            Path.Combine(workspace.Root, "shader-caches"),
            new FakeUiDispatcher(),
            TimeProvider.System,
            workspace.Log,
            new FakeSteamLaunchSource(),
            new FakeValveClientCacheCleaner());
        var id = await workspace.ImportAsync("Marked", "steam-api-file");

        await controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, controller.Phase);
        AssertChinese(controller.Message);
        AssertEnglish(workspace.Log);
    }

    private static void AssertChinese(string text) => Assert.Contains(text, character => character is >= '一' and <= '鿿');

    private static void AssertEnglish(RecordingLog log)
    {
        Assert.NotEmpty(log.Lines);
        Assert.All(log.Lines, line => Assert.DoesNotContain(line.Message, character => character is >= '　'));
    }
}
