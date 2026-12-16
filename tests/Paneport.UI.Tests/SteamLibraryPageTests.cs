// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.8: the Library page over the Steam library, on a phone-sized window: the Steam line and its
// buttons, the downloads button, the search and the filter, the touch targets, and a list of 5,000
// titles that builds only the rows that the screen shows and keeps its place while titles change.
public sealed class SteamLibraryPageTests
{
    private static readonly SteamTitle s_lantern = SteamSamples.Owned(SteamSamples.FirstId, "Lantern Test App", size: 12_400_000_000);
    private static readonly SteamTitle s_orchard = SteamSamples.Owned(SteamSamples.FirstId + 1, "Orchard Test App");
    private static readonly SteamTitle s_tool = SteamSamples.Owned(SteamSamples.FirstId + 2, "Mapping Test Tool", "tool");

    [AvaloniaFact]
    public void SignedOutThePageOffersTheSignInInATouchSizedButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(SteamPageKit.Fakes());
        var page = harness.Page<LibraryPage>();

        Assert.Contains("Sign in to Steam to install your games.", ShellHarness.TextsIn(page));
        var signIn = SteamPageKit.Button(page, "SignIn");
        Assert.True(signIn.IsEffectivelyVisible);
        Assert.True(signIn.Bounds.Height >= 44, $"The button is {signIn.Bounds.Height} high.");
        Assert.False(SteamPageKit.IsShown(page, "Refresh"));

        harness.Click(signIn);

