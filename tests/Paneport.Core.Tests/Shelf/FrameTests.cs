// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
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

        // Without a file manager there is no tab for it.
        Assert.Equal(Enum.GetValues<FrameTabKind>().Where(kind => kind != FrameTabKind.Files), tabs.Select(tab => tab.Kind));
        Assert.Equal(["Library", "Downloads", "Settings", "Search"], tabs.Select(tab => tab.Title));
        Assert.IsType<DownloadsPageViewModel>(tabs[1].Pages.Top);
        var settings = Assert.IsType<SettingsPageViewModel>(tabs[2].Pages.Top);
        Assert.Empty(settings.Groups);

        await fixture.SelectAsync(FrameTabKind.Settings);

        Assert.NotEmpty(settings.Groups);
    }

    [Fact]
    public async Task WithoutASteamLibraryTheShelfListsProgramsAndDownloadsComesLater()
    {
        var fixture = new ShelfFixture();
        fixture.Fakes.UseSteamLibrary = false;
        fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));

        await fixture.ShowAsync();

        Assert.Equal(["Orchard"], fixture.OnDevice);
        var downloads = Assert.IsType<ComingSoonViewModel>(fixture.Frame.Tabs[1].Pages.Top);
        Assert.Equal(("Downloads", "This page comes later."), (downloads.Header, downloads.Text));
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
        await fixture.SelectAsync(FrameTabKind.Settings);
        Assert.False(frame.ShowsStrip);

        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task TheSettingsAndTheTitlesShareOneExport()
    {
        var fixture = new ShelfFixture();
        var exporter = new FakeSaveExporter { Holds = true };
        fixture.Fakes.SaveExporter = exporter;
        fixture.Library.Publish(SteamSamples.State(
            [SteamSamples.Installed(SteamSamples.FirstId, "Lantern Test App")]));
        await fixture.ShowAsync();
        await fixture.Row("Lantern Test App").OpenCommand.ExecuteAsync(null);
        var page = Assert.IsType<TitlePageViewModel>(fixture.Frame.SelectedPages.Top);
        fixture.Run();

        page.Menu[^1][^1].Command.Execute(null);
        page.Question!.First!.Execute(null);

        await fixture.SelectAsync(FrameTabKind.Settings);
        var settings = Assert.IsType<SettingsPageViewModel>(fixture.Frame.SelectedPages.Top);
        var export = SettingsPageTests.Plain(settings, "Export saves");
        Assert.Same(fixture.Services.Saves.ExportCommand, export.Command);
        Assert.Equal((true, "Copying the saves."), (export.IsBusy, export.Detail));
        Assert.Equal([TitleId.Steam(SteamSamples.FirstId)], exporter.Asked);

        exporter.Release();
        await fixture.Services.Saves.ExportCommand.ExecutionTask!.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal((false, string.Empty), (export.IsBusy, export.Detail));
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

        await fixture.SelectAsync(FrameTabKind.Settings);
        await fixture.SelectAsync(FrameTabKind.Library);

        Assert.Equal(2, library.Pages.Count);
        Assert.Equal(0, fixture.Fakes.Time.ActiveTimers);
        library.NoteGone([library.Top]);
        Assert.Equal(1, fixture.Fakes.Time.ActiveTimers);
    }
}
