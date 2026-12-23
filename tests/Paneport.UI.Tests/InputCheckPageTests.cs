// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// The Input check page, opened from Settings as a player opens it, over a source with the app's own
// router: the states without, with one and with several controllers, what the drawing lights, the lines
// of the keyboard, the mouse and the fingers, and that no key leaves the page.
public sealed class InputCheckPageTests
{
    [AvaloniaFact]
    public void AHeadWithoutInputOffersNoCheck()
    {
        using var harness = ShellHarness.Show();
        harness.OpenSection(ShellSection.Settings);

        Assert.False(harness.Page<SettingsPage>().FindControl<Button>("OpenInputCheck")!.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void WithoutAControllerThePageSaysWhatToDo()
    {
        using var warnings = AvaloniaWarnings.Record();
        var source = new FakeInputCheckSource();
        using var harness = Open(source, answer: false);
        var page = harness.Page<InputCheckPage>();

        Assert.Equal("Looking for controllers, a keyboard and a mouse.", Text(page, "Status"));
        Assert.False(page.FindControl<TextBlock>("Connect")!.IsEffectivelyVisible);
        source.Answer();
        harness.Settle();

        Assert.False(page.FindControl<TextBlock>("Status")!.IsEffectivelyVisible);
        Assert.True(page.FindControl<TextBlock>("Connect")!.IsEffectivelyVisible);
        Assert.Empty(Diagrams(page));
        Assert.Contains(InputCheckViewModel.MenuText, ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheDrawingShowsButtonsSticksAndTriggersAndGoesWithItsController()
    {
        using var warnings = AvaloniaWarnings.Record();
        var source = new FakeInputCheckSource();
        var pad = source.PlugIn("Test Pad");
        using var harness = Open(source);
        var page = harness.Page<InputCheckPage>();
        Assert.Contains("Controller 1: Test Pad", ShellHarness.TextsIn(page));
        var diagram = Assert.Single(Diagrams(page));
        Assert.All(Elements(diagram), element => Assert.Equal(default, element.State));

        source.Press(pad, new PadReading { Y = true, DPadDown = true, LeftTrigger = 1, RightTrigger = 0.2f, LeftX = -1 });
        harness.Settle();

        Assert.Equal(["dpad", "left-stick", "lt", "rt", "y"], Elements(diagram).Where(element => element.State != default).Select(element => element.Element.Id).Order());
        Assert.True(Element(diagram, "y").State.Pressed);
        Assert.Equal(PadButtons.DPadDown, Element(diagram, "dpad").State.Buttons);
        Assert.Equal(-1, Element(diagram, "left-stick").State.DeflectionX);
        Assert.True(Element(diagram, "lt").State.Pressed);
        Assert.Equal(0.2, Element(diagram, "rt").State.Fill, 3);

        // It goes while Y is held: nothing stays lit.
        source.Unplug(pad);
        harness.Settle();
        Assert.Empty(Diagrams(page));
        Assert.True(page.FindControl<TextBlock>("Connect")!.IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AScreenReaderPassesOverTheDrawingAndReadsTheStateInWords()
    {
        var source = new FakeInputCheckSource();
        var pad = source.PlugIn("Test Pad");
        using var harness = Open(source);
        var page = harness.Page<InputCheckPage>();
        source.Press(pad, new PadReading { A = true });
        harness.Settle();

        Assert.All(Elements(Assert.Single(Diagrams(page))), element =>
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(element);
            Assert.False(peer.IsControlElement());
            Assert.False(peer.IsContentElement());
        });
        var words = page.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text?.StartsWith("Buttons: A.", StringComparison.Ordinal) == true);
        Assert.True(ControlAutomationPeer.CreatePeerForElement(words).IsContentElement());
    }

    [AvaloniaFact]
    public void SeveralControllersHaveADrawingEachAndFitAPhone()
    {
        using var warnings = AvaloniaWarnings.Record();
        var source = new FakeInputCheckSource();
        source.PlugIn("One");
        var second = source.PlugIn(null);
        using var harness = Open(source, width: 390, height: 844);
        var page = harness.Page<InputCheckPage>();

        source.Press(second, new PadReading { B = true });
        harness.Settle();

        var diagrams = Diagrams(page);
        Assert.Equal(2, diagrams.Count);
        Assert.False(Element(diagrams[0], "b").State.Pressed);
        Assert.True(Element(diagrams[1], "b").State.Pressed);
        Assert.All(diagrams, diagram =>
        {
            Assert.InRange(diagram.Bounds.Width, 300, 358);
            Assert.All(Elements(diagram), element =>
            {
                var middle = element.TranslatePoint(new Point(element.Bounds.Width / 2, element.Bounds.Height / 2), diagram)!.Value;
                Assert.True(new Rect(diagram.Bounds.Size).Contains(middle));
            });
        });
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void NoKeyLeavesThePageOrMovesTheFocusWhileItReads()
    {
        var source = new FakeInputCheckSource();
        using var harness = Open(source);
        var back = harness.View.FindControl<Button>("BackButton")!;
        back.Focus();
        harness.Settle();

        foreach (var key in new[] { PhysicalKey.Enter, PhysicalKey.Space, PhysicalKey.Escape, PhysicalKey.Tab, PhysicalKey.ArrowDown, PhysicalKey.ArrowRight })
        {
            harness.Window.KeyPressQwerty(key, RawInputModifiers.None);
            harness.Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            harness.Settle();
            Assert.IsType<InputCheckViewModel>(harness.Shell.CurrentPage);
            Assert.True(back.IsFocused);
        }

        // Once a game has the input, its own overlay lies in the same top level and gets the keys, and
        // here the button does.
        source.SetAccess(InputCheckAccess.Game);
        harness.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        harness.Settle();
        Assert.IsType<SettingsViewModel>(harness.Shell.CurrentPage);
    }

    [AvaloniaFact]
    public void TheBackButtonGivesTheInputBack()
    {
        var source = new FakeInputCheckSource();
        using var harness = Open(source);
        Assert.True(source.IsRead);

        harness.Click(harness.View.FindControl<Button>("BackButton")!);

        Assert.IsType<SettingsViewModel>(harness.Shell.CurrentPage);
        Assert.False(source.IsRead);
        Assert.Equal(0, source.Listeners);
    }

    [AvaloniaFact]
    public void FingersOnTheAreaAreCountedAndPlacedAndTheMouseIsNone()
    {
        var source = new FakeInputCheckSource();
        using var harness = Open(source, height: 500);
        var page = harness.Page<InputCheckPage>();
        var area = page.FindControl<Border>("TouchArea")!;
        var scroller = page.GetVisualDescendants().OfType<ScrollViewer>().First();
        area.BringIntoView();
        harness.Settle();
        var offset = scroller.Offset;
        Assert.True(offset.Y > 0);
        Point at(double x, double y) => area.TranslatePoint(new Point(area.Bounds.Width * x, area.Bounds.Height * y), harness.Window)!.Value;

        var first = harness.Window.TouchBegin(at(0.25, 0.25));
        var second = harness.Window.TouchBegin(at(0.75, 0.5));
        harness.Settle();
        Assert.Equal("Fingers: 2. 25% across and 25% down; 75% across and 50% down.", Text(page, "Touches"));

        // Far enough to scroll the page, which follows the last finger, and it does not.
        harness.Window.TouchMove(second, at(0.75, 0.7));
        harness.Window.TouchMove(second, at(0.75, 0.9));
        harness.Settle();
        Assert.Equal(offset, scroller.Offset);
        Assert.Equal("Fingers: 2. 25% across and 25% down; 75% across and 90% down.", Text(page, "Touches"));

        harness.Window.TouchEnd(first, at(0.25, 0.25));
        harness.Window.TouchEnd(second, at(0.75, 0.9));
        harness.Settle();
        Assert.Equal("Fingers: none.", Text(page, "Touches"));

        harness.Window.MouseDown(at(0.5, 0.5), Avalonia.Input.MouseButton.Left);
        harness.Settle();
        Assert.Equal("Fingers: none.", Text(page, "Touches"));
    }

    [AvaloniaFact]
    public void KeyboardAndMouseHaveTheirLines()
    {
        var source = new FakeInputCheckSource();
        using var harness = Open(source);
        var page = harness.Page<InputCheckPage>();
        Assert.Equal("No keyboard is connected.", Text(page, "Keyboard"));

        source.Connect(keyboard: true, mouse: true);
        source.Router.Key(4, true);
        source.Router.MouseButton(Core.Input.MouseButton.Right, true);
        harness.Settle();

        Assert.Equal("Keys held: A.", Text(page, "Keyboard"));
        Assert.StartsWith("Buttons held: right.", Text(page, "Mouse"), StringComparison.Ordinal);
    }

    private static ShellHarness Open(FakeInputCheckSource source, bool answer = true, double width = 1024, double height = 720)
    {
        var harness = ShellHarness.Show(new FakeServices { InputCheck = source }, width, height);
        harness.OpenSection(ShellSection.Settings);
        var button = harness.Page<SettingsPage>().FindControl<Button>("OpenInputCheck")!;
        button.BringIntoView();
        harness.Settle();
        harness.Click(button);
        if (answer)
        {
            source.Answer();
            harness.Settle();
        }

        return harness;
    }

    private static string? Text(InputCheckPage page, string name)
    {
        var text = page.FindControl<TextBlock>(name)!;
        Assert.True(text.IsEffectivelyVisible);
        return text.Text;
    }

    private static List<PadDiagram> Diagrams(InputCheckPage page) => page.GetVisualDescendants().OfType<PadDiagram>().ToList();

    private static List<PadElementView> Elements(PadDiagram diagram) => diagram.GetVisualChildren().OfType<PadElementView>().ToList();

    private static PadElementView Element(PadDiagram diagram, string id) => Elements(diagram).Single(element => element.Element.Id == id);
}
