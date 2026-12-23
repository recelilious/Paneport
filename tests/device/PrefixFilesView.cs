// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Paneport.UI.Controls;

namespace Paneport.DeviceTest;

// The page of the prefix's files: the buttons that arm the lists of a session, one button for each
// prefix that lists it now, and the text with its copy and share buttons. The page shows the start of
// a long text only. Like the signal gate's view, it follows its model only while it is attached.
internal static class PrefixFilesView
{
    public static ScrollViewer Build(PrefixFilesViewModel page)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        var arm = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var seconds in PrefixFilesViewModel.Delays)
        {
            arm.Children.Add(new Button
            {
                Content = $"Arm: {seconds} s",
                Command = page.ArmCommand,
                CommandParameter = seconds,
                Margin = new Thickness(0, 0, 12, 12),
            });
        }

        arm.Children.Add(new Button { Content = "Cancel", Command = page.CancelCommand, Margin = new Thickness(0, 0, 12, 12) });
        var now = new WrapPanel { Orientation = Orientation.Horizontal };
        var view = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = PrefixFilesViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    arm,
                    now,
                    status,
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new CopyTextButton { Label = "Copy text", TextToCopy = () => page.Text, Margin = new Thickness(0, 0, 12, 12) },
                            new Button { Content = "Share text", Command = page.ShareCommand, Margin = new Thickness(0, 0, 12, 12) },
                            new Button { Content = "Show older text", Command = page.ShowOlderCommand, Margin = new Thickness(0, 0, 12, 12) },
                        },
                    },
                    text,
                },
            },
        };

        void showPrefixes()
        {
            now.Children.Clear();
            foreach (var prefix in page.Prefixes)
            {
                now.Children.Add(new Button
                {
                    Content = $"List now: {prefix}",
                    Command = page.ListNowCommand,
                    CommandParameter = prefix,
                    Margin = new Thickness(0, 0, 12, 12),
                });
            }
        }

        PropertyChangedEventHandler follow = (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(PrefixFilesViewModel.Status):
                    status.Text = page.Status;
                    break;
                case nameof(PrefixFilesViewModel.Preview):
                    text.Text = page.Preview;
                    break;
                case nameof(PrefixFilesViewModel.Prefixes):
                    showPrefixes();
                    break;
                default:
                    break;
            }
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            status.Text = page.Status;
            text.Text = page.Preview;
            showPrefixes();
            page.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => page.PropertyChanged -= follow;
        return view;
    }
}