        Assert.IsType<SignInViewModel>(harness.Shell.CurrentPage);
        Assert.NotNull(harness.Page<SignInPage>());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void SignedInThePageSaysWhenTheListWasReadAndRefreshesIt()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State([s_lantern]));
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();

        Assert.Contains("Updated 5 minutes ago", ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "SignIn"));
        var refresh = SteamPageKit.Button(page, "Refresh");
        Assert.True(refresh.Bounds.Height >= 44);

        harness.Click(refresh);

        Assert.Equal(["sync"], fakes.SteamLibrary.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheLineFollowsTheLibraryThroughASyncAndAFailure()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();

        fakes.SteamLibrary.Publish(new SteamLibraryState([], []) { IsSyncing = true });
        harness.Flush();
        Assert.Contains("Reading your library from Steam", ShellHarness.TextsIn(page));

        fakes.SteamLibrary.Publish(new SteamLibraryState([], []) { SyncProblem = "Steam did not answer." });
        harness.Flush();
        Assert.Contains("Steam did not answer. The list may be out of date.", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheDownloadsButtonShowsTheDownloadAndOpensTheDownloadsPage()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State(
            [SteamSamples.WithState(s_lantern, InstallState.Downloading(0.42))],
            SteamSamples.Download(s_lantern.AppId, s_lantern.Name, InstallStatus.Downloading, 0.42)));
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();

        var button = SteamPageKit.Button(page, "OpenDownloads");
        Assert.Equal("Downloading Lantern Test App, 42%", button.Content);
        Assert.True(button.Bounds.Height >= 44);
        Assert.True(button.Bounds.Width >= page.Bounds.Width - 40, "The button should span the page.");

        harness.Click(button);

        Assert.IsType<DownloadsViewModel>(harness.Shell.CurrentPage);
        Assert.NotNull(harness.Page<DownloadsPage>());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ThereIsNoDownloadsButtonWithoutDownloads()
    {
        using var harness = SteamPageKit.Show(SteamPageKit.Fakes(signedIn: true));

        Assert.False(SteamPageKit.IsShown(harness.Page<LibraryPage>(), "OpenDownloads"));
    }

    [AvaloniaFact]
    public void TheSearchBoxAndTheFilterChooseWhichTitlesShow()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State([s_lantern, s_orchard, s_tool]));
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();
        Assert.Equal(["Lantern Test App", "Local Sample", "Orchard Test App"], RowNames(page));

        harness.Click(FilterButton(page, "Everything"));
        Assert.Contains("Mapping Test Tool", RowNames(page));

        harness.Click(FilterButton(page, "Installed"));
        Assert.Equal(["Local Sample"], RowNames(page));

        harness.Click(FilterButton(page, "Games"));
        var search = SteamPageKit.Named<TextBox>(page, "Search");
        Assert.Equal("Search your library", search.PlaceholderText);
        search.Text = "orch";
        harness.Flush();

        Assert.Equal(["Orchard Test App"], RowNames(page));
        Assert.All(page.GetVisualDescendants().OfType<Button>().Where(button => button.Name is null && button.Classes.Contains("section")), button => Assert.True(button.Bounds.Height >= 44));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ASearchWithoutAMatchAndAnEmptyLibrarySayWhy()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes();
        fakes.ImportedTitles = new FakeLibraryService([]);
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();
        Assert.Contains("Your library is empty. Sign in to Steam to see your games.", ShellHarness.TextsIn(page));

        fakes.SteamLibrary.Publish(SteamSamples.State([s_lantern]));
        harness.Flush();
        SteamPageKit.Named<TextBox>(page, "Search").Text = "no such title";
        harness.Flush();

        Assert.Contains("No title matches. Change the search or the choice above.", ShellHarness.TextsIn(page));
        Assert.Empty(RowNames(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ARowTakesProgressInPlace()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        fakes.SteamLibrary.Publish(SteamSamples.State([s_lantern, s_orchard]));
        using var harness = SteamPageKit.Show(fakes);
        var page = harness.Page<LibraryPage>();
        var before = SteamPageKit.Rows(page).ToList();

        fakes.SteamLibrary.Publish(SteamSamples.State([SteamSamples.WithState(s_lantern, InstallState.Downloading(0.42)), s_orchard]));
        harness.Flush();

        Assert.Contains("Downloading, 42%", ShellHarness.TextsIn(page));
        Assert.Equal(before, SteamPageKit.Rows(page).ToList());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaTheory]
    [InlineData(SteamPageKit.PhoneWidth, SteamPageKit.PhoneHeight)]
    [InlineData(SteamPageKit.PhoneHeight, SteamPageKit.PhoneWidth)]
    public void FiveThousandTitlesBuildOnlyTheRowsOnTheScreen(double width, double height)
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: true);
        var titles = Enumerable.Range(0, 5_000)
            .Select(index => SteamSamples.Owned(SteamSamples.FirstId + (uint)index, $"Test App {index:D4}"))
            .ToArray();
        fakes.SteamLibrary.Publish(SteamSamples.State(titles));
        using var harness = SteamPageKit.Show(fakes, width, height);
        var page = harness.Page<LibraryPage>();
        var scroll = page.GetVisualDescendants().OfType<ScrollViewer>().First();

        var library = Assert.IsType<LibraryViewModel>(harness.Shell.CurrentPage);
        Assert.Equal(5_001, library.Titles.Count);
        Assert.True(page.GetVisualDescendants().OfType<VirtualizingStackPanel>().Any(), "The list should use a virtualizing panel.");
        var realized = SteamPageKit.Rows(page).Count();
        Assert.InRange(realized, 1, 40);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height * 50, "The scroll extent should cover all titles.");

        // Far down the list, other rows are built, and still few.
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        harness.Settle();
        var middle = RowNames(page);
        Assert.InRange(middle.Count, 1, 40);
        Assert.DoesNotContain("Local Sample", middle);
        Assert.DoesNotContain("Test App 0000", middle);

        // A title that changes keeps the rows, and the scroll position.
        var offset = scroll.Offset;
        titles[2_500] = SteamSamples.WithState(titles[2_500], InstallState.Downloading(0.5));
        fakes.SteamLibrary.Publish(SteamSamples.State(titles));
        harness.Flush();

        Assert.Equal(offset, scroll.Offset);
        Assert.Equal(middle, RowNames(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AListWithoutTheSteamLibraryKeepsItsPlainPanelAndHidesTheSteamParts()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show(width: SteamPageKit.PhoneWidth, height: SteamPageKit.PhoneHeight);
        var page = harness.Page<LibraryPage>();

        Assert.False(page.GetVisualDescendants().OfType<VirtualizingStackPanel>().Any());
        Assert.False(SteamPageKit.IsShown(page, "Steam"));
        Assert.False(SteamPageKit.IsShown(page, "Search"));
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text.Contains("Steam", StringComparison.Ordinal) && !text.Contains("Sample", StringComparison.Ordinal) && !text.StartsWith("steam-", StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    private static List<string> RowNames(Visual page) =>
        [.. SteamPageKit.Rows(page).Select(button => Avalonia.Automation.AutomationProperties.GetName(button) ?? string.Empty)];

    private static Button FilterButton(Visual page, string name) =>
        SteamPageKit.Named<ItemsControl>(page, "Filters").GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, name));
}
