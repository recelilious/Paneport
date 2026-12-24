// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;

namespace Paneport.UI.Tests;

// Shows the shell the way the desktop head's composition root does, over the test fakes: the
// shell view model, the main view in a window, and the start once the window has opened.
internal sealed class ShellHarness : IDisposable
{
    private ShellHarness(FakeServices fakes, double width, double height, Func<INavigator, PageViewModel>? developerPage)
    {
        Fakes = fakes;
        Shell = new ShellViewModel(fakes.ToAppServices(), developerPage);
        View = new MainView { DataContext = Shell };
        Window = new Window { Width = width, Height = height, Content = View };
        Window.Opened += (_, _) => Shell.StartCommand.Execute(null);
        Window.Show();
        Settle();
    }

    public FakeServices Fakes { get; }

    public ShellViewModel Shell { get; }

    public MainView View { get; }

    public Window Window { get; }

    // The default size is the desktop head's window; a phone held upright is about 390 by 844. A
    // developer page adds the Developer section, as the device test flavor's developer menu does.
    public static ShellHarness Show(
        FakeServices? fakes = null,
        double width = 1024,
        double height = 720,
        Func<INavigator, PageViewModel>? developerPage = null) =>
        new(fakes ?? new FakeServices(), width, height, developerPage);

    // The page view that the shell shows now.
    public T Page<T>()
        where T : Control =>
        View.GetVisualDescendants().OfType<T>().Single();

    // Waits for the load of the page that the shell opened on, which the opening of the window
    // started, and lays the window out again. Show returns before that load ends where the page reads
    // through real file IO, and a test that looks at what the load gives waits here first.
    public async Task StartedAsync()
    {
        await (Shell.StartCommand.ExecutionTask ?? throw new InvalidOperationException("The shell has not started."));
        Settle();
    }

    // Waits for the load of the page that the latest choice of a section opened, and lays the window
    // out again, as StartedAsync does for the first page.
    public async Task SectionOpenedAsync()
    {
        await (Shell.OpenSectionCommand.ExecutionTask ?? throw new InvalidOperationException("No section was opened."));
        Settle();
    }

    // The text of every visible text block below a control, in visual order.
    public static IReadOnlyList<string> TextsIn(Visual root) =>
        root.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.Text is not null)
            .Select(text => text.Text!)
            .ToList();

    // Clicks the middle of a control with the mouse, as a user would.
    public void Click(Control control) => ClickTimes(control, 1);

    // Clicks a place of a control again and again, whatever is there by then, as a double tap does.
    // The place is given as fractions of the control's width and height.
    public void ClickTimes(Control control, int times, double height = 0.5, double width = 0.5)
    {
        var place = control.TranslatePoint(new Point(control.Bounds.Width * width, control.Bounds.Height * height), Window)
            ?? throw new InvalidOperationException("The control is not in the window.");
        for (var time = 0; time < times; time++)
        {
            Window.MouseDown(place, MouseButton.Left);
            Window.MouseUp(place, MouseButton.Left);
            Settle();
        }
    }

    // The navigation bar's buttons, in order.
    public IReadOnlyList<Button> NavigationButtons()
    {
        var navigation = View.FindControl<ItemsControl>("Navigation")
            ?? throw new InvalidOperationException("The main view has no navigation bar.");
        return navigation.GetVisualDescendants().OfType<Button>().ToList();
    }

    // Opens a section through the navigation bar, as a user would.
    public void OpenSection(ShellSection section)
    {
        Click(NavigationButtons().Single(button => button.DataContext is NavigationEntry entry && entry.Section == section));
    }

    // Runs what the Steam pages' fake dispatcher queued, as the UI thread would, then settles.
    public void Flush()
    {
        Fakes.Dispatcher.RunPending();
        Settle();
    }

    // Runs what the dispatcher has queued and lays out the window, so that the view matches the
    // view models.
    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        Window.Close();
    }
}
