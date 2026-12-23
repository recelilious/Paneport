// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Paneport.UI.Controls;

namespace Paneport.DeviceTest;

// The page of the first try: only its status while no candidate is set, and else the candidate's packages and
// the button of round 1, which names the size of the download, the part of round 2, Stop, the status and the lines for the evidence
// record. Round 2 shows a button only once round 1 has passed with this candidate, and then the text that
// says what the tap allows stands right above it. Like the signal gate's view, it follows its model only
// while it is attached.
internal static class DockTryView
{
    public static ScrollViewer Build(DockTryViewModel page)
    {
        var run = page.Run;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 16 };
        if (run.Candidate is not { } candidate)
        {
            status.Text = run.Status;
            panel.Children.Add(status);
            return new ScrollViewer { Content = panel };
        }

        var start = new Button { Command = page.StartCommand };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var consent = new TextBlock { Text = DockTryViewModel.SecondRoundConsent, TextWrapping = TextWrapping.Wrap };
        var second = new Button { Command = page.StartSecondRoundCommand };
        var record = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(new TextBlock { Text = DockTryViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } });
        panel.Children.Add(new TextBlock { Text = $"Candidate {candidate.Build.Id}", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = run.PackagesText, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(start);
        panel.Children.Add(new TextBlock { Text = DockTryViewModel.SecondRoundHeader, TextWrapping = TextWrapping.Wrap, Classes = { "name" } });
        panel.Children.Add(note);
        panel.Children.Add(consent);
        panel.Children.Add(second);
        panel.Children.Add(new Button { Content = "Stop", Command = page.StopCommand });
        panel.Children.Add(status);
        panel.Children.Add(record);
        panel.Children.Add(new CopyTextButton { Label = "Copy result", TextToCopy = () => run.Record });

        void show()
        {
            start.Content = run.StartLabel;
            note.Text = run.SecondRoundNote;
            consent.IsVisible = run.IsSecondRoundOffered;
            second.IsVisible = run.IsSecondRoundOffered;
            second.Content = run.SecondRoundLabel;
            status.Text = run.Status;
            record.Text = run.Record;
        }

        PropertyChangedEventHandler follow = (_, _) => show();
        var view = new ScrollViewer { Content = panel };
        view.AttachedToVisualTree += (_, _) =>
        {
            show();
            run.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => run.PropertyChanged -= follow;
        return view;
    }
}
