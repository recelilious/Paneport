// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Shared;
using Xunit;
using static Paneport.Core.Tests.Shelf.SettingsPageTests;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The help page, and its row in Settings.</summary>
public sealed class HelpPageTests
{
    [Fact]
    public async Task SettingsLeadsToTheQuestionsAndTheirAnswers()
    {
        var fixture = new ShelfFixture();
        var settings = await OpenAsync(fixture);
        var row = Plain(settings, "Help");
        Assert.Equal((RowKind.Page, string.Empty), (row.Kind, Group(settings, "help").Header));
        Assert.Same(row, Assert.Single(Group(settings, "help").Rows));
        var keys = settings.Groups.Select(group => group.Key).ToList();
        Assert.Equal(keys.IndexOf("about") - 1, keys.IndexOf("help"));

        row.Command!.Execute(null);

        var page = Assert.IsType<HelpPageViewModel>(fixture.Frame.SelectedPages.Top);
        Assert.Equal("Help", page.Header);
        Assert.Equal(["helpers", "preparation", "closed", "saves"], page.Groups.Select(group => group.Key));
        Assert.All(page.Groups, group => Assert.Empty(group.Header));
        var rows = page.Groups.Select(group => Assert.IsType<PlainRowViewModel>(Assert.Single(group.Rows))).ToList();
        Assert.All(rows, answer => Assert.Equal(RowKind.Fact, answer.Kind));
        Assert.Equal(
            ["Why are the helper apps needed?", "The preparation keeps failing", "A game closed by itself", "Can saved games get lost?"],
            rows.Select(answer => answer.Name));
        Assert.StartsWith("To play a Windows game", rows[0].Detail, StringComparison.Ordinal);
        Assert.EndsWith("You can export them in Settings.", rows[3].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheQuestionsAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();
        var fixture = new ShelfFixture();
        var settings = await OpenAsync(fixture);

        Plain(settings, "遇到问题").Command!.Execute(null);

        var page = Assert.IsType<HelpPageViewModel>(fixture.Frame.SelectedPages.Top);
        Assert.Equal("游戏突然关了", page.Groups[2].Rows[0].Name);
    }
}
