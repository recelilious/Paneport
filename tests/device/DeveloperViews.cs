// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Paneport.Core.ViewModels;
using Paneport.UI;
using Paneport.UI.Controls;
using Paneport.UI.Views;

namespace Paneport.DeviceTest;

// The views of the developer pages, built in code and matched to their view models by type, as
// App.axaml matches the shell's pages (app-shell.md section 5); no view is looked up by name. Their
// templates come from ViewTemplates and never match null: Avalonia's generic FuncDataTemplate
// does, and the Settings page's locale box built the menu's view for null and ended the app. They
// use the shell's styles: buttons of the class "title", texts of the classes "name" and
// "secondary".
internal static class DeveloperViews
{
    public static void Register(Application application)
    {
        application.DataTemplates.Add(ViewTemplates.For<DeveloperMenuViewModel>(Menu));
        application.DataTemplates.Add(ViewTemplates.For<DeveloperToolViewModel>(Tool));
        application.DataTemplates.Add(ViewTemplates.For<SignalGateViewModel>(SignalGatePage));
        application.DataTemplates.Add(ViewTemplates.For<OverlayGateViewModel>(OverlayGatePageView.Build));
        application.DataTemplates.Add(ViewTemplates.For<ExceptionProbesViewModel>(ExceptionProbesPage));
        application.DataTemplates.Add(ViewTemplates.For<InputViewModel>(InputPage));
        application.DataTemplates.Add(ViewTemplates.For<DockTryViewModel>(DockTryPage));
        application.DataTemplates.Add(ViewTemplates.For<PrefixFilesViewModel>(PrefixFilesView.Build));
        application.DataTemplates.Add(ViewTemplates.For<MemoryViewModel>(MemoryPage));

        // The console's view is in Paneport.UI, but App.axaml leaves it out, so the main app has no console.
        application.DataTemplates.Add(ViewTemplates.For<ConsoleViewModel>(_ => new ConsolePage()));
    }

    // The developer menu: the build and the device with their copy button, then a button for each
    // developer page. The view follows the text only while it is shown, as the signal gate's does.
    private static ScrollViewer Menu(DeveloperMenuViewModel menu)
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        var facts = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        if (menu.ShowsBuildAndDevice)
        {
            panel.Children.Add(facts);
            panel.Children.Add(new CopyTextButton { Label = "Copy build and device", TextToCopy = menu.RefreshBuildAndDevice });
        }

