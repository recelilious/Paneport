// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 7.1: what the game gets of the app's own keyboard, and when.
public sealed class GameKeyboardTests
{
    private const int A = 0x04;
    private const int B = 0x05;
    private const int C = 0x06;
    private const int D = 0x07;
    private const int Caps = 0x39;
    private const int Shift = 0xe1;
    private const int RightShift = 0xe5;
    private const int Control = 0xe0;
    private const int Alt = 0xe2;

    private readonly FakeTimeProvider _time = new();
    private readonly RecordingInputSink _sink = new();
    private readonly object _controller = new();
    private readonly ManualScheduler _scheduler;
    private readonly GameInputRouter _router;
    private readonly GameKeyboard _keyboard;
    private int _changes;

    public GameKeyboardTests()
    {
        _scheduler = new ManualScheduler(_time);
        _router = new GameInputRouter(_sink, _time, _scheduler.Schedule) { IsActive = true };
        _keyboard = new GameKeyboard(_router, _time, _scheduler.Schedule);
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
        Open();
        _keyboard.Paste("aaBb");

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
    public void ShiftGoesDownBeforeThePastedKeyAndUpAfterIt()
    {
        Open();
        _keyboard.Paste("A");
        Assert.Equal([Down(Shift), Down(A)], _sink.Take());

        _scheduler.Advance(KeySender.Hold - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_sink.Take());
        _scheduler.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([Up(A), Up(Shift)], _sink.Take());
    }

    // The pause belongs to the press before it, so text that comes meanwhile waits too.
    [Fact]
    public void TextThatComesDuringThePauseWaitsForItsEnd()
    {
        Open();
        _keyboard.Paste("a");
        _scheduler.Advance(KeySender.Hold);
        _sink.Take();

        _keyboard.Paste("b");
        Assert.Empty(_sink.Take());
        _scheduler.Advance(KeySender.Gap);
        Assert.Equal([Down(B)], _sink.Take());

        _scheduler.Advance(KeySender.Hold + KeySender.Gap);
        Assert.Equal([Up(B)], _sink.Take());
        Assert.Equal(0, _scheduler.Pending);
    }

    [Fact]
    public void ReturnAndTabArePastedAsKeysAndALineEndIsOneReturn()
    {
        Open();
        _keyboard.Paste("\t\r\n\n");
        _scheduler.Advance(4 * (KeySender.Hold + KeySender.Gap));

        Assert.Equal([0x2b, 0x28, 0x28], _sink.Take().Where(key => key.State == 1).Select(key => (int)key.Code));
    }

    [Fact]
    public void AKeyIsDownForAsLongAsTheFingerIsOnItAndAtLeastTheShortestPress()
    {
        Open();
        _keyboard.Began(1, Key(A));
        Assert.Equal([Down(A)], _sink.Take());
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(A)));
        _scheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_sink.Take());
        _keyboard.Ended(1);
        Assert.Equal([Up(A)], _sink.Take());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(A)));

        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Tap(B);
        Assert.Equal([Down(B)], _sink.Take());
        _scheduler.Advance(KeySender.Hold);
        Assert.Equal([Up(B)], _sink.Take());
    }

    [Fact]
    public void ATappedShiftStaysDownForTheNextKeyAndGoesUpWithIt()
    {
        Open();
        TapAndWait(Shift);
        Assert.Equal([Down(Shift)], _sink.Take());
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(Shift)));

        _keyboard.Began(1, Key(A));
        _scheduler.Advance(TimeSpan.FromMilliseconds(10));
        _keyboard.Ended(1);

        // The finger was quick: Shift stays as long as the key that got it.
        Assert.Equal([Down(A)], _sink.Take());
        _scheduler.Advance(KeySender.Hold);
        Assert.Equal([Up(A), Up(Shift)], _sink.Take());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));

        TapAndWait(B);
        Assert.Equal([Down(B), Up(B)], _sink.Take());
    }

    [Fact]
    public void ATappedShiftGoesUpBeforeTheKeyAfterTheOneThatGotIt()
    {
        Open();
        TapAndWait(Shift);
        _sink.Take();

        _keyboard.Began(1, Key(A));
        _scheduler.Advance(TimeSpan.FromMilliseconds(100));
        _keyboard.Began(2, Key(B));
        Assert.Equal([Down(A), Up(Shift), Down(B)], _sink.Take());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
        _keyboard.Ended(1);
        _keyboard.Ended(2);
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([Up(A), Up(B)], _sink.Take());
    }

    [Fact]
    public void TwoTapsLockAKeyUntilItIsTappedAgain()
    {
        Open();
        Tap(Shift);
        _scheduler.Advance(TimeSpan.FromMilliseconds(300));
        Tap(Shift);
        Assert.Equal(BoardKeyState.Locked, _keyboard.StateOf(Key(Shift)));

        TapAndWait(A);
        TapAndWait(B);
        Assert.Equal([Down(Shift), Down(A), Up(A), Down(B), Up(B)], _sink.Take());

        TapAndWait(Shift);
        Assert.Equal([Up(Shift)], _sink.Take());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
    }

    [Fact]
    public void ALateSecondTapLetsGo()
    {
        Open();
        Tap(Shift);
        _scheduler.Advance(TimeSpan.FromMilliseconds(351));
        TapAndWait(Shift);

        Assert.Equal([Down(Shift), Up(Shift)], _sink.Take());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
    }

    [Fact]
    public void AKeyThatGotAShiftEndsTheTimeForTheSecondTap()
    {
        Open();
        Tap(Shift);
        Tap(A);
        _scheduler.Advance(TimeSpan.FromMilliseconds(100));
        Tap(Shift);

        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(Shift)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AModifierThatIsHeldGoesUpWithTheFinger(bool withAKey)
    {
        Open();
        _keyboard.Began(1, Key(Control));
        if (withAKey)
        {
            TapAndWait(A);
            TapAndWait(B);
        }
        else
        {
            _scheduler.Advance(TimeSpan.FromMilliseconds(301));
        }

        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(Control)));
        _keyboard.Ended(1);
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        InputEvent[] sent = withAKey
            ? [Down(Control), Down(A), Up(A), Down(B), Up(B), Up(Control)]
            : [Down(Control), Up(Control)];
        Assert.Equal(sent, _sink.Take());
    }

    [Fact]
    public void TwoKeysThatOverlapAfterATapGetTheShiftOneAfterTheOther()
    {
        Open();
        TapAndWait(Shift);
        _sink.Take();

        _keyboard.Began(1, Key(A));
        _scheduler.Advance(TimeSpan.FromMilliseconds(60));
        _keyboard.Began(2, Key(B));
        _keyboard.Ended(1);
        _scheduler.Advance(TimeSpan.FromMilliseconds(60));
        _keyboard.Ended(2);

        Assert.Equal([Down(A), Up(Shift), Down(B), Up(A), Up(B)], _sink.Take());
    }

    [Fact]
    public void BothShiftKeysLatchOnTheirOwn()
    {
        Open();
        TapAndWait(Shift);
        TapAndWait(RightShift);
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(Shift)));
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(RightShift)));
        _sink.Take();

        TapAndWait(A);

        Assert.Equal([Down(A), Up(A), Up(Shift), Up(RightShift)], _sink.Take());
    }

    [Fact]
    public void AFingerThatIosTakesBackTapsNothingAndChangesNothingThatStayed()
    {
        Open();
        _keyboard.Began(1, Key(Shift));
        _keyboard.Cancelled(1);
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([Down(Shift), Up(Shift)], _sink.Take());

        TapAndWait(Shift);
        _keyboard.Began(2, Key(Shift));
        _keyboard.Cancelled(2);
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(Shift)));

        _keyboard.Began(3, Key(A));
        _scheduler.Advance(KeySender.Hold);
        _keyboard.Cancelled(3);
        Assert.Equal([Down(Shift), Down(A), Up(A), Up(Shift)], _sink.Take());
    }

    [Fact]
    public void AnotherPageLetsGoOfWhatFingersHoldAndKeepsWhatStays()
    {
        Open();
        TapAndWait(Alt);
        Tap(Shift);
        Tap(Shift);
        _keyboard.Began(1, Key(Control));
        _keyboard.Began(2, Key(A));
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        _sink.Take();

        _keyboard.LetGoOfFingers();
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        // Alt was tapped, and the key got it, so it goes with the key; Control was only under a finger.
        Assert.Equal([A, Control, Alt], _sink.Take().Where(key => key.State == 0).Select(key => (int)key.Code).OrderBy(code => code != A).ThenBy(code => code));
        Assert.Equal(BoardKeyState.Locked, _keyboard.StateOf(Key(Shift)));
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Control)));
        _keyboard.Ended(1);
        _keyboard.Ended(2);
        Assert.Empty(_sink.Take());
    }

    [Fact]
    public void ACombinationLetsGoOfEverythingAndIsTypedAsOne()
    {
        Open();
        Tap(Shift);
        Tap(Shift);
        TapAndWait(Control);
        _sink.Take();
        _sink.BatchSizes.Clear();
        var key = Combination("Alt+F4");

        _keyboard.Began(1, key);

        Assert.Equal([Up(Shift), Up(Control), Down(Alt), Down(0x3d)], _sink.Take().OrderBy(change => change.State));
        Assert.Equal(2, _sink.BatchSizes[^1]);
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(key));
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
        _scheduler.Advance(KeySender.Hold);
        Assert.Equal([Up(0x3d), Up(Alt)], _sink.Take());
        Assert.Equal(2, _sink.BatchSizes[^1]);
        _keyboard.Ended(1);
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(key));
    }

    [Fact]
    public void WhileATextIsTypedAKeyWaitsBehindItAndTheFourDoNothing()
    {
        Open();
        _keyboard.Paste("ab");

        _keyboard.Began(1, Key(Shift));
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
        _keyboard.Ended(1);
        _keyboard.Began(2, Key(D));
        Assert.Equal(BoardKeyState.Down, _keyboard.StateOf(Key(D)));
        _keyboard.Ended(2);
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal([Down(A), Up(A), Down(B), Up(B), Down(D), Up(D)], _sink.Take());
    }

    [Fact]
    public void PastingLetsGoOfWhatTheKeyboardHoldsFirst()
    {
        Open();
        Tap(Shift);
        Tap(Shift);
        _keyboard.Began(1, Key(C));
        _sink.Take();

        _keyboard.Paste("a");

        Assert.Equal([Up(C), Up(Shift), Down(A)], _sink.Take());
    }

    [Fact]
    public void WithCapsLockOnPastedLettersComeOutAsTheyStand()
    {
        Open();
        TapAndWait(Caps);
        Assert.True(_router.IsCapsLockOn);
        _sink.Take();

        _keyboard.Paste("aB1!");
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(
            [Down(Shift), Down(A), Up(A), Up(Shift), Down(B), Up(B), Down(0x1e), Up(0x1e), Down(Shift), Down(0x1e), Up(0x1e), Up(Shift)],
            _sink.Take());
    }

    [Fact]
    public void ADigitOfTheNumberPadTurnsNumLockOnFirst()
    {
        Open();

        _keyboard.Began(1, KeyboardLayout.KeysOf(KeyboardPage.More).Single(key => key.Usages[0] == 0x5c));

        Assert.Equal([Down(0x53), Up(0x53), Down(0x5c)], _sink.Take());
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

        Assert.True(_router.IsTyping);
        Assert.Equal(
            [Up(A), InputEvent.MouseButton(MouseButton.Left, false), InputEvent.Gamepad(0, default)],
            _sink.Take());
        Assert.Equal(1, released);
    }

    [Fact]
    public void WhileItIsOpenAHardwareKeyboardStillReachesTheGame()
    {
        Open();

        _router.Key(A, true);
        _router.Key(A, false);

        Assert.Equal([Down(A), Up(A)], _sink.Take());
    }

    public static TheoryData<string> Losses() =>
        ["close", "menu", "foreground", "screen", "a controller comes", "a controller goes"];

    [Theory]
    [MemberData(nameof(Losses))]
    public void WhatWaitsIsDroppedAndTheKeysAreReleased(string loss)
    {
        _router.Connected(_controller);
        Open();
        _keyboard.Paste("Abc");
        _sink.Take();

        Lose(loss);

        var keys = _sink.Take().Where(change => change.Kind == InputEventKind.Key).ToArray();
        Assert.Equal([0u, 0u], keys.Select(key => key.State));
        Assert.Equal([(uint)A, (uint)Shift], keys.Select(key => key.Code).Order());
        Assert.Equal(0, _scheduler.Pending);

        // The keyboard stays open for a trip out of the app, for a controller and for the menu, whose row closes it.
        Assert.Equal(loss is not ("close" or "screen"), _keyboard.IsOpen);

        // The game that gets the input back gets none of the old text, also not before the next one.
        _router.IsActive = true;
        _router.IsBlocked = false;
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(_sink.Take(), change => change.Kind == InputEventKind.Key && change.Code is A or B or C);
        _keyboard.Open();
        _sink.Take();
        _keyboard.Paste("d");
        _scheduler.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([Down(D), Up(D)], _sink.Take().Where(change => change.Kind == InputEventKind.Key));
    }

    [Theory]
    [MemberData(nameof(Losses))]
    public void WhatIsHeldOrStaysDownGoesUpOnce(string loss)
    {
        _router.Connected(_controller);
        Open();
        Tap(Alt);
        Tap(Alt);
        TapAndWait(Shift);
        _keyboard.Began(1, Key(Control));
        _keyboard.Began(2, Key(A));
        _sink.Take();
        var isTold = false;
        _keyboard.KeysChanged += (_, _) => isTold = true;

        Lose(loss);
        Assert.True(isTold);
        _keyboard.Ended(1);
        _keyboard.Ended(2);
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        var keys = _sink.Take().Where(change => change.Kind == InputEventKind.Key).ToList();
        Assert.All(keys, key => Assert.Equal(0u, key.State));
        Assert.Equal([(uint)A, (uint)Control, (uint)Shift, (uint)Alt], keys.Select(key => key.Code).Order());
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Alt)));
        Assert.Equal(0, _scheduler.Pending);
    }

    // Another may let everything of the output go, as when the controls change.
    [Fact]
    public void WhatAnotherLetGoOfIsNotReleasedAgain()
    {
        Open();
        TapAndWait(Shift);
        _router.OutputFor(_time, _scheduler.Schedule).LetGo();
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
        _sink.Take();
        List<BoardKeyState> told = [];
        _keyboard.KeysChanged += (_, _) => told.Add(_keyboard.StateOf(Key(A)));

        TapAndWait(A);

        // Told before the key goes down as well, for the light of what is up by then.
        Assert.Equal([BoardKeyState.Up, BoardKeyState.Down, BoardKeyState.Up], told);
        Assert.Equal([Down(A), Up(A)], _sink.Take());
    }

    [Fact]
    public void NothingIsTypedWhileTheMenuIsOpenOrTheKeyboardIsClosed()
    {
        _keyboard.Paste("a");
        _keyboard.Began(1, Key(A));
        _router.IsBlocked = true;
        _keyboard.Open();
        Assert.False(_keyboard.IsOpen);
        _router.IsBlocked = false;
        _keyboard.Open();
        _router.IsBlocked = true;
        _sink.Take();
        _keyboard.Paste("a");
        _keyboard.Began(2, Key(A));
        _router.IsBlocked = false;
        _scheduler.Advance(TimeSpan.FromSeconds(1));

        Assert.DoesNotContain(_sink.Take(), change => change.Kind == InputEventKind.Key);
    }

    // Half of a name or a password is worse than none, so the whole text is refused, and the sentence
    // names no character of it.
    [Fact]
    public void ATextWithACharacterWithoutAKeyIsRefusedAsAWhole()
    {
        Open();
        _changes = 0;

        _keyboard.Paste("Ren" + (char)0xe9);
        Assert.Empty(_sink.Take());
        Assert.Equal(GameKeyboard.UnknownCharacter, _keyboard.Notice);
        Assert.Equal(1, _changes);

        // The next text that is taken ends the notice.
        _keyboard.Paste("e");
        Assert.Empty(_keyboard.Notice);
        Assert.Equal(2, _changes);
        Assert.Single(_sink.Take());

        _keyboard.Paste(string.Empty);
        Assert.Equal(GameKeyboard.NothingToPaste, _keyboard.Notice);
    }

    [Fact]
    public void ALongTextIsRefusedAndTheLongestOneIsTyped()
    {
        Open();
        _keyboard.Paste(new string('a', KeySender.MaxWaiting + 1));
        Assert.Equal(GameKeyboard.TooMuchText, _keyboard.Notice);
        Assert.Empty(_sink.Take());

        _keyboard.Paste(new string('a', KeySender.MaxWaiting));
        Assert.Empty(_keyboard.Notice);

        // One is down, so one more still waits, and the next tap has no room.
        _keyboard.Began(1, Key(B));
        _keyboard.Ended(1);
        _keyboard.Began(2, Key(C));
        _keyboard.Ended(2);
        Assert.Equal(GameKeyboard.TooMuchText, _keyboard.Notice);
        _scheduler.Advance((KeySender.MaxWaiting + 1) * (KeySender.Hold + KeySender.Gap));
        Assert.Equal(2 * (KeySender.MaxWaiting + 1), _sink.Take().Length);

        _keyboard.Paste(new string((char)0x4e2d, 1));
        _keyboard.Close();
        Assert.Empty(_keyboard.Notice);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void WhateverTheFingersDoNothingStaysDown(int seed)
    {
        var random = new Random(seed);
        var keys = new[] { Key(A), Key(B), Key(Shift), Key(Control), Key(Caps), Combination("Ctrl+C") };
        var held = new HashSet<uint>();
        Open();
        for (var step = 0; step < 2000; step++)
        {
            var finger = random.Next(4);
            switch (random.Next(9))
            {
                case 0 or 1 or 2:
                    _keyboard.Began(finger, keys[random.Next(keys.Length)]);
                    break;
                case 3 or 4:
                    _keyboard.Ended(finger);
                    break;
                case 5:
                    _keyboard.Cancelled(finger);
                    break;
                case 6:
                    if (random.Next(10) == 0)
                    {
                        _keyboard.Paste("aB");
                    }
                    else
                    {
                        _keyboard.LetGoOfFingers();
                    }

                    break;
                default:
                    _scheduler.Advance(TimeSpan.FromMilliseconds(random.Next(200)));
                    break;
            }
        }

        _keyboard.Close();
        _scheduler.Advance(TimeSpan.FromSeconds(30));
        foreach (var change in _sink.Take().Where(change => change.Kind == InputEventKind.Key))
        {
            // Never down twice, and never up without having been down.
            Assert.True(change.State == 1 ? held.Add(change.Code) : held.Remove(change.Code));
        }

        Assert.Empty(held);
        Assert.Equal(0, _scheduler.Pending);
    }

    private static InputEvent Down(int usage) => InputEvent.Key(usage, true);

    private static InputEvent Up(int usage) => InputEvent.Key(usage, false);

    private static BoardKey Key(int usage) =>
        KeyboardLayout.KeysOf(KeyboardPage.Main).Single(key => key.Usages[0] == usage);

    private static BoardKey Combination(string word) =>
        KeyboardLayout.KeysOf(KeyboardPage.More).Single(key => key.Word == word);

    private void Open()
    {
        _keyboard.Open();
        _sink.Take();
    }

    private void Tap(int usage)
    {
        _keyboard.Began(100 + usage, Key(usage));
        _keyboard.Ended(100 + usage);
    }

    // A tap with time for its key to come up, and past the time of a second tap.
    private void TapAndWait(int usage)
    {
        Tap(usage);
        _scheduler.Advance(TimeSpan.FromMilliseconds(400));
    }

    private void Lose(string loss)
    {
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
            case "a controller comes":
                _router.Connected(new object());
                break;
            case "a controller goes":
                _router.Disconnected(_controller);
                break;
            default:
                _router.IsActive = false;
                break;
        }
    }
}
