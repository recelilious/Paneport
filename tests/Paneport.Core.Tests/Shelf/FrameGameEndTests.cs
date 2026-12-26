// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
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

    private async Task<TitleId> PlayableAsync()
    {
        var id = await _games.Workspace.ImportAsync("Orchard", "clean");
        await _games.Workspace.Importer.DeclareNoCegAsync(id, true, Token);
        return id;
    }

    private void End()
    {
        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, _games.Session.Process, 0));
        _games.Dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _games.Controller.Phase);
    }
}
