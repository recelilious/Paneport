// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Shelf.SettingsPageTests;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The native list of the open-source licenses.</summary>
public sealed class LicensesPageTests
{
    private static async Task<(ShelfFixture, LicensesPageViewModel)> OpenListAsync(INoticeSource? notices)
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.About = fixture.Fakes.About with { Notices = notices };
        var settings = await OpenAsync(fixture);
        Plain(settings, "Open-source licenses").Command!.Execute(null);
        return (fixture, Assert.IsType<LicensesPageViewModel>(fixture.Frame.SelectedPages.Top));
    }

    [Fact]
    public async Task EachComponentIsARowThatOpensItsText()
    {
        var (fixture, page) = await OpenListAsync(FakeNoticeSource.Sample());

        Assert.Equal("Open-source licenses", page.Header);
        var group = Assert.Single(page.Groups);
        Assert.Equal(["Alder Sample", "Birch Sample", "Cedar Sample"], group.Rows.Select(row => row.Name));
        Assert.StartsWith("Paneport contains these components.", group.Footer, StringComparison.Ordinal);
        var row = Plain(page, "Birch Sample");
        Assert.Equal((RowKind.Page, "LGPL-2.1-only"), (row.Kind, row.Detail));
        row.Command!.Execute(null);
        Assert.Equal("Birch Sample", Assert.IsType<LicenseTextViewModel>(fixture.Frame.SelectedPages.Top).Header);
    }

    [Fact]
    public async Task WithoutNoticesThePageSaysSo()
    {
        var (_, page) = await OpenListAsync(null);

        var group = Assert.Single(page.Groups);
        Assert.Empty(group.Rows);
        Assert.Equal(LicensesViewModel.PlaceholderText, group.Footer);
    }

    [Fact]
    public async Task AMissingIndexIsSaid()
    {
        var (_, page) = await OpenListAsync(new FakeNoticeSource());

        var group = Assert.Single(page.Groups);
        Assert.Empty(group.Rows);
        Assert.Equal(LicensesViewModel.MissingText, group.Footer);
    }
}
