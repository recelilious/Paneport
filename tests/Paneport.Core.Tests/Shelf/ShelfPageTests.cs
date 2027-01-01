// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The head of the shelf, its menus, its empty states and its trouble line.</summary>
public sealed class ShelfPageTests
{
    private const uint Id = SteamSamples.FirstId;

    [Theory]
    [InlineData(JitState.Ready, "Ready to play")]
    [InlineData(JitState.NotDebugged, "The first start takes a few seconds to prepare")]
    [InlineData(JitState.Verifying, "The first start takes a few seconds to prepare")]
    [InlineData(JitState.Failed, "Close and reopen Paneport to play")]
    public async Task TheLineUnderTheHeadingFollowsThePreparation(JitState state, string line)
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();

        fixture.Fakes.Host.JitStatus = new JitStatus { State = state };
        fixture.Fakes.Jit.Refresh();

        Assert.Equal(line, fixture.Shelf.Subtitle);
    }

    [Fact]
    public async Task APreparationThatCannotBeReadShowsNoLine()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Fakes.Host.JitUnreadable = true;

        await fixture.ShowAsync();

        Assert.Equal("", fixture.Shelf.Subtitle);
    }

    [Fact]
    public async Task AnEmptyShelfHasNothingToStartAndShowsNoLine()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        await fixture.ShowAsync();
        Assert.Equal("", fixture.Shelf.Subtitle);

        fixture.Publish([SteamSamples.Owned(Id, "Alpha")]);
        Assert.Equal("Ready to play", fixture.Shelf.Subtitle);

        fixture.Publish([]);
        Assert.Equal("", fixture.Shelf.Subtitle);
    }

    [Fact]
    public async Task ASignedOutShelfOffersTheSignInAndAProgramFromAFile()
    {
        var fixture = new ShelfFixture();
        using var games = new SteamGameFixture();
        fixture.Fakes.Games = games.Games;

        await fixture.ShowAsync();

        var empty = fixture.Shelf.Empty!;
        Assert.Equal(("Nothing here yet", "Sign in to Steam to see your games, or add a program from a file."), (empty.Title, empty.Detail));
        Assert.Equal(["Sign in to Steam", "Add a program from a file"], empty.Buttons.Select(button => button.Text));
        Assert.Equal(["Get from Steam", "Add a program from a file"], fixture.Shelf.AddItems.Select(item => item.Text));

        empty.Buttons[0].Command.Execute(null);
        Assert.IsType<SignInViewModel>(fixture.Frame.SelectedPages.Top);
        fixture.Frame.SelectedPages.GoToRoot();
        fixture.Shelf.AddFromFileCommand.Execute(null);
        Assert.NotNull(fixture.Shelf.Adding);
    }

    [Fact]
    public async Task WhileTheFirstListIsReadTheEmptyShelfSaysSo()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        await fixture.ShowAsync();
        Assert.Equal("Reading your library from Steam", fixture.Shelf.Empty!.Detail);

        fixture.Library.Publish(SteamLibraryState.Empty with { IsSyncing = true });
        fixture.Run();
        Assert.Equal("Reading your library from Steam", fixture.Shelf.Empty!.Detail);

        fixture.Publish([]);
        Assert.Equal("Your Steam library has no games that Paneport lists.", fixture.Shelf.Empty!.Detail);
        Assert.Empty(fixture.Shelf.Empty.Buttons);

        fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);
        Assert.Null(fixture.Shelf.Empty);
    }

    [Fact]
    public async Task AShelfThatOnlyTheSourceEmptiesOffersEverything()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { ShelfSource = ShelfSource.Files };
        await fixture.ShowAsync();
        fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);

        var empty = fixture.Shelf.Empty!;
        Assert.Equal("Nothing from this source", empty.Title);
        var button = Assert.Single(empty.Buttons);
        Assert.Equal("Show everything", button.Text);

        button.Command.Execute(null);

        Assert.Null(fixture.Shelf.Empty);
        Assert.Equal(["Alpha"], fixture.OnDevice);
        Assert.Equal(ShelfSource.All, fixture.Fakes.Settings.Saved!.ShelfSource);
    }

    [Fact]
    public async Task WithSteamAloneChosenAnEmptyShelfSaysWhatIsWrongWithSteam()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Fakes.Settings.Saved = AppSettings.Default with { ShelfSource = ShelfSource.Steam };
        await fixture.ShowAsync();
        Assert.Equal(("Nothing from this source", ""), (fixture.Shelf.Empty!.Title, fixture.Shelf.Empty.Detail));
        Assert.Equal(["Sign in to Steam", "Show everything"], fixture.Shelf.Empty.Buttons.Select(button => button.Text));

        fixture.Fakes.Steam.Status = new SteamSessionStatus(SteamSessionState.Offline, SignInSaved: true, SteamTransport.None, Problem: null);
        fixture.Publish([]);

        Assert.Equal(("Nothing from this source", LibraryTexts.CannotReachSteam), (fixture.Shelf.Empty.Title, fixture.Shelf.Empty.Detail));
        Assert.Equal("Show everything", Assert.Single(fixture.Shelf.Empty.Buttons).Text);

        // A kept sign-in that connects, and one that nothing connects with until the player pulls the page down.
        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = SteamSessionState.Connecting };
        fixture.Run();
        Assert.Equal("Connecting to Steam", fixture.Shelf.Empty.Detail);
        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = SteamSessionState.SignedOut };
        fixture.Run();
        Assert.Equal("Not connected to Steam", fixture.Shelf.Empty.Detail);

        // One that a sign-out could not delete is used for nothing, so the player signs in.
        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { SignOutFailed = true };
        fixture.Run();
        Assert.Equal(["Sign in to Steam", "Show everything"], fixture.Shelf.Empty.Buttons.Select(button => button.Text));
    }

    [Theory]
    [InlineData(ShelfSource.All, "Alpha,Orchard")]
    [InlineData(ShelfSource.Steam, "Alpha")]
    [InlineData(ShelfSource.Files, "Orchard")]
    public async Task TheSourceFiltersAndIsKept(ShelfSource source, string names)
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();
        fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);

        fixture.Shelf.Menu[1][(int)source].Command.Execute(null);

        Assert.Equal(names.Split(','), fixture.OnDevice);
        Assert.Equal([source == ShelfSource.All, source == ShelfSource.Steam, source == ShelfSource.Files], fixture.Shelf.Menu[1].Select(item => item.IsChecked));
        Assert.Equal(source, (fixture.Fakes.Settings.Saved ?? AppSettings.Default).ShelfSource);
    }

    [Fact]
    public async Task ToolsAndSoundtracksShowOnlyWithTheSwitchWhichIsKept()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        fixture.Publish([
            SteamSamples.Owned(Id, "Game"),
            SteamSamples.Owned(Id + 1, "Tool", "Tool"),
            SteamSamples.Owned(Id + 2, "Songs", "music"),
        ]);
        Assert.Equal(["Game"], fixture.NotDownloaded);
        var toggle = fixture.Shelf.Menu[2][0];
        Assert.Equal(("Show tools and soundtracks too", false), (toggle.Text, toggle.IsChecked));

        toggle.Command.Execute(null);

        Assert.Equal(["Game", "Songs", "Tool"], fixture.NotDownloaded);
        Assert.True(fixture.Shelf.Menu[2][0].IsChecked);
        Assert.True(fixture.Fakes.Settings.Saved!.ShelfShowsTools);
    }

    [Fact]
    public async Task TheViewIsChosenAndKeptAndReadAgain()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.Settings.Saved = AppSettings.Default with { ShelfView = ShelfView.Covers };
        await fixture.ShowAsync();
        Assert.Equal(ShelfView.Covers, fixture.Shelf.View);
        Assert.Equal([false, true], fixture.Shelf.Menu[0].Select(item => item.IsChecked));

        fixture.Shelf.Menu[0][0].Command.Execute(null);

        Assert.Equal(ShelfView.List, fixture.Shelf.View);
        Assert.Equal(ShelfView.List, fixture.Fakes.Settings.Saved!.ShelfView);
    }

    [Fact]
    public async Task AChoiceOnTheShelfAndOneOnTheSettingsPageBothStay()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        await fixture.SelectAsync(FrameTabKind.Settings);
        var settings = (SettingsPageViewModel)fixture.Frame.SelectedPages.Top;

        // The Settings page holds the settings that it loaded before the shelf's choice.
        await fixture.SelectAsync(FrameTabKind.Library);
        fixture.Shelf.Menu[0][1].Command.Execute(null);
        await fixture.SelectAsync(FrameTabKind.Settings);
        SettingsPageTests.Plain(settings, "Defaults").Command!.Execute(null);
        fixture.Run();
        var defaults = Assert.IsType<DefaultsPageViewModel>(fixture.Frame.SelectedPages.Top);
        SettingsPageTests.Plain(defaults, "Frame rate when hot").Command!.Execute(null);
        fixture.Run();
        var heat = Assert.IsType<HeatPageViewModel>(fixture.Frame.SelectedPages.Top);
        SettingsPageTests.Row<HeatCurveRowViewModel>(heat, "Frame rate when hot").Choose(HeatPreset.Custom);
        await heat.Saved;
        SettingsPageTests.Row<StepperRowViewModel>(heat, "When cool").Change(90);
        await heat.Saved;

        Assert.Equal((90, ShelfView.Covers), (fixture.Fakes.Settings.Saved!.CustomHeatPoints.Normal, fixture.Fakes.Settings.Saved.ShelfView));

        await fixture.SelectAsync(FrameTabKind.Library);
        fixture.Shelf.Menu[1][1].Command.Execute(null);

        Assert.Equal(
            (90, ShelfView.Covers, ShelfSource.Steam),
            (fixture.Fakes.Settings.Saved!.CustomHeatPoints.Normal, fixture.Fakes.Settings.Saved.ShelfView, fixture.Fakes.Settings.Saved.ShelfSource));
    }

    [Fact]
    public async Task TroubleWithSteamStandsBelowTheListUntilItIsGone()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        await fixture.ShowAsync();
        fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);
        Assert.Equal("", fixture.Shelf.TroubleText);

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = SteamSessionState.Offline };
        fixture.Run();
        Assert.Equal("Paneport cannot reach Steam. The list may be out of date.", fixture.Shelf.TroubleText);

        // Pulling the page down connects again while it is offline, and reads the list otherwise.
        await fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, fixture.Fakes.Steam.ResumeCalls);
        Assert.Empty(fixture.Library.Calls);

        fixture.Fakes.Steam.Status = fixture.Fakes.Steam.Status with { State = SteamSessionState.LoggedOn };
        fixture.Run();
        Assert.Equal("", fixture.Shelf.TroubleText);
        await fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["sync"], fixture.Library.Calls);

        fixture.Library.Publish(fixture.Library.State with { SyncProblem = "Made-up problem." });
        fixture.Run();
        Assert.Equal("Made-up problem. The list may be out of date.", fixture.Shelf.TroubleText);
    }

    [Fact]
    public async Task AGapInTheListIsSaidBelowIt()
    {
        var fixture = new ShelfFixture();
        fixture.SignedIn();
        await fixture.ShowAsync();
        fixture.Library.Publish(SteamSamples.State([SteamSamples.Installed(Id, "Alpha")]) with { SyncGap = "Made-up gap." });
        fixture.Run();

        Assert.Equal("Made-up gap.", fixture.Shelf.TroubleText);
    }

    [Fact]
    public async Task ProgramsThatCannotBeReadHideNoSteamGameAndPullingDownReadsThemAgain()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Programs.Failure = new IOException("a detail that must stay out");
        await fixture.ShowAsync();
        const string Sentence = "The programs from files could not be listed. Pull down to try again.";
        Assert.Null(fixture.Shelf.LoadError);
        Assert.Equal(("Nothing here yet", Sentence), (fixture.Shelf.Empty!.Title, fixture.Shelf.Empty.Detail));

        fixture.Publish([SteamSamples.Installed(Id, "Alpha")]);
        Assert.Equal(["Alpha"], fixture.OnDevice);
        Assert.Equal(Sentence, fixture.Shelf.TroubleText);
        Assert.DoesNotContain(fixture.Fakes.Log.Lines, line => line.Message.Contains("detail", StringComparison.Ordinal));

        fixture.Programs.Failure = null;
        await fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["Alpha", "Orchard"], fixture.OnDevice);
        Assert.Equal("", fixture.Shelf.TroubleText);

        // What was listed stays when a later reading fails.
        fixture.Programs.Failure = new IOException("made up");
        await fixture.Shelf.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["Alpha", "Orchard"], fixture.OnDevice);
        Assert.Equal(Sentence, fixture.Shelf.TroubleText);
        Assert.Empty(fixture.Library.Calls);
    }

    [Fact]
    public async Task AProgramAddedWhileThePageWasCoveredIsListedOnTheReturn()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        await fixture.SelectAsync(FrameTabKind.Downloads);
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));

        await fixture.SelectAsync(FrameTabKind.Library);

        Assert.Equal(["Orchard"], fixture.OnDevice);

        fixture.Added.Clear();
        await fixture.SelectAsync(FrameTabKind.Downloads);
        await fixture.SelectAsync(FrameTabKind.Library);
        Assert.Empty(fixture.OnDevice);
    }

    [Fact]
    public async Task AHiddenPageHasNoListenerLeft()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        Assert.True(fixture.Library.Listeners > 0);

        await fixture.SelectAsync(FrameTabKind.Settings);
        Assert.Equal(0, fixture.Library.Listeners);
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);

        await fixture.SelectAsync(FrameTabKind.Search);
        Assert.Equal(1, fixture.Library.Listeners);
        fixture.Frame.Hide();
        Assert.Equal(0, fixture.Library.Listeners);
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);
    }

    [Fact]
    public async Task TheSentencesAreChineseOnAChinesePhone()
    {
        using var chinese = Paneport.Tests.Shared.EnglishTexts.Chinese();
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        fixture.Fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        await fixture.ShowAsync();
        await fixture.Store.PlayedAsync(TitleId.Local("orchard"));
        fixture.Publish([SteamSamples.Owned(Id, "Alpha", size: 5_000_000_000)]);

        Assert.Equal("已准备好，可以直接玩", fixture.Shelf.Subtitle);
        Assert.Equal(["手机里的", "还没下载好的"], fixture.Shelf.Groups.Select(group => group.Title));
        Assert.Equal("从文件添加 · 今天玩过", fixture.Row("Orchard").Line);
        Assert.Equal(("开始", "开始玩 Orchard"), (fixture.Row("Orchard").ActionText, fixture.Row("Orchard").ActionLabel));
        Assert.Equal("下载 Alpha", fixture.Row("Alpha").ActionLabel);
        Assert.Equal(["列表", "封面"], fixture.Shelf.Menu[0].Select(item => item.Text));
        Assert.Equal(["书架", "下载", "设置", "搜索"], fixture.Frame.Tabs.Select(tab => tab.Title));
        fixture.Frame.Search.Text = "zzz";
        await fixture.SelectAsync(FrameTabKind.Search);
        Assert.Equal("没有找到“zzz”", fixture.Frame.Search.NoResultText);
    }
}
