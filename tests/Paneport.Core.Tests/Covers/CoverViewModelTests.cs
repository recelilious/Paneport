// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.Covers;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Shelf;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Covers;

/// <summary>The cover that each page of the shelf's frame shows.</summary>
public sealed class CoverViewModelTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;
    private const string Name = "Harbor Lights";

    private readonly TemporaryFolder _caches = new();
    private readonly FakeCoverSource _source = new();
    private readonly ShelfFixture _fixture = new();
    private readonly CoverStore _covers;

    public CoverViewModelTests()
    {
        _covers = new CoverStore(_caches.Path, _source, () => true, _fixture.Fakes.Time, _fixture.Fakes.Log);
        _fixture.Fakes.Covers = _covers;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SteamTitle Absent => SteamSamples.Owned(Id, Name, size: 8_100_000_000) with { Cover = "first.jpg" };

    private static SteamTitle Outdated =>
        SteamSamples.Installed(Id, Name) with { IsUpdatePending = true, Cover = "first.jpg" };

    private TitleCover First => _covers.Of(Id, "first.jpg")!;

    public void Dispose()
    {
        _covers.Dispose();
        _caches.Dispose();
    }

    [Fact]
    public async Task ARowHasTheCoverOfItsTitle()
    {
        await _fixture.ShowAsync();
        _fixture.Publish([Absent, SteamSamples.Owned(Id + 1, "Quiet Orchard")]);

        Assert.Equal(First, _fixture.Row(Name).Cover);
        Assert.Null(_fixture.Row("Quiet Orchard").Cover);

        _fixture.Publish([Absent with { Cover = "second.jpg" }]);

        Assert.Equal(_covers.Of(Id, "second.jpg"), _fixture.Row(Name).Cover);
    }

    [Fact]
    public async Task ARowWithoutCoversHasNone()
    {
        _fixture.Fakes.Covers = null;
        await _fixture.ShowAsync();

        _fixture.Publish([Absent]);

        Assert.Null(_fixture.Row(Name).Cover);
    }

    [Fact]
    public async Task ANewRoundReachesARowWhoseTitleDidNotChange()
    {
        await _fixture.ShowAsync();
        var title = Absent;
        _fixture.Publish([title]);
        var row = _fixture.Row(Name);
        var changes = Changes(row, nameof(row.Cover));
        var before = row.Cover;
        await FailAsync(row.Cover!);

        _covers.TryAgain();
        _fixture.Advance(TimeSpan.FromMinutes(1));
        _fixture.Advance(TimeSpan.FromMinutes(1));

        Assert.NotEqual(before, row.Cover);
        Assert.Equal(First, row.Cover);
        Assert.Single(changes);
    }

    [Fact]
    public async Task APullAsksAgainForWhatFailed()
    {
        await _fixture.ShowAsync();
        _fixture.Publish([Absent]);
        var row = _fixture.Row(Name);
        var before = row.Cover;
        await FailAsync(row.Cover!);

        await _fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        _fixture.Run();

        Assert.Equal(1, _covers.Round);
        Assert.NotEqual(before, row.Cover);
    }

    [Fact]
    public async Task ADownloadAndAKnownUpdateHaveTheirCovers()
    {
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(FrameTabKind.Downloads);
        var page = (DownloadsPageViewModel)_fixture.Frame.SelectedPages.Top;

        _fixture.Publish([Absent], SteamSamples.Download(Id, Name, InstallStatus.Downloading));
        Assert.Equal(First, Assert.Single(Assert.Single(page.Groups).Rows).Cover);

        _fixture.Publish([Outdated with { Cover = "second.jpg" }]);
        Assert.Equal(_covers.Of(Id, "second.jpg"), Assert.Single(Assert.Single(page.Groups).Rows).Cover);
    }

    [Fact]
    public async Task TheStripHasTheCoverOfItsDownloadBeforeItComesUp()
    {
        await _fixture.ShowAsync();
        var strip = _fixture.Frame.Strip;
        var atTheStart = new List<TitleCover?>();
        strip.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(strip.HasDownload))
            {
                atTheStart.Add(strip.Cover);
            }
        };

        _fixture.Publish([Absent], SteamSamples.Download(Id, Name, InstallStatus.Downloading));
        Assert.Equal(First, strip.Cover);
        Assert.Equal(First, Assert.Single(atTheStart));

        _fixture.Publish([Absent]);
        Assert.Null(strip.Cover);
    }

    [Fact]
    public async Task ATitlesPageHasItsCover()
    {
        await _fixture.ShowAsync();
        _fixture.Publish([Absent]);
        await _fixture.Row(Name).OpenCommand.ExecuteAsync(null);
        _fixture.Run();
        var page = (TitlePageViewModel)_fixture.Frame.SelectedPages.Top;

        Assert.Equal(First, page.Cover);

        _fixture.Publish([Absent with { Cover = "second.jpg" }]);

        Assert.Equal(_covers.Of(Id, "second.jpg"), page.Cover);
    }

    [Fact]
    public async Task ThePageAfterAGameHasTheCoverOfItsRow()
    {
        using var games = new SteamGameFixture();
        _fixture.Fakes.Games = games.Games;
        await games.Files.DirectAsync(Id);
        await games.PrepareDirectAsync(Id);
        await _fixture.ShowAsync();
        _fixture.Publish([SteamSamples.Installed(Id, Name) with { Cover = "first.jpg" }]);
        var frame = _fixture.Frame;
        await games.Controller.LaunchAsync(TitleId.Steam(Id), Token);

        games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, games.Session.Process, 0));
        games.Dispatcher.RunPending();

        Assert.Equal((Name, First), (frame.GameEnd!.Name, frame.GameEnd.Cover));
    }

    // The first list that names the covers may come while the page of the title is open, and then no row reads it.
    [Fact]
    public async Task ThePageAfterAGameHasTheCoverThatTheLibraryNamesByThen()
    {
        using var games = new SteamGameFixture();
        _fixture.Fakes.Games = games.Games;
        await games.Files.DirectAsync(Id);
        await games.PrepareDirectAsync(Id);
        await _fixture.ShowAsync();
        var title = SteamSamples.Installed(Id, Name);
        _fixture.Publish([title]);
        var row = _fixture.Row(Name);
        await row.OpenCommand.ExecuteAsync(null);
        _fixture.Run();
        _fixture.Publish([title with { Cover = "first.jpg" }]);
        Assert.Null(row.Cover);
        await games.Controller.LaunchAsync(TitleId.Steam(Id), Token);

        games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, games.Session.Process, 0));
        games.Dispatcher.RunPending();

        Assert.Equal((Name, First), (_fixture.Frame.GameEnd!.Name, _fixture.Frame.GameEnd.Cover));
    }

    private static List<string> Changes(INotifyPropertyChanged model, string property)
    {
        var changes = new List<string>();
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == property)
            {
                changes.Add(property);
            }
        };
        return changes;
    }

    // A load that fails, after which TryAgain has something to try.
    private async Task FailAsync(TitleCover cover)
    {
        _source.Answer = static (_, _) => Task.FromException<byte[]?>(new IOException("No server could be reached."));
        Assert.Null(await cover.OpenAsync(Token).WaitAsync(TimeSpan.FromSeconds(10), Token));
    }
}
