// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S3.0.1: the JIT setup screen, rendered headless and opened from Settings as a user opens it,
// driven through each state of C-0006 section 5 and each reason of a failure. Each test asserts
// the text on screen, the progress bar, the button and the warnings, and that Avalonia logged
// nothing, which a failed binding would.
public sealed class JitSetupPageTests
{
    public static TheoryData<JitState, string, string> States { get; } = new()
    {
        { JitState.NotDebugged, "Not enabled (not_debugged)", "JIT is not enabled. Follow the steps above, then tap Enable JIT." },
        { JitState.DebuggerAttached, "StikDebug is attached (debugger_attached)", "StikDebug is attached. Paneport is about to ask for memory that can run code." },
        { JitState.Requesting, "Getting memory (requesting)", "Paneport is asking for memory that can run code. This takes a few seconds." },
        { JitState.WaitingDetach, "Waiting for StikDebug to let go (waiting_detach)", "The memory is mapped. Waiting for StikDebug to let go of Paneport." },
        { JitState.Verifying, "Checking the memory (verifying)", "Checking that the memory runs code. This takes a moment." },
        { JitState.Ready, "Ready (ready)", "JIT is ready until Paneport is closed." },
        { JitState.Failed, "Failed (failed)", "JIT could not be set up." },
    };

    public static TheoryData<JitFailure, string> Failures { get; } = new()
    {
        { JitFailure.None, "JIT setup failed, and the host gave no reason." },
        { JitFailure.MemoryLimit, "iOS gives Paneport too little memory for the JIT pool, which needs at least 256 MiB and at most one eighth of the memory limit." },
        { JitFailure.PoolTimeout, "StikDebug did not hand over all the memory within 60 seconds." },
        { JitFailure.DetachTimeout, "StikDebug did not let go of Paneport within 30 seconds." },
        { JitFailure.RegionRefused, "StikDebug handed over memory that Paneport cannot use." },
        { JitFailure.Mapping, "Paneport could not map the memory that StikDebug handed over." },
        { JitFailure.DebuggerLost, "StikDebug left before it had handed over the memory." },
        { JitFailure.Verification, "The memory did not run code when Paneport tested it." },
        { JitFailure.SystemFailure, "iOS refused a call that JIT setup needs." },
    };

    private const string Advice = "Close Paneport in the app switcher, open it again and tap Enable JIT again. If that does not help, close LocalDevVPN, StikDebug and Paneport, wait a moment, then turn LocalDevVPN on, open Paneport and tap Enable JIT.";

