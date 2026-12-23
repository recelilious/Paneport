// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Tests.Dock;
using Paneport.DeviceTest;
using Paneport.UI.Controls;
using Xunit;

namespace Paneport.UI.Tests;

// S8.2.3: the view of the page "Dock first try" (tests/device/DockTryView.cs), on a phone's width, with the
// button of the second round and the text that says what its tap allows.
public sealed class DockTryViewTests
{
    private const string First = "Round 1 first: round 2 is offered only after the first try has passed with exactly this candidate.";

    [AvaloniaFact]
    public void WithoutACandidateThePageOffersNothing()
    {
        using var phone = new DockRoundWorkspace(candidate: null);
        var (window, view) = Show(phone);

        Assert.Equal(["No candidate build is set in this test build, so there is nothing to try."], Texts(view));
        Assert.Empty(Buttons(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheButtonOfTheSecondRoundComesOnlyAfterTheFirstPassedAndWithItsText()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var phone = new DockRoundWorkspace();
        var (window, view) = Show(phone);

        Assert.Equal(["Download 5.0 KB and run the first try", "Stop", "Copy result"], Buttons(view).Select(button => button.Content));
        Assert.Equal(
            [DockTryViewModel.Description, "Candidate 1700000000", "Packages of the candidate:\none: 3.0 KB\ntwo: 2.0 KB\nTotal: 5.0 KB", DockTryViewModel.SecondRoundHeader, First, string.Empty, string.Empty],
            Texts(view));

        // What the tap downloads stands before its button.
        var children = ((StackPanel)view.Content!).Children;
        Assert.Equal(phone.Try.PackagesText, Assert.IsType<TextBlock>(children[children.IndexOf(Buttons(view)[0]) - 1]).Text);

        // Round 1 passes while the page is open. It offers round 2 then, and this launch cannot start it.
        phone.Session.DuringLaunch = () => phone.End(81, DockRoundWorkspace.FirstRoundReport);
        await phone.FinishAsync(phone.Try.StartAsync, TestContext.Current.CancellationToken);
        window.UpdateLayout();

        var second = Second(view);
        Assert.False(second.IsEffectivelyEnabled);
        Assert.Contains(phone.Try.SecondRoundNote, Texts(view));
        Assert.StartsWith("Candidate: 1700000000\n", Texts(view)[^1], StringComparison.Ordinal);
        window.Close();

        phone.Launch();
        (window, view) = Show(phone);
        second = Second(view);
        Assert.True(second.IsEffectivelyEnabled);
        Assert.Equal("Run round 2 (the packages are on this iPhone)", second.Content);

        // The text stands right above the button, whole, so nobody taps without it.
        children = ((StackPanel)view.Content!).Children;
        var consent = Assert.IsType<TextBlock>(children[children.IndexOf(second) - 1]);
        Assert.Equal(DockTryViewModel.SecondRoundConsent, consent.Text);
        Assert.Contains("Valve's client may contact Valve's servers in it by itself.", consent.Text, StringComparison.Ordinal);
        Assert.True(consent.IsEffectivelyVisible);
        Assert.InRange(second.Bounds.Top - consent.Bounds.Bottom, 0, 20);
        Assert.InRange(consent.Bounds.Height, 40, 300);
        Assert.All(Buttons(view), button => Assert.InRange(button.Bounds.Width, 40, 370));
        Assert.Empty(phone.Session.Calls);

        // While the round runs, no button but Stop can be used, and its end shows the result.
        phone.Session.DuringLaunch = () =>
        {
            Assert.Equal(["Stop", "Copy result"], Buttons(view).Where(button => button.IsEffectivelyEnabled).Select(button => button.Content));
            phone.End(81, []);
        };
        await phone.FinishAsync(() => ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)second.Command!).ExecuteAsync(null), TestContext.Current.CancellationToken);
        window.UpdateLayout();

        Assert.Contains(Texts(view), text => text.StartsWith("No result: the program gave no report.", StringComparison.Ordinal));
        Assert.StartsWith("Round 2: a session without an account\n", Texts(view)[^1], StringComparison.Ordinal);
        Assert.Equal(phone.Try.Record, Buttons(view).OfType<CopyTextButton>().Single().TextToCopy!());
        window.Close();
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AnotherCandidateTakesTheButtonAway()
    {
        using var phone = new DockRoundWorkspace();
        await phone.PassFirstRoundAsync(TestContext.Current.CancellationToken);
        phone.SetCandidate("1700000001");
        phone.Launch();

        var (window, view) = Show(phone);

        Assert.DoesNotContain(Buttons(view), button => button.Content is string text && text.Contains("round 2", StringComparison.Ordinal));
        Assert.Contains(First + " The note that it passed belongs to another candidate.", Texts(view));
        window.Close();
    }

    private static (Window Window, ScrollViewer View) Show(DockRoundWorkspace phone)
    {
        var view = DockTryView.Build(new DockTryViewModel(phone.Try, phone.Log));
        var window = new Window { Content = view, Width = 402, Height = 874 };
        window.Show();
        window.UpdateLayout();
        return (window, view);
    }

    private static Button Second(ScrollViewer view) =>
        Buttons(view).Single(button => button.Content is string text && text.EndsWith("round 2 (the packages are on this iPhone)", StringComparison.Ordinal));

    // What can be seen, from top to bottom.
    private static Button[] Buttons(ScrollViewer view) =>
        [.. view.GetVisualDescendants().OfType<Button>().Where(button => button.Content is string && button.IsEffectivelyVisible)];

    private static string[] Texts(ScrollViewer view) =>
        [.. ((StackPanel)view.Content!).Children.OfType<TextBlock>().Where(block => block.IsVisible).Select(block => block.Text ?? string.Empty)];
}
