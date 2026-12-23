// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// The Input check page over a source that has the app's own router in it: what it shows of controllers,
// the keyboard, the mouse and fingers, when it gives them back, and that it keeps nothing.
public sealed class InputCheckViewModelTests
{
    private readonly FakeInputCheckSource _source = new();
    private readonly RecordingLog _log = new();

    [Fact]
    public void ItReadsOnlyOnceTheSystemAnsweredAndSaysWhenThatTakesLong()
    {
        var page = Open(answer: false);

        Assert.Equal("Looking for controllers, a keyboard and a mouse.", page.Status);
        Assert.False(page.IsReading);
        Assert.True(page.HoldsKeys);
        _source.FireTimer();
        Assert.Equal("iOS has not answered for 5 seconds. The page starts when it does.", page.Status);

        _source.Answer();

        Assert.True(page.IsReading);
        Assert.Empty(page.Status);
    }

    [Fact]
    public void WithNothingConnectedItSaysSo()
    {
        var page = Open();

        Assert.True(page.LacksController);
        Assert.Empty(page.Pads);
        Assert.Equal("No keyboard is connected.", page.KeyboardText);
        Assert.Equal("No mouse is connected.", page.MouseText);
        Assert.Equal("Fingers: none.", page.TouchText);
    }

    [Fact]
    public void AControllerThatWasThereBeforeThePageIsNamedAndShowsItsState()
    {
        var pad = _source.PlugIn("Test Pad");
        var page = Open();

        var shown = Assert.Single(page.Pads);
        Assert.False(page.LacksController);
        Assert.Equal("Controller 1: Test Pad", shown.Title);
        Assert.Equal(PadState.Neutral, shown.State);

        // The values are those of PadMapping, which a game gets.
        _source.Press(pad, new PadReading { A = true, LeftShoulder = true, LeftX = 0.5f, RightY = -1, RightTrigger = 0.4f });

        Assert.Equal(new PadState(PadButtons.A | PadButtons.LeftShoulder, 0, 102, 16384, 0, 0, -32767), shown.State);
        Assert.Equal("Buttons: LB+A. Left stick: 50%, 0%. Right stick: 0%, -100%. Triggers: 0%, 40%.", shown.StateText);
    }

    [Fact]
    public void AControllerThatDisconnectsWithAButtonHeldIsGoneAndComesBackNeutral()
    {
        var pad = _source.PlugIn("Test Pad");
        var page = Open();
        _source.Press(pad, new PadReading { B = true });

        _source.Unplug(pad);

        Assert.Empty(page.Pads);
        Assert.True(page.LacksController);
        _source.PlugIn(null);
        var shown = Assert.Single(page.Pads);
        Assert.Equal("Controller 1", shown.Title);
        Assert.Equal(PadState.Neutral, shown.State);
    }

    [Fact]
    public void SeveralControllersKeepTheirSlotsAndTheirOrder()
    {
        var page = Open();
        var first = _source.PlugIn("One");
        var second = _source.PlugIn("Two");
        _source.PlugIn("Three");
        _source.Press(second, new PadReading { X = true });

        Assert.Equal(["Controller 1: One", "Controller 2: Two", "Controller 3: Three"], page.Pads.Select(pad => pad.Title));
        Assert.Equal([PadButtons.None, PadButtons.X, PadButtons.None], page.Pads.Select(pad => pad.State.Buttons));

        _source.Unplug(first);
        Assert.Equal([1, 2], page.Pads.Select(pad => pad.Slot));
        _source.PlugIn("Four");
        Assert.Equal(["Controller 1: Four", "Controller 2: Two", "Controller 3: Three"], page.Pads.Select(pad => pad.Title));
    }

    [Fact]
    public void KeysAreShownWhileTheyAreHeld()
    {
        var page = Open();
        _source.Connect(keyboard: true, mouse: false);

        Assert.Equal("Keys held: none.", page.KeyboardText);
        _source.Router.Key(225, true);
        _source.Router.Key(26, true);
        Assert.Equal("Keys held: LeftShift+W.", page.KeyboardText);
        _source.Router.Key(225, false);
        Assert.Equal("Keys held: W.", page.KeyboardText);

        _source.Router.ReleaseKeys();
        _source.Connect(keyboard: false, mouse: false);
        Assert.Equal("No keyboard is connected.", page.KeyboardText);
    }

    [Fact]
    public void TheMouseShowsItsButtonsItsMotionAndItsWheel()
    {
        var page = Open();
        _source.Connect(keyboard: false, mouse: true);

        _source.Router.MouseButton(MouseButton.Left, true);
        _source.Router.MouseMove(-12, 30);
        _source.Router.MouseWheel(0, 1.5f);

        Assert.Equal("Buttons held: left. Moved in all: 12 left, 30 down. Wheel in all: 1.5 up, 0 right.", page.MouseText);
    }

    [Fact]
    public void FingersShowTheirNumberAndPlace()
    {
        var page = Open();

        page.Touch(4, TouchPhase.Began, 0.25, 0.5);
        page.Touch(5, TouchPhase.Began, 2, -1);

        Assert.Equal("Fingers: 2. 25% across and 50% down; 100% across and 0% down.", page.TouchText);
        page.Touch(4, TouchPhase.Ended, 0.25, 0.5);
        page.Touch(5, TouchPhase.Cancelled, 0, 0);
        Assert.Equal("Fingers: none.", page.TouchText);
    }