    [AvaloniaTheory]
    [MemberData(nameof(States))]
    public void EachStateShowsItsTextItsProgressBarAndItsButton(JitState state, string text, string message)
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(state);
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        Assert.Equal(text, Text(page, "StateText"));
        Assert.Equal(message, Text(page, "StateMessage"));
        var working = state is JitState.DebuggerAttached or JitState.Requesting or JitState.WaitingDetach or JitState.Verifying;
        Assert.Equal(working, Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);
        Assert.Equal(state == JitState.NotDebugged, Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.Equal(state == JitState.Failed, Control<TextBlock>(page, "FailureText").IsEffectivelyVisible);
        Assert.False(Control<TextBlock>(page, "ForeignDebugger").IsEffectivelyVisible);
        Assert.Equal("JIT setup", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Failures))]
    public void EachFailureShowsItsReasonAndTheAdvice(JitFailure failure, string reason)
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.Failed, failure);
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        var shown = Control<TextBlock>(page, "FailureText");
        Assert.True(shown.IsEffectivelyVisible);
        Assert.Equal($"{reason} {Advice}", shown.Text);
        Assert.Equal("Failed (failed)", Text(page, "StateText"));
        Assert.False(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);
        Assert.False(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    // The page follows the host's events as the user waits for StikDebug: one walk through the
    // whole request, state by state, as L3 acceptance step 4 lists it.
    [AvaloniaFact]
    public void ThePageFollowsTheWholeRequestAsTheHostsEventsArrive()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        using var harness = ShellHarness.Show(fakes);
        var page = OpenPage(harness);

        Move(harness, fakes, JitState.DebuggerAttached);
        Assert.Equal("StikDebug is attached (debugger_attached)", Text(page, "StateText"));
        Assert.True(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);
        Assert.Equal(["NoteJitForeground", "RequestJitPool(512)"], fakes.Host.JitCalls);

        fakes.Host.JitStatus = fakes.Host.JitStatus with { RegionsPlanned = 4, RegionsMapped = 2 };
        Move(harness, fakes, JitState.Requesting);
        Assert.Equal("Getting memory (requesting)", Text(page, "StateText"));
        Assert.Equal("2 of 4 regions", Text(page, "ProgressText"));
        Assert.True(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);

        Move(harness, fakes, JitState.WaitingDetach);
        Assert.Equal("Waiting for StikDebug to let go (waiting_detach)", Text(page, "StateText"));
        Assert.False(Control<TextBlock>(page, "ProgressText").IsEffectivelyVisible);

        Move(harness, fakes, JitState.Verifying);
        Assert.Equal("Checking the memory (verifying)", Text(page, "StateText"));
        Assert.True(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);

        fakes.Host.JitStatus = fakes.Host.JitStatus with { RequestedMiB = 512, PoolMiB = 512, AuthorizationMilliseconds = 2_960 };
        Move(harness, fakes, JitState.Ready);
        Assert.Equal("Ready (ready)", Text(page, "StateText"));
        Assert.False(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);
        Assert.False(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.Contains("2,960 ms", ShellHarness.TextsIn(page));

        Assert.Equal(
            ["not_debugged", "debugger_attached", "requesting", "waiting_detach", "verifying", "ready"],
            Control<ItemsControl>(page, "Timeline").Items.Cast<string>().Select(line => line[(line.LastIndexOf(' ') + 1)..]));
        Assert.Empty(warnings.Entries);
    }

    // A mapped region raises no host event, so the memory timeline's tick shows it.
    [AvaloniaFact]
    public void ARegionMappedBetweenEventsShowsOnTheNextSample()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.Requesting);
        fakes.Host.JitStatus = fakes.Host.JitStatus with { RegionsPlanned = 4, RegionsMapped = 1 };
        using var harness = ShellHarness.Show(fakes);
        var page = OpenPage(harness);
        Assert.Equal("1 of 4 regions", Text(page, "ProgressText"));

        fakes.Host.JitStatus = fakes.Host.JitStatus with { RegionsMapped = 3 };
        fakes.Memory.Sample();
        harness.Settle();

        Assert.Equal("3 of 4 regions", Text(page, "ProgressText"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AnUnverifiedBuildShowsTheWarningAndStillLetsTheUserGoOn()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        var warning = Control<TextBlock>(page, "BuildWarning");
        Assert.True(warning.IsEffectivelyVisible);
        Assert.Equal("JIT has not been verified on iOS 26.1 (build 23B85). You can go on, but it may not work.", warning.Text);
        Assert.Equal(Control<TextBlock>(page, "Intro").Foreground, warning.Foreground);
        Assert.NotEqual(Control<TextBlock>(page, "FailureText").Foreground, warning.Foreground);
        Assert.True(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AVerifiedBuildShowsNoWarning()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        fakes.VerifiedBuilds = VerifiedIosBuilds.Parse("""
            { "schemaVersion": 1, "builds": [ { "iosVersion": "26.1", "iosBuild": "23B85", "deviceModel": "iPhone18,1", "evidence": ["docs/evidence/2026-12-01-l3-jit.md"] } ] }
            """u8);
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        Assert.False(Control<TextBlock>(page, "BuildWarning").IsEffectivelyVisible);
        Assert.DoesNotContain(ShellHarness.TextsIn(page), text => text.Contains("has not been verified", StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AForeignDebuggerShowsItsMessageAndEnableStaysAvailable()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        fakes.Host.JitStatus = fakes.Host.JitStatus with { AttachedNow = true, DebuggedSinceLaunch = true, ForeignDebugger = true };
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        var message = Control<TextBlock>(page, "ForeignDebugger");
        Assert.True(message.IsEffectivelyVisible);
        Assert.Equal(
            "A debugger other than StikDebug is attached, such as Xcode's. Paneport sends it nothing. Detach it, then tap Enable JIT.",
            message.Text);
        Assert.Equal("Not enabled (not_debugged)", Text(page, "StateText"));
        Assert.True(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.DoesNotContain(fakes.Host.JitCalls, call => call.StartsWith("RequestJitPool", StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TappingEnableJitOpensTheRequestAfterTellingTheHost()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        using var harness = ShellHarness.Show(fakes);
        var page = OpenPage(harness);

        harness.Click(Control<Button>(page, "EnableButton"));

        Assert.Equal(
            ["stikdebug://enable-jit?bundle-id=com.example.test&pid=4242&script-name=universal.js"],
            fakes.UrlOpener.Opened);
        Assert.Equal(["NoteJitForeground", "SetJitEnablerOpened(True)", "OpenAsync"], fakes.Host.JitCalls);
        Assert.False(Control<TextBlock>(page, "OpenFailed").IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void ARefusedOpeningTellsTheUserToCheckThatStikDebugIsInstalled()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        fakes.UrlOpener.Result = false;
        using var harness = ShellHarness.Show(fakes);
        var page = OpenPage(harness);

        harness.Click(Control<Button>(page, "EnableButton"));

        var message = Control<TextBlock>(page, "OpenFailed");
        Assert.True(message.IsEffectivelyVisible);
        Assert.Equal("iOS did not open StikDebug. Check that StikDebug is installed, then tap Enable JIT again.", message.Text);
        Assert.Equal("SetJitEnablerOpened(False)", fakes.Host.JitCalls[^1]);
        Assert.True(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AnUnreadableStateShowsThatItCannotBeRead()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        fakes.Host.JitUnreadable = true;
        using var harness = ShellHarness.Show(fakes);

        var page = OpenPage(harness);

        Assert.Equal("Unknown (cannot be read)", Text(page, "StateText"));
        Assert.False(Control<Button>(page, "EnableButton").IsEffectivelyEnabled);
        Assert.False(Control<ProgressBar>(page, "Progress").IsEffectivelyVisible);
        Assert.Contains("Cannot be read", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void SettingsShowsTheJitStateAndOpensThePageAndBackReturnsToIt()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        using var harness = ShellHarness.Show(fakes);
        harness.OpenSection(ShellSection.Settings);
        var settings = harness.Page<SettingsPage>();
        Assert.Equal("Not enabled (not_debugged)", Text(settings, "JitState"));
        Assert.Contains("JIT", ShellHarness.TextsIn(settings));

        harness.Click(Control<Button>(settings, "OpenJitSetup"));

        Assert.IsType<JitSetupViewModel>(harness.Shell.CurrentPage);
        Assert.NotNull(harness.Page<JitSetupPage>());
        Assert.Equal("JIT setup", harness.View.FindControl<TextBlock>("Heading")?.Text);

        // The state moves while the setup page is on top; Settings shows it again on the way back.
        Move(harness, fakes, JitState.Ready);
        harness.Click(harness.View.FindControl<Button>("BackButton")!);

        Assert.IsType<SettingsViewModel>(harness.Shell.CurrentPage);
        Assert.Equal("Ready (ready)", Text(harness.Page<SettingsPage>(), "JitState"));
        Assert.Equal("Settings", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheSettingsBlockFollowsTheStateWhileSettingsIsShown()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(JitState.NotDebugged);
        using var harness = ShellHarness.Show(fakes);
        harness.OpenSection(ShellSection.Settings);

        Move(harness, fakes, JitState.Failed);

        Assert.Equal("Failed (failed)", Text(harness.Page<SettingsPage>(), "JitState"));
        Assert.Empty(warnings.Entries);
    }

    // The page on a phone held upright, with the longest text it can show: nothing is wider than the
    // screen, so the user scrolls down and never sideways.
    [AvaloniaTheory]
    [InlineData(JitState.NotDebugged, JitFailure.None, false)]
    [InlineData(JitState.NotDebugged, JitFailure.None, true)]
    [InlineData(JitState.Failed, JitFailure.MemoryLimit, false)]
    public void ThePageFitsAPhoneWidth(JitState state, JitFailure failure, bool foreign)
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = FakesIn(state, failure);
        fakes.Host.JitStatus = fakes.Host.JitStatus with { ForeignDebugger = foreign, AttachedNow = foreign };
        fakes.UrlOpener.Result = false;
        using var harness = ShellHarness.Show(fakes, width: 390, height: 844);

        var page = OpenPage(harness);

        var scroll = Control<ScrollViewer>(page, "Scroll");
        Assert.True(scroll.Viewport.Width <= 390);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"The page is {scroll.Extent.Width} wide in a view of {scroll.Viewport.Width}.");
        Assert.True(scroll.Extent.Height > 0);
        Assert.Empty(warnings.Entries);
    }

    private static FakeServices FakesIn(JitState state, JitFailure failure = JitFailure.None)
    {
        var fakes = new FakeServices();
        fakes.Host.JitStatus = new JitStatus { State = state, Failure = failure };
        return fakes;
    }

    // Opens the page from Settings, as a user does.
    private static JitSetupPage OpenPage(ShellHarness harness)
    {
        harness.OpenSection(ShellSection.Settings);
        var open = Control<Button>(harness.Page<SettingsPage>(), "OpenJitSetup");
        open.Command?.Execute(null);
        harness.Settle();
        return harness.Page<JitSetupPage>();
    }

    // The host's state moves and its event arrives, as on the UI thread.
    private static void Move(ShellHarness harness, FakeServices fakes, JitState state)
    {
        fakes.Host.JitStatus = fakes.Host.JitStatus with { State = state };
        fakes.Host.Raise(new HostEventInfo(JitPool.StateChangedEvent, (long)state, 0, 0));
        harness.Settle();
    }

    private static T Control<T>(Control root, string name)
        where T : Control =>
        root.FindControl<T>(name) ?? throw new InvalidOperationException($"The page has no control named {name}.");

    private static string? Text(Control root, string name) => Control<TextBlock>(root, name).Text;
}
