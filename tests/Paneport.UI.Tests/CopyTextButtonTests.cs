// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Paneport.UI.Controls;
using Xunit;

namespace Paneport.UI.Tests;

// S2.0.2: the button that copies a gate's summary takes the text at the tap, says so, and copies
// nothing while there is no text.
public sealed class CopyTextButtonTests
{
    [AvaloniaFact]
    public async Task CopiesTheTextOfTheTap()
    {
        using var warnings = AvaloniaWarnings.Record();
        var text = "first summary";
        var button = new CopyTextButton { TextToCopy = () => text };
        var window = Show(button);

        Assert.Equal(CopyTextButton.SummaryLabel, button.Content);
        Assert.Equal("Copy build and device", new CopyTextButton { Label = "Copy build and device" }.Content);
        text = "second summary";
        Tap(button);

        Assert.Equal("Copied", button.Content);
        Assert.Equal("second summary", await window.Clipboard!.TryGetTextAsync());
        Assert.Empty(warnings.Entries);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    public async Task CopiesNothingWithoutAText(string? text)
    {
        var button = new CopyTextButton { TextToCopy = () => text };
        var window = Show(button);
        await window.Clipboard!.SetTextAsync("kept");

        Tap(button);

        Assert.Equal("Nothing to copy yet", button.Content);
        Assert.Equal("kept", await window.Clipboard!.TryGetTextAsync());
        window.Close();
    }

    [AvaloniaFact]
    public void NamesTheTypeOfAnExceptionOfTheText()
    {
        var button = new CopyTextButton { TextToCopy = () => throw new InvalidOperationException("not shown") };
        var window = Show(button);

        Tap(button);

        Assert.Equal("Copy failed (InvalidOperationException)", button.Content);
        window.Close();
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 300, Height = 100, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    private static void Tap(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
}
