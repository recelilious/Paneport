// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.ViewModels;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// The automated twin of the desktop head: the same shell over the test fakes.
public sealed class MainViewTests
{
    [AvaloniaFact]
    public void ShowsTheShellWithItsNavigationEntries()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();

        var entries = harness.NavigationButtons();
        Assert.Equal(["Library", "Settings", "Diagnostics"], entries.Select(entry => ShellHarness.TextsIn(entry).Single()));
        Assert.Equal(["Library"], entries.Where(entry => entry.Classes.Contains("selected")).Select(entry => entry.Content));
        Assert.All(entries, entry => Assert.True(entry.IsEffectivelyEnabled));

        Assert.Equal("Library", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.False(harness.View.FindControl<Button>("BackButton")?.IsVisible);
        Assert.NotNull(harness.Page<LibraryPage>());
        Assert.Empty(warnings.Entries);
    }

    // "Diagnostics", the longest name, is 80.1 wide in Inter SemiBold at the buttons' 14. The
    // headless platform's stub font gives every glyph the same width, 14, so the test compares the
    // room that a name gets with this figure instead of measuring the text. 402 is the width of an
    // iPhone 17 Pro or 18 Pro in portrait, in points.
    [AvaloniaFact]
    public void TheFourNamesFitTheNavigationBarOfAPhone()
    {
        const double LongestName = 80.1;
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show(
            width: 402,
            height: 874,
            developerPage: _ => throw new InvalidOperationException("The test opens no section."));

        var entries = harness.NavigationButtons();
        Assert.Equal(["Library", "Settings", "Diagnostics", "Developer"], entries.Select(entry => entry.Content));
        Assert.All(entries, entry =>
        {
            var name = entry.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.Equal(14, name.FontSize);

            var presenter = entry.GetVisualDescendants().OfType<ContentPresenter>().First();
            var room = presenter.Bounds.Deflate(presenter.Padding).Deflate(presenter.BorderThickness).Width;
            Assert.True(room >= LongestName, $"{entry.Content} has {room} for its name.");
        });
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void EveryPageViewModelHasItsView()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();
        var library = Assert.IsType<LibraryViewModel>(harness.Shell.CurrentPage);

        PageViewModel[] pages =
        [
            library,
            new TitleDetailsViewModel(library.Titles[0], harness.Fakes.Log),
            harness.Fakes.ToSettingsViewModel(harness.Shell),
            new DiagnosticsViewModel(harness.Fakes.Host, harness.Fakes.ToDiagnosticsSources(), harness.Fakes.Log),
        ];
        Type[] views = [typeof(LibraryPage), typeof(TitleDetailsPage), typeof(SettingsPage), typeof(DiagnosticsPage)];

        var templates = Avalonia.Application.Current!.DataTemplates;
        Assert.Equal(views, pages.Select(page => templates.Single(template => template.Match(page)).Build(page)?.GetType()));
        Assert.Empty(warnings.Entries);
    }
}
