// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The page after a game, which the frame makes.</summary>
public sealed class FrameGameEndTests : IDisposable
{
    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public FrameGameEndTests()
    {
        _fixture.Fakes.Games = _games.Games;
        _fixture.Fakes.ImportedTitles = _games.Workspace.Library;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task TheEndOfAGameIsToldAlsoWhileTheFrameIsHidden()
    {
        var id = await PlayableAsync();
        await _fixture.ShowAsync();
        var frame = _fixture.Frame;
        await _games.Controller.LaunchAsync(id, Token);
        frame.Hide();
        _games.Fakes.Time.Advance(TimeSpan.FromMinutes(7));
        Assert.Null(frame.GameEnd);

        End();

        var page = frame.GameEnd!;
        Assert.Equal(("Orchard has ended", "Orchard", CoverColors.For(id)), (page.Heading, page.Name, page.Colors));
        Assert.StartsWith("You played for 7 minutes.", page.Text, StringComparison.Ordinal);

        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1));

        Assert.Same(page, frame.GameEnd);
        Assert.Contains(GameSessionController.LeftBehindNotice, page.Text, StringComparison.Ordinal);

        page.Close.Command.Execute(null);
        Assert.Contains("EndApp", _games.Session.Calls);
    }

    [Fact]
    public async Task AGameThatTheShelfNeverListedHasNoName()
    {
        var id = await PlayableAsync();
        var frame = _fixture.Frame;
        await _games.Controller.LaunchAsync(id, Token);

        End();

        Assert.Equal(("The game has ended", null), (frame.GameEnd!.Heading, frame.GameEnd.Name));
    }

    // S8.6.4: the frame hands the page the controller's sentence, also when a cause comes later.
    [Fact]
    public async Task AGameStartedWithoutSteamThatEndedAtOnceMayNeedIt()
    {
        const string Sentence = "It was started without Steam, and may need it.";
        var entry = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = "Orchard.exe" },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { Ceg = CegStatus.No },
        };
        _games.Workspace.Review(
            $"steam-{TestEntries.SteamAppId}",
            System.Text.Encoding.UTF8.GetString(TitleEntryJson.Write(entry, CompatLayer.Bundled)));
        using var folder = new TemporaryFolder();
        await _games.Source.SetWithoutSteamAsync(TestEntries.SteamAppId, _games.Workspace.Compat, folder.Path);
        var frame = _fixture.Frame;
        await _games.Controller.LaunchAsync(TestEntries.SteamId, Token);

        End();

        Assert.Contains(Sentence, frame.GameEnd!.Text, StringComparison.Ordinal);
        Assert.Null(_games.Controller.MayBeIncompleteNote);
    }

    [Fact]
    public async Task AnAddedGameThatEndedAtOnceSaysWhatMayBeWrongAndFollowsALaterLine()
    {
        var id = await PlayableAsync();
        var frame = _fixture.Frame;
        await _games.Controller.LaunchAsync(id, Token);
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 1, _games.Session.Process, 0));
        _games.Dispatcher.RunPending();
        var page = frame.GameEnd!;
        Assert.Contains(GameEndTexts.FilesMayBeIncomplete, page.Text, StringComparison.Ordinal);

        const string Line = HostLogEntry.CapturedPrefix + "Library example.dll (which is needed by \"x\") not found";
        _games.Fakes.Host.RaiseLines([new(LogLevel.Warning, 1, Line, HostLineSource.Runtime)]);

        Assert.Same(page, frame.GameEnd);
        Assert.Contains(GameEndTexts.FileMayBeMissing("example.dll"), page.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(GameEndTexts.FilesMayBeIncomplete, page.Text, StringComparison.Ordinal);
    }

    private async Task<TitleId> PlayableAsync()
    {
        var id = await _games.Workspace.ImportAsync("Orchard", "clean");
        return id;
    }

    private void End()
    {
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, _games.Session.Process, 0));
        _games.Dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _games.Controller.Phase);
    }
}
