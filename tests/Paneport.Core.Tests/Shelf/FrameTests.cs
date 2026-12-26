// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The tabs of the frame (<c>docs/design/native-pages.md</c> section 3).</summary>
public sealed class FrameTests
{
    [Fact]
    public async Task TheTabsHoldTheirPagesAndOnlyTheLibraryLoadsAtFirst()
    {
        var fixture = new ShelfFixture();
        await fixture.ShowAsync();
        var tabs = fixture.Frame.Tabs;

        Assert.Equal(Enum.GetValues<FrameTabKind>(), tabs.Select(tab => tab.Kind));
        Assert.Equal(["Library", "Downloads", "Files", "Settings", "Search"], tabs.Select(tab => tab.Title));
        Assert.IsType<DownloadsViewModel>(tabs[1].Pages.Top);
        var files = Assert.IsType<ComingSoonViewModel>(tabs[2].Pages.Top);
        Assert.Equal(("Files", "This page comes later."), (files.Header, files.Text));
        var settings = Assert.IsType<SettingsViewModel>(tabs[3].Pages.Top);
        Assert.Null(settings.SelectedLocale);

        await fixture.SelectAsync(FrameTabKind.Settings);

        Assert.NotNull(settings.SelectedLocale);
    }

    [Fact]
    public async Task WithoutASteamLibraryTheShelfListsProgramsAndDownloadsComesLater()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.UseSteamLibrary = false;
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));

        await fixture.ShowAsync();

        Assert.Equal(["Orchard"], fixture.OnDevice);
        Assert.IsType<ComingSoonViewModel>(fixture.Frame.Tabs[1].Pages.Top);
        Assert.False(fixture.Frame.Strip.HasDownload);
        Assert.Empty(fixture.Shelf.AddItems);
    }

    [Fact]
    public async Task TheStripIsForTheShelfItselfOnly()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();
        var frame = fixture.Frame;
        var changes = 0;
        frame.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(FrameViewModel.ShowsStrip) ? 1 : 0;
        Assert.True(frame.ShowsStrip);

        await fixture.Row("Orchard").OpenCommand.ExecuteAsync(null);
        Assert.False(frame.ShowsStrip);
        frame.SelectedPages.GoBackFrom(frame.SelectedPages.Top);
        Assert.True(frame.ShowsStrip);
        await fixture.SelectAsync(FrameTabKind.Files);
        Assert.False(frame.ShowsStrip);

        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task APageSettledInATabLeavesAndReturnsWithItsTab()
    {
        var fixture = new ShelfFixture();
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
        await fixture.ShowAsync();
        await fixture.Row("Orchard").OpenCommand.ExecuteAsync(null);
        var library = fixture.Frame.SelectedPages;
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);

        await fixture.SelectAsync(FrameTabKind.Files);
        await fixture.SelectAsync(FrameTabKind.Library);

        Assert.Equal(2, library.Pages.Count);
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);
        library.NoteWentBackTo(library.Pages[0]);
        Assert.Equal(1, fixture.Fakes.Time.ActiveTimers);
    }
}
