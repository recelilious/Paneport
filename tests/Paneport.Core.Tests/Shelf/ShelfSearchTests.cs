// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The search (<c>docs/design/native-pages.md</c> section 5).</summary>
public sealed class ShelfSearchTests
{
    private const uint Id = SteamSamples.FirstId;

    private static async Task<ShelfFixture> OpenAsync(ShelfSource source = ShelfSource.All)
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { ShelfSource = source };
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();
        fixture.Publish([
            SteamSamples.Installed(Id, "Harbor"),
            SteamSamples.Owned(Id + 1, "arbor"),
            SteamSamples.Owned(Id + 2, ""),
            SteamSamples.Owned(Id + 3, "Editor", "tool"),
        ]);
        await fixture.SelectAsync(FrameTabKind.Search);
        return fixture;
    }

    private static IEnumerable<string> Found(ShelfFixture fixture) => fixture.Frame.Search.Results.Select(row => row.Name);

    [Fact]
    public async Task WithoutATextEverythingOfTheScopeIsListedByNameWhateverTheShelfsSource()
    {
        var fixture = await OpenAsync(ShelfSource.Files);

        Assert.Equal(["arbor", "Harbor", "Orchard", "Steam app 4100000102"], Found(fixture));
        Assert.Equal(["All", "On this iPhone", "Not downloaded"], fixture.Frame.Search.ScopeNames);

        fixture.Frame.Search.Scope = ShelfScope.OnDevice;
        Assert.Equal(["Harbor", "Orchard"], Found(fixture));
        fixture.Frame.Search.Scope = ShelfScope.NotDownloaded;
        Assert.Equal(["arbor", "Steam app 4100000102"], Found(fixture));
    }

    [Fact]
    public async Task CapitalsDoNotMatterAndATitleWithoutANameIsFoundByItsNumber()
    {
        var fixture = await OpenAsync();

        fixture.Frame.Search.Text = " ARBOR ";
        Assert.Equal(["arbor", "Harbor"], Found(fixture));
        Assert.Equal("", fixture.Frame.Search.NoResultText);

        fixture.Frame.Search.Text = "4100000102";
        Assert.Equal(["Steam app 4100000102"], Found(fixture));
    }

    [Theory]
    [InlineData("glass tides harbor", "GLASS TIDES\u2122 Harbor: Return")]
    [InlineData("harbor glass", "GLASS TIDES\u2122 Harbor: Return")]
    [InlineData("granary vi", "Old Miller\u2019s Granary\u00AE VI")]
    [InlineData("millers old", "Old Miller\u2019s Granary\u00AE VI")]
    [InlineData("half light", "Half-Light 2")]
    [InlineData("halflight", "Half-Light 2")]
    [InlineData("half-light", "Half-Light 2")]
    [InlineData("tides-harbor", "GLASS TIDES\u2122 Harbor: Return")]
    [InlineData("fjallrav", "Fj\u00E4llr\u00E4v")]
    [InlineData("\uFF12", "Half-Light 2")]
    [InlineData("\u6D77\u6F6E", "\u73BB\u7483\u6D77\u6F6E")]
    [InlineData("#", "#one")]
    public async Task MarksPunctuationAccentsAndTheOrderOfTheWordsDoNotMatter(string text, string name)
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([
            SteamSamples.Owned(Id, "GLASS TIDES\u2122 Harbor: Return"),
            SteamSamples.Owned(Id + 1, "Old Miller\u2019s Granary\u00AE VI"),
            SteamSamples.Owned(Id + 2, "Half-Light 2"),
            SteamSamples.Owned(Id + 3, "Fj\u00E4llr\u00E4v"),
            SteamSamples.Owned(Id + 4, "\u73BB\u7483\u6D77\u6F6E"),
            SteamSamples.Owned(Id + 5, "#one"),
        ]);
        await fixture.SelectAsync(FrameTabKind.Search);

        fixture.Frame.Search.Text = text;

        Assert.Equal([name], Found(fixture));
    }

    [Fact]
    public async Task HalfOfACharacterFindsNothingAndDoesNoHarm()
    {
        var fixture = await OpenAsync();

        fixture.Frame.Search.Text = "\U0001F30A"[..1];

        Assert.Empty(Found(fixture));
    }

    [Fact]
    public async Task ARenamedTitleIsFoundByItsNewName()
    {
        var fixture = await OpenAsync();
        fixture.Frame.Search.Text = "harbor";
        Assert.Equal(["Harbor"], Found(fixture));

        fixture.Publish([SteamSamples.Installed(Id, "Lantern")]);
        Assert.Empty(Found(fixture));
        fixture.Frame.Search.Text = "lantern";

        Assert.Equal(["Lantern"], Found(fixture));
    }

    [Fact]
    public async Task AnEmptyScopeSaysSoWithoutSpeakingOfTheShelf()
    {
        using var chinese = Paneport.Tests.Shared.EnglishTexts.Chinese();
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([SteamSamples.Owned(Id, "Harbor")]);
        await fixture.SelectAsync(FrameTabKind.Search);

        fixture.Frame.Search.Scope = ShelfScope.OnDevice;

        Assert.Empty(Found(fixture));
        Assert.Equal("\u8FD9\u91CC\u8FD8\u6CA1\u6709\u5185\u5BB9", fixture.Frame.Search.NoResultText);
    }

    [Fact]
    public async Task NoResultSaysWhatWasLookedFor()
    {
        var fixture = await OpenAsync();

        fixture.Frame.Search.Text = "orchard";
        fixture.Frame.Search.Scope = ShelfScope.NotDownloaded;

        Assert.Empty(Found(fixture));
        Assert.Equal("Nothing found for \"orchard\"", fixture.Frame.Search.NoResultText);
    }

    [Fact]
    public async Task TheSearchFollowsTheSwitchForTools()
    {
        var fixture = await OpenAsync();
        fixture.Frame.Search.Text = "editor";
        Assert.Empty(Found(fixture));

        await fixture.SelectAsync(FrameTabKind.Library);
        fixture.Shelf.Menu[2][0].Command.Execute(null);
        await fixture.SelectAsync(FrameTabKind.Search);

        Assert.Equal(["Editor"], Found(fixture));
    }

    [Fact]
    public async Task TheSharedRowsChangeInPlaceAndProgressReplacesNoResults()
    {
        var fixture = await OpenAsync();
        var results = fixture.Frame.Search.Results;

        fixture.Publish([
            SteamSamples.Installed(Id, "Harbor"),
            SteamSamples.Owned(Id + 1, "arbor", size: 1_000),
            SteamSamples.Owned(Id + 2, ""),
            SteamSamples.Owned(Id + 3, "Editor", "tool"),
        ]);

        Assert.Same(results, fixture.Frame.Search.Results);
        Assert.Equal("1.0 KB", results[0].Line);
        await fixture.SelectAsync(FrameTabKind.Library);
        Assert.Same(results[0], fixture.Row("arbor"));
    }

    [Fact]
    public async Task ARefusalShowsOnTheSearchToo()
    {
        var fixture = await OpenAsync();
        fixture.Library.InstallAnswer = InstallAnswer.Refused("Made-up refusal.");

        await fixture.Frame.Search.Results.Single(row => row.Name == "arbor").RunCommand.ExecuteAsync(null);

        Assert.Equal("Made-up refusal.", fixture.Frame.Search.Refusal);
        fixture.Frame.Search.DismissRefusalCommand.Execute(null);
        Assert.Equal("", fixture.Frame.Search.Refusal);
    }

    [Theory]
    [InlineData(SteamSessionState.LoggedOn, true, true)]
    [InlineData(SteamSessionState.Connecting, true, false)]
    [InlineData(SteamSessionState.Offline, true, false)]
    public async Task GetFromSteamOpensTheSearchOfWhatIsNotDownloaded(SteamSessionState state, bool saved, bool signedIn)
    {
        var fixture = await OpenAsync();
        fixture.Fakes.Steam.SignInState = signedIn ? SteamSignInState.SignedIn : SteamSignInState.SignedOut;
        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = state, SignInSaved = saved };
        fixture.Frame.Search.Text = "harbor";
        await fixture.SelectAsync(FrameTabKind.Library);

        fixture.Shelf.AddItems[0].Command.Execute(null);

        Assert.Equal(FrameTabKind.Search, fixture.Frame.SelectedTab);
        Assert.Equal((ShelfScope.NotDownloaded, ""), (fixture.Frame.Search.Scope, fixture.Frame.Search.Text));
        Assert.Equal(["arbor", "Steam app 4100000102"], Found(fixture));
    }

    [Fact]
    public async Task GetFromSteamOpensTheSignInForAPlayerWhoIsNotSignedIn()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();

        fixture.Shelf.AddItems[0].Command.Execute(null);

        Assert.Equal(FrameTabKind.Library, fixture.Frame.SelectedTab);
        Assert.IsType<ViewModels.SignInViewModel>(fixture.Frame.SelectedPages.Top);
    }
}
