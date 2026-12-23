// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 7.1: what the game gets of the phone's keyboard, and when.
public sealed class GameKeyboardTests
{
    private const int A = 0x04;
    private const int B = 0x05;
    private const int D = 0x07;
    private const int Shift = 0xe1;

    private readonly FakeTimeProvider _time = new();
    private readonly RecordingInputSink _sink = new();
    private readonly ManualScheduler _scheduler;
    private readonly GameInputRouter _router;
    private readonly FakeKeyboardPanel _panel = new();
    private readonly GameKeyboard _keyboard;
    private int _changes;

    public GameKeyboardTests()
    {
        _scheduler = new ManualScheduler(_time);
        _router = new GameInputRouter(_sink, _time, _scheduler.Schedule) { IsActive = true };
        _keyboard = new GameKeyboard(_router, _panel, _scheduler.Schedule);
        _keyboard.Changed += (_, _) => _changes++;
        _sink.Take();
    }

    // A game that reads the keyboard once a frame, at 30 frames per second, whatever the moment of its
    // first frame, sees each key down and each key up, a doubled letter as two presses, and Shift with
    // the capital.
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(16)]
    [InlineData(33)]
    public void AGameThatPollsOnceAFrameSeesEveryPress(int firstFrame)
    {
        _keyboard.Open();
        _sink.Take();
        _keyboard.Insert("aaBb");

        var held = new HashSet<uint>();
        var seen = new List<string>();
        _scheduler.Advance(TimeSpan.FromMilliseconds(firstFrame));
        for (var frame = 0; frame < 15; frame++)
        {
            foreach (var change in _sink.Take())
            {
                _ = change.State == 1 ? held.Add(change.Code) : held.Remove(change.Code);
            }

            var now = string.Join('+', held.Order().Select(code => $"{code:x2}"));
            if (seen.Count == 0 || seen[^1] != now)
            {
                seen.Add(now);
            }

            _scheduler.Advance(TimeSpan.FromMilliseconds(1000.0 / 30));
        }

        Assert.Equal(["04", "", "04", "", "05+e1", "", "05", ""], seen);
    }

    [Fact]
    public void ShiftGoesDownBeforeTheKeyAndUpAfterIt()
    {
        _keyboard.Open();
        _sink.Take();
        _keyboard.Insert("A");
        Assert.Equal([InputEvent.Key(Shift, true), InputEvent.Key(A, true)], _sink.Take());

        _scheduler.Advance(KeySender.Hold - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_sink.Take());
        _scheduler.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([InputEvent.Key(A, false), InputEvent.Key(Shift, false)], _sink.Take());
    }

    // The pause belongs to the press before it, so text that comes meanwhile waits too.
    [Fact]
    public void TextThatComesDuringThePauseWaitsForItsEnd()
    {
        _keyboard.Open();
        _keyboard.Insert("a");
        _scheduler.Advance(KeySender.Hold);
        _sink.Take();

        _keyboard.Insert("b");
        Assert.Empty(_sink.Take());
        _scheduler.Advance(KeySender.Gap);
        Assert.Equal([InputEvent.Key(B, true)], _sink.Take());

        _scheduler.Advance(KeySender.Hold + KeySender.Gap);
        Assert.Equal([InputEvent.Key(B, false)], _sink.Take());
        Assert.Equal(0, _scheduler.Pending);
    }

    [Fact]
    public void ReturnTabAndBackspaceAreKeysAndALineEndIsOneReturn()
    {
        _keyboard.Open();
        _sink.Take();
        _keyboard.Insert("\t\r\n\n");
        _keyboard.DeleteBackward();
        _scheduler.Advance(4 * (KeySender.Hold + KeySender.Gap));

        Assert.Equal([0x2b, 0x28, 0x28, 0x2a], _sink.Take().Where(key => key.State == 1).Select(key => (int)key.Code));
    }

    [Fact]
    public void OpeningLetsGoOfEverythingThatIsHeld()
    {
        var pad = new object();
        _router.Connected(pad);
        _router.Update(pad, new PadState(PadButtons.A, LeftX: 20000));
        _router.Key(A, true);
        _router.MouseButton(MouseButton.Left, true);
        _sink.Take();
        var released = 0;
        _router.Released += (_, _) => released++;

        _keyboard.Open();

        Assert.True(_panel.IsShown);
        Assert.Equal(
            [InputEvent.Key(A, false), InputEvent.MouseButton(MouseButton.Left, false), InputEvent.Gamepad(0, default)],
            _sink.Take());
        Assert.Equal(1, released);
    }

    // iOS gives a hardware keyboard's keys to the text view and to GameController, so the game would get
    // them twice. The mouse and the gamepads stay with the game.
    [Fact]
    public void WhileItIsOpenAHardwareKeyboardReachesTheGameThroughTheTextAlone()
    {
        _keyboard.Open();
        _sink.Take();
        _router.Key(A, true);
        _keyboard.Insert("a");
        _router.Key(A, false);
        Assert.Equal([InputEvent.Key(A, true)], _sink.Take());
        _router.MouseButton(MouseButton.Left, true);
        Assert.Equal([InputEvent.MouseButton(MouseButton.Left, true)], _sink.Take());

        _keyboard.Close();
        _sink.Take();
        _router.Key(A, true);
        Assert.Equal([InputEvent.Key(A, true)], _sink.Take());
    }

    public static TheoryData<string> Losses() => ["close", "menu", "foreground", "screen"];

    [Theory]
    [MemberData(nameof(Losses))]
    public void WhatWaitsIsDroppedAndTheKeysAreReleased(string loss)
    {
        _keyboard.Open();
        _keyboard.Insert("Abc");
        _sink.Take();

        switch (loss)
        {
            case "close":
                _keyboard.Close();
                break;
            case "menu":
                _router.IsBlocked = true;
                break;
            case "foreground":
                // What the iOS head calls when the scene deactivates.
                _router.ReleaseAll();
                break;
            default:
                _router.IsActive = false;
                break;
        }

        var keys = _sink.Take().Where(change => change.Kind == InputEventKind.Key).ToArray();
        Assert.Equal([0u, 0u], keys.Select(key => key.State));
        Assert.Equal([(uint)A, (uint)Shift], keys.Select(key => key.Code).Order());
        Assert.Equal(0, _scheduler.Pending);

        // The keyboard stays open for a trip out of the app and for the menu, whose row closes it.
        Assert.Equal(loss is "menu" or "foreground", _keyboard.IsOpen);
        Assert.Equal(_keyboard.IsOpen, _panel.IsShown);

        // The game that gets the input back gets none of the old text, also not before the next one.
        _router.IsActive = true;
        _router.IsBlocked = false;
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(_sink.Take(), change => change.Kind == InputEventKind.Key);
        _keyboard.Open();
        _keyboard.Insert("d");
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([InputEvent.Key(D, true), InputEvent.Key(D, false)], _sink.Take().Where(change => change.Kind == InputEventKind.Key));
    }

    [Fact]
    public void NothingIsTypedWhileTheMenuIsOpenOrTheKeyboardIsClosed()
    {
        _keyboard.Insert("a");
        _keyboard.DeleteBackward();
        _router.IsBlocked = true;
        _keyboard.Open();
        Assert.False(_keyboard.IsOpen);
        _router.IsBlocked = false;
        _keyboard.Open();
        _router.IsBlocked = true;
        _sink.Take();
        _keyboard.Insert("a");
        _keyboard.DeleteBackward();
        _router.IsBlocked = false;
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        Assert.DoesNotContain(_sink.Take(), change => change.Kind == InputEventKind.Key);
    }

    // Half of a name or a password is worse than none, so the whole text is refused, and the sentence
    // names no character of it.
    [Fact]
    public void ATextWithACharacterWithoutAKeyIsRefusedAsAWhole()
    {
        _keyboard.Open();
        _sink.Take();
        _changes = 0;

        _keyboard.Insert("Ren" + (char)0xe9);
        Assert.Empty(_sink.Take());
        Assert.Equal(GameKeyboard.UnknownCharacter, _keyboard.Notice);
        Assert.Equal(1, _changes);

        // The next text that is taken ends the notice.
        _keyboard.Insert("e");
        Assert.Empty(_keyboard.Notice);
        Assert.Equal(2, _changes);
        Assert.Single(_sink.Take());
    }

    [Fact]
    public void ALongTextIsRefusedAndTheLongestOneIsTyped()
    {
        _keyboard.Open();
        _sink.Take();
        _keyboard.Insert(new string('a', KeySender.MaxWaiting + 1));
        Assert.Equal(GameKeyboard.TooMuchText, _keyboard.Notice);
        Assert.Empty(_sink.Take());

        _keyboard.Insert(new string('a', KeySender.MaxWaiting));
        Assert.Empty(_keyboard.Notice);
        _scheduler.Advance(KeySender.MaxWaiting * (KeySender.Hold + KeySender.Gap));
        Assert.Equal(2 * KeySender.MaxWaiting, _sink.Take().Length);

        _keyboard.Insert(new string((char)0x4e2d, 1));
        _keyboard.Close();
        Assert.Empty(_keyboard.Notice);
    }

    [Fact]
    public void AKeyboardThatDoesNotOpenLeavesTheHardwareKeyboardWithTheGame()
    {
        _panel.Opens = false;
        _keyboard.Open();
        Assert.False(_keyboard.IsOpen);
        _sink.Take();

        _router.Key(A, true);
        Assert.Equal([InputEvent.Key(A, true)], _sink.Take());
        _keyboard.Close();
        Assert.Equal(1, _panel.Hidden);
    }
}
