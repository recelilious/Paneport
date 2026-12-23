// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Paneport.UI.Controls;
using Xunit;

namespace Paneport.UI.Tests;

// S8.0.2: the view of the page "Prefix files" (tests/device/PrefixFilesView.cs), on a phone's width.
public sealed class PrefixFilesViewTests
{
    [AvaloniaFact]
    public async Task ThePageShowsItsButtonsInOrderAndTheTextOfAListTakenByHand()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var folder = new TemporaryFolder();
        var log = new RecordingLog();
        var steam = Path.Combine(folder.Path, "prefixes", "shared", "drive_c", "Program Files (x86)", "Steam");
        Directory.CreateDirectory(steam);
        File.WriteAllText(Path.Combine(steam, "ssfn4711"), "x");
        var page = new PrefixFilesViewModel(
            null,
            new PrefixFileLister(TimeProvider.System),
            Path.Combine(folder.Path, "prefixes"),
            new PersonalDataRedactor([]),
            [],
            _ => Task.FromResult(SavedAccountName.NothingSaved),
            new EvidenceStore(folder.Path, log),
            _ => Task.CompletedTask,
            "made-up-build",
            TimeProvider.System,
            log);
        await page.LoadAsync(TestContext.Current.CancellationToken);
        var view = PrefixFilesView.Build(page);
        var window = new Window { Content = view, Width = 402, Height = 874 };
        window.Show();
        window.UpdateLayout();

        Assert.Equal(
            ["Arm: 30 s", "Arm: 60 s", "Arm: 120 s", "Arm: 300 s", "Cancel", "List now: shared", "Copy text", "Share text", "Show older text"],
            buttons().Select(button => button.Content?.ToString() ?? string.Empty));
        Assert.Equal([PrefixFilesViewModel.Description, PrefixFilesViewModel.NoLaunchFlow, PrefixFilesViewModel.NothingYet], texts());
        Assert.False(buttons().Single(button => button.Content is "Share text").IsEffectivelyEnabled);
        Assert.All(buttons(), button => Assert.InRange(button.Bounds.Width, 40, 370));

        await page.ListNowCommand.ExecuteAsync("shared");
        window.UpdateLayout();

        Assert.Contains("ssfn<digits 1>  [login state: must be gone after the cleanup]", texts()[^1], StringComparison.Ordinal);
        Assert.Equal(page.Text, buttons().OfType<CopyTextButton>().Single().TextToCopy!());
        Assert.True(buttons().Single(button => button.Content is "Share text").IsEffectivelyEnabled);
        window.Close();
        Assert.Empty(warnings.Entries);

        // The page outlives its view: a view that is closed follows it no more, and a new one shows it as it is.
        var again = new Window { Content = PrefixFilesView.Build(page), Width = 402, Height = 874 };
        again.Show();
        Assert.Contains("ssfn<digits 1>", again.GetVisualDescendants().OfType<SelectableTextBlock>().Single().Text, StringComparison.Ordinal);
        again.Close();

        Button[] buttons() => [.. view.GetVisualDescendants().OfType<Button>().Where(button => button.Content is string)];

        string[] texts() => [.. ((StackPanel)view.Content!).Children.OfType<TextBlock>().Select(block => block.Text ?? string.Empty)];
    }
}
