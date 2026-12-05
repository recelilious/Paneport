// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Paneport.UI.Controls;

namespace Paneport.DeviceTest;

// The view of the overlay gate page (the page the developer menu opens), built in code and matched
// to its view model by type in DeveloperViews. Like the signal gate's view it follows its model
// only while it is attached. Attaching is the opening: it starts the run once, after the layout
// that attached it, because the run changes the screen's tree.
internal static class OverlayGatePageView
{
    public static ScrollViewer Build(OverlayGateViewModel page)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        var result = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        PropertyChangedEventHandler follow = (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(OverlayGateViewModel.Status):
                    status.Text = page.Status;
                    break;
                case nameof(OverlayGateViewModel.Result):
                    result.Text = page.Result;
                    break;
                default:
                    break;
            }
        };

        var view = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = OverlayGateViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    new Button { Content = "Start", Command = page.StartCommand },
                    status,
                    new CopyTextButton { TextToCopy = () => page.Summary },
                    result,
                },
            },
        };
        var attached = false;
        view.AttachedToVisualTree += (_, _) =>
        {
            attached = true;
            status.Text = page.Status;
            result.Text = page.Result;
            page.PropertyChanged += follow;
            Dispatcher.UIThread.Post(() =>
            {
                if (attached)
                {
                    page.Open();
                }
            });
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            page.PropertyChanged -= follow;
        };
        return view;
    }
}
