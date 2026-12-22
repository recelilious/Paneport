// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Specialized;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.SteamLibraryPages;

// S7.1.8: the Library page over the Steam library: its Steam line, the downloads button, the filter
// and the search, the list that holds imported and Steam titles together, and rows that change in
// place.
public sealed class SteamLibraryViewModelTests
{
    private static readonly SteamTitle s_lantern = SteamSamples.Owned(SteamSamples.FirstId, "Lantern Test App");
    private static readonly SteamTitle s_orchard = SteamSamples.Owned(SteamSamples.FirstId + 1, "orchard Test App");
    private static readonly SteamTitle s_tool = SteamSamples.Owned(SteamSamples.FirstId + 2, "Mapping Test Tool", "tool");

    [Fact]
    public async Task SignedOutTheLineOffersTheSignIn()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Sign in to Steam to install your games.", page.SteamLine);
        Assert.True(page.CanSignIn);
        Assert.False(page.CanRefresh);
        Assert.True(page.HasSteam);
    }

    [Fact]
    public async Task ASavedSignInThatConnectsSaysSo()
    {
        var fixture = new SteamPageFixture();
        fixture.Steam.Status = new SteamSessionStatus(SteamSessionState.Connecting, SignInSaved: true, SteamTransport.None, Problem: null);
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Connecting to Steam", page.SteamLine);
        Assert.False(page.CanSignIn);
    }

    [Fact]
    public async Task OfflineTheLineOffersToTryAgain()
    {
        var fixture = new SteamPageFixture();
        fixture.Steam.Status = new SteamSessionStatus(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: null);
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Paneport cannot reach Steam. The list may be out of date.", page.SteamLine);
        Assert.True(page.CanRetry);
        Assert.False(page.CanSignIn || page.CanRefresh);

        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal(1, fixture.Steam.ResumeCalls);

        fixture.Steam.Status = new SteamSessionStatus(SteamSessionState.Connecting, SignInSaved: true, SteamTransport.None, Problem: null);
        fixture.Dispatcher.RunPending();
        Assert.False(page.CanRetry);
    }

    // C2: the text for an empty list follows the sign-in and the sync, as the line above it does.
    [Fact]
    public async Task AnEmptyListNeverTellsASignedInUserToSignIn()
    {
        var fixture = new SteamPageFixture();
        var page = new LibraryViewModel(
            new FakeLibraryService([]), fixture.Navigator, fixture.Fakes.Log, steamLibrary: fixture.Services, steamService: fixture.Steam);
        fixture.Steam.Status = new SteamSessionStatus(SteamSessionState.Connecting, SignInSaved: true, SteamTransport.None, Problem: null);
        await fixture.ShowAsync(page);
        Assert.Equal(string.Empty, page.EmptyText);

        fixture.SignedIn();
        fixture.Publish(new SteamLibraryState([], []) { IsSyncing = true });
        Assert.Equal("Reading your library from Steam", page.SteamLine);
        Assert.Equal(string.Empty, page.EmptyText);

        fixture.Publish(new SteamLibraryState([], []) { SyncProblem = "Steam did not answer." });
        Assert.Equal(string.Empty, page.EmptyText);

        fixture.Publish(SteamSamples.State([]) with { SyncGap = LibraryTexts.NotFetched(3) });
        Assert.Equal(string.Empty, page.EmptyText);

        fixture.Publish(SteamSamples.State([]));
        Assert.Equal("Your Steam library has no games that Paneport lists.", page.EmptyText);
    }

    [Fact]
    public async Task ASyncShowsThatTheLibraryIsBeingRead()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Publish(new SteamLibraryState([], []) { IsSyncing = true });
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Reading your library from Steam", page.SteamLine);
        Assert.False(page.CanRefresh);
    }

    [Fact]
    public async Task AFailedSyncShowsItsTextAndThatTheListMayBeOld()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Publish(new SteamLibraryState([], []) { SyncProblem = "Steam did not answer." });
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Steam did not answer. The list may be out of date.", page.SteamLine);
        Assert.True(page.CanRefresh);
    }

    [Fact]
    public async Task ASyncThatCouldNotFetchEveryAppShowsItsAgeAndWhatIsMissing()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Publish(SteamSamples.State([s_lantern]) with { SyncGap = LibraryTexts.NotFetched(2) });
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal(
            "Updated 5 minutes ago. Steam's information for 2 apps could not be fetched, so games may be missing or out of date.",
            page.SteamLine);
        Assert.True(page.CanRefresh);
    }

    [Fact]
    public async Task OtherwiseTheLineSaysWhenTheListWasRead()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Publish(SteamSamples.State([s_lantern]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal("Updated 5 minutes ago", page.SteamLine);
        Assert.True(page.CanRefresh);

        fixture.Time.Advance(TimeSpan.FromHours(3));
        fixture.Publish(SteamSamples.State([s_lantern]));

        Assert.Equal("Updated 3 hours ago", page.SteamLine);
    }

    [Fact]
    public async Task TheAgeFollowsTheClockWhileThePageIsShownAndStopsWhenItIsHidden()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Publish(SteamSamples.State([s_lantern]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());
        Assert.Equal("Updated 5 minutes ago", page.SteamLine);
        Assert.Equal(1, fixture.Time.ActiveTimers);

        fixture.Time.Advance(TimeSpan.FromMinutes(1));
        fixture.Dispatcher.RunPending();
        Assert.Equal("Updated 6 minutes ago", page.SteamLine);

        fixture.Time.Advance(TimeSpan.FromMinutes(54));
        fixture.Dispatcher.RunPending();
        Assert.Equal("Updated 1 hour ago", page.SteamLine);

        page.NotifyHidden();
        Assert.Equal(0, fixture.Time.ActiveTimers);
        fixture.Time.Advance(TimeSpan.FromHours(2));
        fixture.Dispatcher.RunPending();
        Assert.Equal("Updated 1 hour ago", page.SteamLine);

        page.NotifyShown();
        Assert.Equal("Updated 3 hours ago", page.SteamLine);
        Assert.Equal(1, fixture.Time.ActiveTimers);
    }

    [Fact]
    public async Task RefreshReadsTheListAgain()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(["sync"], fixture.Library.Calls);
    }

    [Fact]
    public async Task ARefreshThatThrowsNeverReachesThePage()
    {
        var fixture = new SteamPageFixture();
        fixture.SignedIn();
        fixture.Library.Failure = new InvalidOperationException("secret detail");
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("secret detail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheSignInButtonOpensTheSignInPage()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.SignInCommand.ExecuteAsync(null);

        Assert.IsType<SignInViewModel>(Assert.Single(fixture.Navigator.Pushed));
    }

    [Fact]
    public async Task ThereIsNoDownloadsButtonWithoutDownloads()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.False(page.HasDownloads);
        Assert.Equal(string.Empty, page.DownloadsLine);
    }

    [Theory]
    [InlineData(InstallStatus.Downloading, 1, "Downloading Lantern Test App, 42%")]
    [InlineData(InstallStatus.Queued, 1, "1 download waiting")]
    [InlineData(InstallStatus.Queued, 3, "3 downloads waiting")]
    [InlineData(InstallStatus.Paused, 2, "2 downloads paused")]
    [InlineData(InstallStatus.Failed, 1, "1 download failed")]
    public async Task TheDownloadsButtonSaysWhatTheDownloadsDo(InstallStatus status, int count, string expected)
    {
        var fixture = new SteamPageFixture();
        var downloads = Enumerable.Range(0, count)
            .Select(index => SteamSamples.Download(SteamSamples.FirstId + (uint)index, "Lantern Test App", status, 0.42))
            .ToArray();
        fixture.Library.Publish(SteamSamples.State([s_lantern], downloads));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.True(page.HasDownloads);
        Assert.Equal(expected, page.DownloadsLine);
    }

    [Fact]
    public async Task TheDownloadsButtonOpensTheDownloadsPage()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.OpenDownloadsCommand.ExecuteAsync(null);

        Assert.IsType<DownloadsViewModel>(Assert.Single(fixture.Navigator.Pushed));
    }

    [Fact]
    public async Task GamesShowsGamesAndUnknownTypesAndEverythingAlsoShowsTools()
    {
        var fixture = new SteamPageFixture();
        var unknown = SteamSamples.Owned(SteamSamples.FirstId + 3, "Zephyr Test App", "somethingnew");
        var demo = SteamSamples.Owned(SteamSamples.FirstId + 4, "Beacon Test Demo", "demo");
        var withoutType = SteamSamples.Owned(SteamSamples.FirstId + 5, "Quill Test App", string.Empty);
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_tool, unknown, demo, withoutType]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal(LibraryFilter.Games, page.Filter);
        Assert.Equal(
            ["Beacon Test Demo", "Lantern Test App", "Local Sample", "Quill Test App", "Zephyr Test App"],
            page.Titles.Select(title => title.Name));

        page.ChooseFilterCommand.Execute(page.Filters.Single(option => option.Filter == LibraryFilter.Everything));

        Assert.Contains("Mapping Test Tool", page.Titles.Select(title => title.Name));
        Assert.Equal(6, page.Titles.Count);
        Assert.Equal([false, false, true], page.Filters.Select(option => option.IsSelected));
    }

    [Fact]
    public async Task InstalledShowsTheInstalledTitlesAndTheImportedOnes()
    {
        var fixture = new SteamPageFixture();
        var installed = SteamSamples.Installed(SteamSamples.FirstId + 6, "Harbor Test App");
        fixture.Library.Publish(SteamSamples.State([s_lantern, installed]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        page.ChooseFilterCommand.Execute(page.Filters.Single(option => option.Filter == LibraryFilter.Installed));

        Assert.Equal(
            new[] { "Harbor Test App", TestTitles.Local.Name }.Order(StringComparer.OrdinalIgnoreCase),
            page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task TheSearchKeepsTheTitlesWhoseNamesHoldTheTextWhateverItsCase()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_orchard]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        page.SearchText = "ORCHARD";

        Assert.Equal(["orchard Test App"], page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task ImportedAndSteamTitlesAreListedTogetherByName()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_orchard, s_lantern]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        var expected = new[] { TestTitles.Local.Name, s_lantern.Name, s_orchard.Name }.Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected, page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task ASourceThatListsSteamTitlesToolGivesItsLocalOnesOnly()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        Assert.Equal([TestTitles.Local.Name], page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task AnEmptyLibraryAndASearchWithoutAMatchSayDifferentThings()
    {
        var fixture = new SteamPageFixture();
        fixture.Fakes.Library.Failure = null;
        var empty = new FakeLibraryService([]);
        var page = new LibraryViewModel(empty, fixture.Navigator, fixture.Fakes.Log, steamLibrary: fixture.Services, steamService: fixture.Steam);
        await fixture.ShowAsync(page);

        Assert.Equal("Your library is empty. Sign in to Steam to see your games.", page.EmptyText);

        fixture.Publish(SteamSamples.State([s_lantern]));
        page.SearchText = "nothing like it";

        Assert.Equal("No title matches. Change the search or the choice above.", page.EmptyText);

        page.SearchText = string.Empty;

        Assert.Equal(string.Empty, page.EmptyText);
    }

    [Fact]
    public async Task OpeningASteamTitleShowsItsSteamPage()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.OpenTitleCommand.ExecuteAsync(page.Titles.Single(title => title.Name == s_lantern.Name));

        var details = Assert.IsType<SteamTitleDetailsViewModel>(Assert.Single(fixture.Navigator.Pushed));
        Assert.Equal(s_lantern.Name, details.Header);
    }

    [Fact]
    public async Task OpeningAnImportedTitleShowsTheLocalPage()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        await page.OpenTitleCommand.ExecuteAsync(page.Titles.Single());

        Assert.IsType<TitleDetailsViewModel>(Assert.Single(fixture.Navigator.Pushed));
    }

    [Fact]
    public async Task ProgressChangesTheTextOfOneRowAndNothingOfTheList()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_orchard]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());
        var row = page.Titles.Single(title => title.Name == s_lantern.Name);
        var before = page.Titles.ToList();
        var changes = new List<NotifyCollectionChangedEventArgs>();
        page.Titles.CollectionChanged += (_, change) => changes.Add(change);
        var shown = new List<string>();
        row.PropertyChanged += (_, change) => shown.Add(change.PropertyName ?? string.Empty);

        fixture.Publish(SteamSamples.State([SteamSamples.WithState(s_lantern, InstallState.Downloading(0.42)), s_orchard]));

        Assert.Empty(changes);
        Assert.Equal(before, page.Titles);
        Assert.Same(row, page.Titles.Single(title => title.Name == s_lantern.Name));
        Assert.Equal("Downloading, 42%", row.InstallStateText);
        Assert.NotEmpty(shown);
    }

    [Fact]
    public async Task FiveThousandTitlesTakeProgressWithoutAChangeOfTheList()
    {
        var fixture = new SteamPageFixture();
        var titles = Enumerable.Range(0, 5_000)
            .Select(index => SteamSamples.Owned(SteamSamples.FirstId + (uint)index, $"Test App {index:D4}"))
            .ToArray();
        fixture.Library.Publish(SteamSamples.State(titles));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());
        Assert.Equal(5_001, page.Titles.Count);
        var changes = 0;
        page.Titles.CollectionChanged += (_, _) => changes++;

        for (var step = 1; step <= 20; step++)
        {
            titles[2_500] = SteamSamples.WithState(titles[2_500], InstallState.Downloading(step / 20.0));
            fixture.Publish(SteamSamples.State(titles));
        }

        Assert.Equal(0, changes);
        Assert.Equal("Downloading, 100%", page.Titles.Single(title => title.Name == "Test App 2500").InstallStateText);
    }

    [Fact]
    public async Task ANewTitleIsInsertedWhereItBelongsAndTheOthersStayInPlace()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_orchard]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());
        var rows = page.Titles.ToList();
        var changes = new List<NotifyCollectionChangedEventArgs>();
        page.Titles.CollectionChanged += (_, change) => changes.Add(change);

        fixture.Publish(SteamSamples.State([s_lantern, s_orchard, SteamSamples.Owned(SteamSamples.FirstId + 9, "Mango Test App")]));

        var change = Assert.Single(changes);
        Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
        Assert.All(rows, row => Assert.Contains(row, page.Titles));
        Assert.Equal(
            ["Lantern Test App", "Local Sample", "Mango Test App", "orchard Test App"],
            page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task ARemovedTitleLeavesOneRowAndARenamedOneMoves()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_orchard]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        fixture.Publish(SteamSamples.State([s_lantern with { Name = "Zebra Test App" }]));

        Assert.Equal(["Local Sample", "Zebra Test App"], page.Titles.Select(title => title.Name));
    }

    [Fact]
    public async Task APageThatIsNotShownFollowsNothingAndReadsAfreshWhenShownAgain()
    {
        var fixture = new SteamPageFixture();
        fixture.Library.Publish(SteamSamples.State([s_lantern]));
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());
        Assert.Equal(1, fixture.Library.Listeners);

        page.NotifyHidden();
        Assert.Equal(0, fixture.Library.Listeners);
        fixture.Library.Publish(SteamSamples.State([s_lantern, s_orchard]));
        fixture.Dispatcher.RunPending();

        Assert.DoesNotContain(page.Titles, title => title.Name == s_orchard.Name);

        page.NotifyShown();

        Assert.Contains(page.Titles, title => title.Name == s_orchard.Name);
        Assert.Equal(1, fixture.Library.Listeners);
    }

    [Fact]
    public async Task ManyChangesBeforeTheUiThreadRunsMakeOneRefresh()
    {
        var fixture = new SteamPageFixture();
        var page = await fixture.ShowAsync(fixture.NewLibraryPage());

        for (var step = 0; step < 50; step++)
        {
            fixture.Library.Publish(SteamSamples.State([s_lantern]));
        }

        Assert.Equal(1, fixture.Dispatcher.Pending);
        fixture.Dispatcher.RunPending();
        Assert.Contains(page.Titles, title => title.Name == s_lantern.Name);
    }

    [Fact]
    public async Task APageWithoutTheSteamLibraryHidesEverythingOfIt()
    {
        var fixture = new SteamPageFixture();
        var page = new LibraryViewModel(fixture.Fakes.Library, fixture.Navigator, fixture.Fakes.Log);
        await page.LoadAsync(CancellationToken.None);

        Assert.False(page.HasSteam);
        Assert.Equal(string.Empty, page.SteamLine);
        Assert.Equal(string.Empty, page.EmptyText);
        Assert.Equal(TestTitles.All.Count, page.Titles.Count);
        Assert.All(page.Titles, title => Assert.True(title.ShowsLaunchPath));
    }
}