        foreach (var entry in menu.Entries)
        {
            var button = new Button
            {
                Command = menu.OpenCommand,
                CommandParameter = entry,
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = entry.Title, Classes = { "name" } },
                        new TextBlock { Text = entry.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    },
                },
            };
            button.Classes.Add("title");
            panel.Children.Add(button);
        }

        PropertyChangedEventHandler follow = (_, e) =>
        {
            if (e.PropertyName == nameof(DeveloperMenuViewModel.BuildAndDevice))
            {
                facts.Text = menu.BuildAndDevice;
            }
        };
        var view = new ScrollViewer { Content = panel };
        view.AttachedToVisualTree += (_, _) =>
        {
            facts.Text = menu.BuildAndDevice;
            menu.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => menu.PropertyChanged -= follow;
        return view;
    }

    private static ScrollViewer Tool(DeveloperToolViewModel tool)
    {
        var result = new SelectableTextBlock { Text = tool.Result, TextWrapping = TextWrapping.Wrap };
        tool.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DeveloperToolViewModel.Result))
            {
                result.Text = tool.Result;
            }
        };

        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var action in tool.Actions)
        {
            buttons.Children.Add(new Button
            {
                Content = action.Label,
                Command = tool.RunCommand,
                CommandParameter = action,
                Margin = new Thickness(0, 0, 12, 12),
            });
        }

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = tool.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    buttons,
                    result,
                },
            },
        };
    }

    // The exception probes page: one button for each probe, bound straight to the page's own
    // command, never to the generic tool's, whose catch-all would keep the app alive. The probe
    // control that the layout probes arm sits in the page's tree, where it measures to nothing.
    // Like the signal gate's view, the page follows its model only while it is attached.
    private static ScrollViewer ExceptionProbesPage(ExceptionProbesViewModel page)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        PropertyChangedEventHandler follow = (_, e) =>
        {
            if (e.PropertyName == nameof(ExceptionProbesViewModel.Status))
            {
                status.Text = page.Status;
            }
        };

        var buttons = new StackPanel { Spacing = 12 };
        (string Label, System.Windows.Input.ICommand Command)[] probes =
        [
            ("Throw in a posted job", page.ThrowInPostedJobCommand),
            ("Throw in a layout pass", page.ThrowInLayoutPassCommand),
            ("Throw in this tap", page.ThrowInThisTapCommand),
            ("Throw in a UIKit callback", page.ThrowInUiKitCallbackCommand),
            ("Throw on the next rotation", page.ThrowOnNextRotationCommand),
            ("Throw on a managed thread", page.ThrowOnManagedThreadCommand),
            ("Fault a task that nothing awaits", page.FaultATaskNothingAwaitsCommand),
        ];
        foreach (var (label, command) in probes)
        {
            buttons.Children.Add(new Button { Content = label, Command = command });
        }

        var view = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = ExceptionProbesViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    page.LayoutProbe,
                    buttons,
                    status,
                },
            },
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            status.Text = page.Status;
            page.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => page.PropertyChanged -= follow;
        return view;
    }

    // The input page: what the host holds of each gamepad slot and the last events, refreshed by the page
    // ten times a second, and a button that copies it. Like the signal gate's view, it follows its model
    // only while it is attached.
    private static ScrollViewer InputPage(InputViewModel page)
    {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        PropertyChangedEventHandler follow = (_, e) =>
        {
            if (e.PropertyName == nameof(InputViewModel.Text))
            {
                text.Text = page.Text;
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
                    new TextBlock { Text = InputViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    new CopyTextButton { TextToCopy = () => page.Text },
                    text,
                },
            },
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            text.Text = page.Text;
            page.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => page.PropertyChanged -= follow;
        return view;
    }

    // The page of the first try: only its status while no candidate is set, and else the one button that
    // names the size of the download, Stop, the status and the lines for the evidence record. Like the
    // signal gate's view, it follows its model only while it is attached.
    private static ScrollViewer DockTryPage(DockTryViewModel page)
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
        var record = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(new TextBlock { Text = DockTryViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } });
        panel.Children.Add(new TextBlock { Text = $"Candidate {candidate.Build.Id}", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(start);
        panel.Children.Add(new Button { Content = "Stop", Command = page.StopCommand });
        panel.Children.Add(status);
        panel.Children.Add(record);
        panel.Children.Add(new CopyTextButton { Label = "Copy result", TextToCopy = () => run.Record });

        void show()
        {
            start.Content = run.StartLabel;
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

    // The memory page: what its runs do, and that three of them end the app, above the buttons; then the
    // status, the governor's reading and the recorded runs. Like the signal gate's view, it follows its
    // model only while it is attached.
    private static ScrollViewer MemoryPage(MemoryViewModel page)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        var now = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        var results = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        void show()
        {
            status.Text = page.Status;
            now.Text = page.MemoryNow;
            results.Text = page.Results;
        }

        PropertyChangedEventHandler follow = (_, _) => show();

        var runs = new StackPanel { Spacing = 12 };
        foreach (var plan in MemoryRunPlan.All)
        {
            runs.Children.Add(new Button { Content = plan.Title, Command = page.StartCommand, CommandParameter = plan });
        }

        var view = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = MemoryViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    new TextBlock { Text = MemoryViewModel.ClosesTheApp, TextWrapping = TextWrapping.Wrap },
                    new Button { Content = "Read the memory status", Command = page.ReadStatusCommand },
                    now,
                    runs,
                    status,
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new Button { Content = "Stop", Command = page.StopCommand, Margin = new Thickness(0, 0, 12, 12) },
                            new Button { Content = "Export the record", Command = page.ExportCommand, Margin = new Thickness(0, 0, 12, 12) },
                            new CopyTextButton { TextToCopy = () => page.Results, Margin = new Thickness(0, 0, 12, 12) },
                        },
                    },
                    results,
                },
            },
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            show();
            page.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => page.PropertyChanged -= follow;
        return view;
    }

    // The signal gate page: the startup check, the buttons, the status, the live counters and the
    // result, which Copy summary copies into the record. The menu keeps one page for
    // the life of the app, but each opening builds a new view, so a view follows the page only
    // while it is shown: a view that stayed subscribed would stay alive, and be updated every
    // second, until the app ends.
    private static ScrollViewer SignalGatePage(SignalGateViewModel page)
    {
        var startup = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "name" } };
        var counters = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        var result = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        PropertyChangedEventHandler follow = (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(SignalGateViewModel.StartupCheck):
                    startup.Text = page.StartupCheck;
                    break;
                case nameof(SignalGateViewModel.Status):
                    status.Text = page.Status;
                    break;
                case nameof(SignalGateViewModel.Counters):
                    counters.Text = page.Counters;
                    break;
                case nameof(SignalGateViewModel.Result):
                    result.Text = page.Result;
                    break;
                default:
                    break;
            }
        };

        var buttons = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Button { Content = "Start 4-hour run", Command = page.StartGateRunCommand, Margin = new Thickness(0, 0, 12, 12) },
                new Button { Content = "Start 10-minute run", Command = page.StartShortRunCommand, Margin = new Thickness(0, 0, 12, 12) },
                new Button { Content = "Stop", Command = page.StopCommand, Margin = new Thickness(0, 0, 12, 12) },
                new CopyTextButton { TextToCopy = () => page.Result, Margin = new Thickness(0, 0, 12, 12) },
            },
        };

        var view = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = SignalGateViewModel.Description, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } },
                    startup,
                    buttons,
                    status,
                    counters,
                    result,
                },
            },
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            startup.Text = page.StartupCheck;
            status.Text = page.Status;
            counters.Text = page.Counters;
            result.Text = page.Result;
            page.PropertyChanged += follow;
        };
        view.DetachedFromVisualTree += (_, _) => page.PropertyChanged -= follow;
        return view;
    }
}
