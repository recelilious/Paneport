// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S4.0.2: the console page of the device test flavor, rendered headless over a fake session and
// opened through the developer section, as the flavor's developer menu opens it. The main app has
// no template for it, so each test adds one and removes it again, as ViewTemplatesTests does.
public sealed class ConsolePageTests
{
    [AvaloniaFact]
    public void LinesKeepTheirOrderAndTheExitCodeShows()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        rig.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 7, 0));
        rig.Fakes.Host.RaiseLines(
            new HostLogEntry(LogLevel.Information, 1, "hello from the program", HostLineSource.GuestOutput, 7),
            new HostLogEntry(LogLevel.Warning, 1, "a problem", HostLineSource.GuestErrors, 7),
            new HostLogEntry(LogLevel.Information, 1, "second line", HostLineSource.GuestOutput, 7));
        rig.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        rig.Harness.Settle();

        var lines = Control<SelectableTextBlock>(page, "OutputText").Text!.Split('\n');
        Assert.Equal(
            [
                "console: Session started.",
                "console: Process started.",
                "hello from the program",
                "stderr: a problem",
                "second line",
                "console: Process exited with exit code 3.",
            ],
            lines.Skip(1));
        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Exit code", texts);
        Assert.Contains("3", texts);
        Assert.Equal("console.exe exited with exit code 3.", Control<TextBlock>(page, "Status").Text);
        Assert.Equal("Console", rig.Harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AJitThatIsNotReadyLeadsToTheOfferWhoseButtonOpensJitSetupAndBackReturns()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        Assert.False(Control<StackPanel>(page, "JitOffer").IsEffectivelyVisible);

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));

        Assert.Empty(rig.Session.Calls);
        var offer = Control<StackPanel>(page, "JitOffer");
        Assert.True(offer.IsEffectivelyVisible);
        Assert.Equal("Windows programs need JIT. Open JIT setup, enable JIT, and come back.", Control<TextBlock>(page, "JitOfferText").Text);

        rig.Harness.Click(Control<Button>(page, "OpenJitSetupButton"));

        Assert.IsType<JitSetupViewModel>(rig.Harness.Shell.CurrentPage);
        Assert.NotNull(rig.Harness.Page<JitSetupPage>());

        rig.Harness.Click(rig.Harness.View.FindControl<Button>("BackButton")!);

        Assert.Same(rig.Console, rig.Harness.Shell.CurrentPage);
        Assert.True(Control<StackPanel>(rig.Harness.Page<ConsolePage>(), "JitOffer").IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheHostRefusingForJitLeadsToTheSameOffer()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        rig.Session.StartFailure = new NativeHostException("JitNotReady", "The JIT pool is not ready.", null);
        var page = rig.OpenPage();

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));

        Assert.Equal(["Start"], rig.Session.Calls);
        Assert.True(Control<StackPanel>(page, "JitOffer").IsEffectivelyVisible);
        Assert.False(Control<TextBlock>(page, "FailureText").IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ASessionThatAlreadyRanLeadsToTheRelaunchMessageAndKeepsTheOutput()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        rig.Fakes.Host.RaiseLines(new HostLogEntry(LogLevel.Information, 1, "output of the first run", HostLineSource.GuestOutput, 7));
        rig.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        rig.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        rig.Harness.Settle();
        var output = Control<SelectableTextBlock>(page, "OutputText").Text;
        Assert.False(Control<TextBlock>(page, "RelaunchMessage").IsEffectivelyVisible);
        rig.Session.StartFailure = new NativeHostException("SessionExists", "A session has already run.", null);

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));

        var message = Control<TextBlock>(page, "RelaunchMessage");
        Assert.True(message.IsEffectivelyVisible);
        Assert.Equal(
            "A session has already run in this launch. Close Paneport in the app switcher, open it again, enable JIT and run the program again.",
            message.Text);
        Assert.Equal(output, Control<SelectableTextBlock>(page, "OutputText").Text);
        Assert.Contains("output of the first run", output, StringComparison.Ordinal);
        Assert.False(Control<StackPanel>(page, "JitOffer").IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ARunFromTheListLaunchesThatProgram()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        var buttons = Buttons(Control<ItemsControl>(page, "Programs"));
        Assert.Equal(2, buttons.Count);
        Assert.Contains("Asks for executable memory.", ShellHarness.TextsIn(page));

        rig.Harness.Click(buttons[1]);

        Assert.Equal(["Start", "Launch(pool.exe requests)"], rig.Session.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheSummaryShowsTheHighestFootprintOfTheRun()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        Assert.False(Control<StackPanel>(page, "Summary").IsEffectivelyVisible);

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        rig.Fakes.Host.Budget = new MemoryBudget(
            6_144 * FakeRuntimeHost.BytesPerMegabyte,
            3_000 * FakeRuntimeHost.BytesPerMegabyte,
            3_144 * FakeRuntimeHost.BytesPerMegabyte,
            false);
        rig.Fakes.Memory.Sample();
        rig.Harness.Settle();

        Assert.True(Control<StackPanel>(page, "Summary").IsEffectivelyVisible);
        var texts = ShellHarness.TextsIn(page);
        Assert.Contains("Peak memory footprint", texts);
        Assert.Contains("3,144 MB", texts);
        Assert.Contains("JIT pool granted", texts);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AnUnavailableSessionDisablesTheButtonsAndSaysWhy()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Session.Unavailable = "The iOS simulator has no JIT, so no Windows program can run.";
        var page = rig.OpenPage();

        Assert.False(Control<Button>(page, "RunSampleButton").IsEffectivelyEnabled);
        Assert.All(Buttons(Control<ItemsControl>(page, "Programs")), button => Assert.False(button.IsEffectivelyEnabled));
        var unavailable = Control<TextBlock>(page, "Unavailable");
        Assert.True(unavailable.IsEffectivelyVisible);
        Assert.Equal("The iOS simulator has no JIT, so no Windows program can run.", unavailable.Text);
        Assert.Equal("Programs cannot run in this build.", Control<TextBlock>(page, "Status").Text);
        Assert.False(Control<Button>(page, "TerminateButton").IsEffectivelyEnabled);
        Assert.False(Control<Button>(page, "StopButton").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheTerminateAndStopButtonsFollowTheRun()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        Assert.False(Control<Button>(page, "TerminateButton").IsEffectivelyEnabled);

        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));

        Assert.True(Control<Button>(page, "TerminateButton").IsEffectivelyEnabled);
        Assert.True(Control<Button>(page, "StopButton").IsEffectivelyEnabled);
        rig.Harness.Click(Control<Button>(page, "TerminateButton"));
        rig.Harness.Click(Control<Button>(page, "StopButton"));
        rig.Dispatcher.RunPending();
        Assert.Equal(["Start", "Launch(console.exe)", "Terminate(7)", "Stop"], rig.Session.Calls);
        Assert.Empty(warnings.Entries);
    }

    // The page on a phone held upright, with everything it can show at once: nothing is wider than
    // the screen, so the user scrolls down and never sideways.
    [AvaloniaFact]
    public void ThePageFitsAPhoneWidthWithEveryMessageAndALongOutput()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        rig.Fakes.Host.JitStatus = Ready();
        rig.Session.CompletePrefix();
        var page = rig.OpenPage();
        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        rig.Fakes.Host.RaiseLines(
            new HostLogEntry(LogLevel.Information, 1, new string('x', 400), HostLineSource.GuestOutput, 7),
            new HostLogEntry(LogLevel.Information, 1, string.Join(' ', Enumerable.Repeat("a long sentence of words", 30)), HostLineSource.Runtime));
        rig.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        rig.Session.StartFailure = new NativeHostException("JitNotReady", "x", null);
        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        rig.Session.StartFailure = new NativeHostException("SessionExists", "A session has already run.", null);
        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        Assert.True(Control<TextBlock>(page, "RelaunchMessage").IsEffectivelyVisible);
        rig.Session.StartFailure = new NativeHostException("InvalidArgument", new string('m', 200), null);
        rig.Harness.Click(Control<Button>(page, "RunSampleButton"));
        Assert.True(Control<TextBlock>(page, "FailureText").IsEffectivelyVisible);
        Assert.True(Control<StackPanel>(page, "JitOffer").IsEffectivelyVisible);

        var scroll = Control<ScrollViewer>(page, "Scroll");
        Assert.True(scroll.Viewport.Width <= 390);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"The page is {scroll.Extent.Width} wide in a view of {scroll.Viewport.Width}.");
        Assert.True(scroll.Extent.Height > 0);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ABuildWithoutAnExportHasNoExportButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = new Rig();
        var page = rig.OpenPage();

        Assert.False(Control<StackPanel>(page, "Export").IsEffectivelyVisible);
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text == "Export diagnostics");
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheExportButtonRunsTheExportWithoutARunAndShowsItsSentenceWithinTheWidth()
    {
        using var warnings = AvaloniaWarnings.Record();
        var sentence = "Wrote the export to evidence/paneport-evidence-20261213-080000.txt. " + new string('x', 150);
        using var rig = new Rig(() => Task.FromResult(sentence));
        var page = rig.OpenPage();
        Assert.True(Control<StackPanel>(page, "Export").IsEffectivelyVisible);
        Assert.False(Control<SelectableTextBlock>(page, "ExportText").IsEffectivelyVisible);

        rig.Harness.Click(Control<Button>(page, "ExportButton"));
        rig.Harness.Settle();

        Assert.Empty(rig.Session.Calls);
        Assert.Equal(sentence, Control<SelectableTextBlock>(page, "ExportText").Text);
        Assert.True(Control<SelectableTextBlock>(page, "ExportText").IsEffectivelyVisible);
        var scroll = Control<ScrollViewer>(page, "Scroll");
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"The page is {scroll.Extent.Width} wide in a view of {scroll.Viewport.Width}.");
        Assert.Empty(warnings.Entries);
    }

    private static List<Button> Buttons(Visual root) => [.. root.GetVisualDescendants().OfType<Button>()];

    private static JitStatus Ready() => new() { State = JitState.Ready, RequestedMiB = 512, PoolMiB = 512 };

    private static T Control<T>(Control root, string name)
        where T : Control =>
        root.FindControl<T>(name) ?? throw new InvalidOperationException($"The page has no control named {name}.");

    // The device test flavor's wiring in miniature: one console for the life of the app, its view
    // template registered by the flavor, and the page opened through the developer section.
    private sealed class Rig : IDisposable
    {
        private readonly IDataTemplate _template = ViewTemplates.For<ConsoleViewModel>(_ => new ConsolePage());

        public Rig(Func<Task<string>>? export = null)
        {
            Application.Current!.DataTemplates.Add(_template);
            Harness = ShellHarness.Show(
                Fakes,
                390,
                844,
                navigator => Console ??= new ConsoleViewModel(Session, Fakes.ToAppServices(), navigator, Fakes.Time, Dispatcher, export: export));
        }

        public FakeServices Fakes { get; } = new();

        public FakeGuestSession Session { get; } = new();

        public FakeUiDispatcher Dispatcher { get; } = new();

        public ShellHarness Harness { get; }

        public ConsoleViewModel? Console { get; private set; }

        public ConsolePage OpenPage()
        {
            Harness.OpenSection(ShellSection.Developer);
            return Harness.Page<ConsolePage>();
        }

        public void Dispose()
        {
            Harness.Dispose();
            Application.Current!.DataTemplates.Remove(_template);
        }
    }
}
