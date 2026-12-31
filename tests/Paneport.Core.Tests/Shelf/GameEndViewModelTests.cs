// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>What the player reads after a game.</summary>
public sealed class GameEndViewModelTests
{
    private static readonly TitleId s_id = TitleId.Local("orchard");
    private static readonly string s_gap = Environment.NewLine + Environment.NewLine;

    [Theory]
    [InlineData(GameEndKind.Ended, "Orchard has ended", "The game has ended")]
    [InlineData(GameEndKind.ClosedByItself, "Orchard closed by itself", "The game closed by itself")]
    [InlineData(GameEndKind.NotStarted, "Orchard could not start", "The game could not start")]
    public void TheHeadingNamesTheGameWhereItsNameIsKnown(GameEndKind kind, string named, string unnamed)
    {
        var end = new GameEnd(kind, null);

        Assert.Equal(named, Page(end, name: "Orchard").Heading);
        Assert.Equal(unnamed, Page(end, name: null).Heading);
    }

    [Fact]
    public void TheHeadingsAndTheTimeAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();

        Assert.Equal("Orchard已结束", Page(new(GameEndKind.Ended, null), "Orchard").Heading);
        Assert.Equal("游戏突然关了", Page(new(GameEndKind.ClosedByItself, null), null).Heading);
        Assert.Equal("Orchard没能启动", Page(new(GameEndKind.NotStarted, null), "Orchard").Heading);
        Assert.StartsWith(
            "这次玩了 1 小时 5 分钟。",
            Page(new(GameEndKind.Ended, null), null, TimeSpan.FromMinutes(65)).Text,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(59, "You played for less than a minute.")]
    [InlineData(60, "You played for 1 minute.")]
    [InlineData(2579, "You played for 42 minutes.")]
    [InlineData(3600, "You played for 1 hour.")]
    [InlineData(3900, "You played for 1 hour 5 minutes.")]
    [InlineData(7260, "You played for 2 hours 1 minute.")]
    public void TheTimeIsInWholeMinutes(int seconds, string sentence)
    {
        var page = Page(new(GameEndKind.Ended, null), played: TimeSpan.FromSeconds(seconds));

        Assert.Equal(
            sentence + s_gap + "To play again, or to play another game, close Paneport and open it again.", page.Text);
    }

    [Theory]
    [InlineData(GameEndKind.ClosedByItself)]
    [InlineData(GameEndKind.NotStarted)]
    public void AFailureSaysItsDetailAndNotTheTime(GameEndKind kind)
    {
        var page = Page(new(kind, "Something broke."), played: TimeSpan.FromMinutes(3), notice: "A process stayed.");

        Assert.Equal(
            string.Join(s_gap, "Something broke.", "A process stayed.", "To try again, close Paneport and open it again."),
            page.Text);
    }

    [Fact]
    public void WhatBecomesKnownLaterReachesTheText()
    {
        var page = Page(new(GameEndKind.Ended, null));
        Assert.Equal("To play again, or to play another game, close Paneport and open it again.", page.Text);

        page.Update(TimeSpan.FromMinutes(2), "A process stayed.");

        Assert.StartsWith("You played for 2 minutes." + s_gap + "A process stayed." + s_gap, page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSentenceOfAGameThatMayNeedSteamFollowsWhatIsKnownOfTheEnd()
    {
        const string Sentence = "It was started without Steam, and may need it.";
        var page = new GameEndViewModel(
            s_id, "Orchard", new(GameEndKind.ClosedByItself, "Something broke."), null, "A process stayed.", () => { },
            mayNeedSteam: Sentence);
        var next = "To try again, close Paneport and open it again.";
        Assert.Equal(string.Join(s_gap, "Something broke.", "A process stayed.", Sentence, next), page.Text);

        page.Update(null, "A library is missing.");

        Assert.Equal(string.Join(s_gap, "Something broke.", "A library is missing.", next), page.Text);
    }

    [Fact]
    public void TheButtonClosesPaneport()
    {
        var closed = 0;
        var page = new GameEndViewModel(s_id, "Orchard", new(GameEndKind.Ended, null), null, null, () => closed++);

        Assert.Equal("Close Paneport", page.Close.Text);
        page.Close.Command.Execute(null);

        Assert.Equal(1, closed);
    }

    [Fact]
    public void AKnownGameHasItsCover()
    {
        var page = Page(new(GameEndKind.Ended, null), "Orchard");

        Assert.Equal((CoverColors.InitialOf("Orchard"), CoverColors.For(s_id)), (page.CoverInitial, page.Colors));
    }

    [Fact]
    public void AGameWithoutANameHasNoCover()
    {
        var page = Page(new(GameEndKind.Ended, null), name: null);

        Assert.Equal((string.Empty, null), (page.CoverInitial, page.Colors));
    }

    private static GameEndViewModel Page(GameEnd end, string? name = null, TimeSpan? played = null, string? notice = null) =>
        new(s_id, name, end, played, notice, () => { });
}