    [Fact]
    public void LeavingGivesTheInputBackAndKeepsNothing()
    {
        var page = OpenWithEverythingHeld();

        page.NotifyHidden();

        Assert.False(_source.IsRead);
        Assert.Equal(0, _source.Listeners);
        AssertNothingIsKept(page);
        Assert.Empty(page.Status);
        page.Touch(9, TouchPhase.Began, 0.5, 0.5);
        Assert.Empty(page.TouchText);

        // Opened again, it starts from nothing.
        page.NotifyShown();
        _source.Answer();
        Assert.Equal("Keys held: none.", page.KeyboardText);
        Assert.Equal("Buttons held: none. Moved in all: 0 right, 0 down. Wheel in all: 0 up, 0 right.", page.MouseText);
    }

    [Fact]
    public void NothingOfTheInputReachesTheLog()
    {
        var page = OpenWithEverythingHeld();
        _source.Router.Key(26, false);
        page.NotifyHidden();

        Assert.Empty(_log.Lines);
    }

    [Fact]
    public void ALateAnswerDoesNotStartAPageThatWasLeft()
    {
        var page = Open(answer: false);
        page.NotifyHidden();

        _source.Answer();

        Assert.False(_source.IsRead);
        Assert.Equal(0, _source.Starts);
        Assert.False(page.HoldsKeys);
    }

    // Settings makes a new page at each visit.
    [Fact]
    public void PagesThatWereOpenedAndLeftWhileTheSystemIsSilentShareOneQuestionAndOnlyTheLastReads()
    {
        var left = Open(answer: false);
        left.NotifyHidden();
        var shown = Open(answer: false);

        _source.Answer();

        Assert.Equal(1, _source.Questions);
        Assert.Equal(1, _source.Starts);
        Assert.False(left.IsReading);
        Assert.True(shown.IsReading);
    }

    [Fact]
    public void InTheBackgroundItGivesTheInputBackAndStartsAgainAfterwards()
    {
        var page = OpenWithEverythingHeld();

        _source.SetAccess(InputCheckAccess.Background);

        Assert.False(_source.IsRead);
        AssertNothingIsKept(page);
        Assert.Equal("Paused while Paneport is in the background.", page.Status);

        _source.SetAccess(InputCheckAccess.Free);
        _source.Answer();
        Assert.True(page.IsReading);
        Assert.Equal(2, _source.Starts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGameTakesTheInputAndThePageStaysAwayUntilItIsOpenedAgain(bool answered)
    {
        var page = Open(answered);

        _source.SetAccess(InputCheckAccess.Game);

        Assert.False(_source.IsRead);
        AssertNothingIsKept(page);
        Assert.StartsWith("A game took the controllers", page.Status, StringComparison.Ordinal);

        // The end of the game and a trip to the background do not bring the page back.
        _source.SetAccess(InputCheckAccess.Background);
        _source.SetAccess(InputCheckAccess.Free);
        _source.Answer();
        Assert.False(_source.IsRead);
        Assert.StartsWith("A game took the controllers", page.Status, StringComparison.Ordinal);

        page.NotifyHidden();
        page.NotifyShown();
        _source.Answer();
        Assert.True(page.IsReading);
    }

    [Fact]
    public void WhileAGameHasTheInputThePageAsksForNothing()
    {
        _source.SetAccess(InputCheckAccess.Game);

        var page = Open();

        Assert.Equal(0, _source.Starts);
        Assert.False(page.HoldsKeys);
        Assert.StartsWith("A game took the controllers", page.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedStartIsSaidAndLoggedByTypeOnly()
    {
        _source.StartFailure = new InvalidOperationException("a message");

        var page = Open();

        Assert.False(page.IsReading);
        Assert.Equal("Paneport cannot read controllers, keyboards and mice here.", page.Status);
        Assert.Equal("Starting the input failed with InvalidOperationException.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public void TheTextAboutTheMenuNamesTheTimeOfTheCombination()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), MenuChord.Hold);
        Assert.Contains("for half a second", InputCheckViewModel.MenuText, StringComparison.Ordinal);
    }

    private static void AssertNothingIsKept(InputCheckViewModel page)
    {
        Assert.False(page.IsReading);
        Assert.False(page.HoldsKeys);
        Assert.False(page.LacksController);
        Assert.Empty(page.Pads);
        Assert.Empty(page.KeyboardText);
        Assert.Empty(page.MouseText);
        Assert.Empty(page.TouchText);
    }

    private InputCheckViewModel Open(bool answer = true)
    {
        var page = new InputCheckViewModel(_source, _log);
        page.NotifyShown();
        if (answer)
        {
            _source.Answer();
        }

        return page;
    }

    private InputCheckViewModel OpenWithEverythingHeld()
    {
        var pad = _source.PlugIn("Test Pad");
        var page = Open();
        _source.Connect(keyboard: true, mouse: true);
        _source.Press(pad, new PadReading { A = true });
        _source.Router.Key(26, true);
        _source.Router.MouseButton(MouseButton.Left, true);
        _source.Router.MouseMove(3, 4);
        page.Touch(1, TouchPhase.Began, 0.5, 0.5);
        Assert.Equal("Keys held: W.", page.KeyboardText);
        return page;
    }
}
