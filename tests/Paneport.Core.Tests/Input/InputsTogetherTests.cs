// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Controls;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

/// <summary>
/// Controllers, the app's keyboard, a hardware keyboard and the controls together: none takes a key from another, and
/// nothing stays down or goes on (docs/design/control-presets.md section 9, C-0008 section 7).
/// </summary>
public sealed class InputsTogetherTests
{
    private const int A = 0x04;
    private const int W = 0x1a;
    private const int Shift = 0xe1;
    private const int Runs = 3000;

    private readonly FakeTimeProvider _time = new();
    private readonly RecordingInputSink _sink = new();
    private readonly ManualScheduler _later;
    private readonly GameInputRouter _router;
    private readonly GameKeyboard _keyboard;

    public InputsTogetherTests()
    {
        _later = new ManualScheduler(_time);
        _router = new GameInputRouter(_sink, _time, _later.Schedule) { IsActive = true };
        _keyboard = new GameKeyboard(_router, _time, _later.Schedule);
    }

    private static readonly ControlPreset s_mouse = TestPresets.With(
        TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move)),
        TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd)),
        TestPresets.Control(ControlFace.DPad, ControlAction.Mouse(MousePart.Move)));

    // The mouse went on by itself, because the keyboard's close took the stick from what moves it.
    [Theory]
    [InlineData("stick")]
    [InlineData("d-pad")]
    public void TheMouseRestsOnceTheControllerDoesAlsoWhereTheKeyboardClosedInBetween(string part)
    {
        var one = new object();
        _router.ControllerPreset = s_mouse;
        _router.Connected(one);
        _keyboard.Open();
        _router.Update(one, part == "stick" ? new PadState(RightX: 32767) : new PadState(PadButtons.DPadRight));
        _later.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Contains(_sink.Take(), change => change.Kind == InputEventKind.MouseMove);

        _keyboard.Close();
        _router.Update(one, PadState.Neutral);
        _sink.Take();
        _later.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(0, _sink.Take().Count(change => change.Kind == InputEventKind.MouseMove));
        Assert.Equal(0, _later.Pending);
    }

    [Theory]
    [InlineData("connects")]
    [InlineData("goes")]
    public void AnotherControllerThatComesOrGoesLetsGoOfALockedShift(string what)
    {
        object one = new(), two = new();
        _router.Connected(one);
        if (what == "goes")
        {
            _router.Connected(two);
        }

        _keyboard.Open();
        Lock();
        _sink.Take();

        if (what == "goes")
        {
            _router.Disconnected(two);
        }
        else
        {
            _router.Connected(two);
        }

        Assert.Contains(_sink.Take(), change => change.Kind == InputEventKind.Key && change.Code == Shift && change.State == 0);
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
    }

    // What the player presses while a text is typed stays as it is.
    [Fact]
    public void ATypedKeyDoesNotTakeTheShiftOfAHardwareKeyboard()
    {
        _keyboard.Open();
        _keyboard.Paste("Ab");
        _router.Key(Shift, true);
        _sink.Take();

        _later.Advance(TimeSpan.FromSeconds(1));

        Assert.DoesNotContain(_sink.Take(), change => change.Code == Shift && change.State == 0);
    }

    [Fact]
    public void TheKeyboardSaysThatItsKeysAreUpWhenAControllerConnects()
    {
        using var touches = new ControlTouches(_router, ControlPlay.On(s_mouse), _time, _later.Schedule);
        _keyboard.Open();
        Lock();
        _keyboard.Began(5, Key(A));
        var told = 0;
        _keyboard.KeysChanged += (_, _) => told++;

        _router.Connected(new object());

        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(Shift)));
        Assert.Equal(BoardKeyState.Up, _keyboard.StateOf(Key(A)));
        Assert.True(told > 0);
    }

    // It begins with everything up, because a key that is down already is not pressed again.
    [Theory]
    [InlineData("a stick")]
    [InlineData("a key")]
    [InlineData("Shift")]
    public void APastedTextComesWholeWhateverIsHeldAsItBegins(string holder)
    {
        var one = new object();
        _router.ControllerPreset = s_mouse;
        _router.Connected(one);
        _keyboard.Open();
        if (holder == "a stick")
        {
            _router.Update(one, new PadState(LeftY: 32767));
        }
        else
        {
            _router.Key(holder == "Shift" ? Shift : W, true);
        }

        _sink.Take();
        _keyboard.Paste("wwa");
        _later.Advance(TimeSpan.FromSeconds(1));

        var keys = _sink.Take().Where(change => change.Kind == InputEventKind.Key).ToList();
        Assert.Equal((holder == "Shift" ? Shift : W, 0), ((int)keys[0].Code, (int)keys[0].State));
        Assert.Equal([W, W, A], keys.Where(change => change.State == 1).Select(change => (int)change.Code));
    }

    // Everything at once. After every hand is off and the keyboard closed, nothing may be down or go on.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhateverAllInputsDoTogetherLeavesNothingDown(bool closesTheKeyboardLast)
    {
        List<string> faults = [];
        for (var seed = 0; seed < Runs; seed++)
        {
            var fault = Run(seed, closesTheKeyboardLast);
            if (fault.Length > 0)
            {
                faults.Add($"{seed}: {fault}");
            }
        }

        Assert.True(faults.Count == 0, $"{faults.Count} faults\n" + string.Join('\n', faults.Take(12)));
    }

    private static string Run(int seed, bool closesTheKeyboardLast)
    {
        var random = new Random(seed);
        var q = ControlAction.Key(0x14);
        var w = ControlAction.Key(W);
        var presets = new[] { made("One"), made("Two") };
        ControlPreset made(string name) => TestPresets.With(
            TestPresets.Control(ControlFace.A, w, -400),
            TestPresets.Control(ControlFace.B, ControlAction.Macro(0), -330),
            TestPresets.Control(ControlFace.X, ControlAction.Macro(1), -260),
            TestPresets.Control(ControlFace.Y, ControlAction.Mouse(MousePart.Left), -190) with { Press = PressMode.Repeat },
            TestPresets.Control(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd), -60) with
            {
                EdgeAction = ControlAction.Key(Shift),
            },
            TestPresets.Control(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move), 120),
            TestPresets.Control(ControlFace.DPad, ControlAction.Mouse(MousePart.Move), 260)) with
        {
            Name = name,
            Macros =
            [
                new("One", MacroPlay.WhileHeld, [MacroStep.Tap(w), MacroStep.Down(q), MacroStep.Wait(70), MacroStep.Tap(w)]),
                new("Two", MacroPlay.Once, [MacroStep.Down(w), MacroStep.Wait(200), MacroStep.Tap(ControlAction.Key(A))]),
            ],
        };
        using var play = new ControlPlay(presets[0]);
        var keyboard = new GameKeyboard(play.Router, TimeOf(play), play.Later.Schedule);
        var router = play.Router;
        router.ControllerPreset = presets[0];
        object[] pads = [new(), new()];
        var connected = new bool[2];
        int[] usages = [W, 0x14, A, Shift, 0x59];
        HashSet<int> hardware = [];
        void close()
        {
            hardware.Clear();
            keyboard.Close();
        }

        for (var step = 0; step < 60; step++)
        {
            var n = random.Next(8);
            switch (random.Next(16))
            {
                case 0 or 1:
                    var from = play.Touches.Places.All[n % 7];
                    play.Touches.Began(n, from.X + random.Next(-20, 20), from.Y);
                    break;
                case 2:
                    var to = play.Touches.Places.All[n % 7];
                    play.Touches.Moved(n, to.X + random.Next(-60, 60), to.Y + random.Next(-60, 60));
                    break;
                case 3:
                    play.Touches.Ended(n);
                    break;
                case 4:
                    var goesDown = random.Next(2) == 0;
                    router.Key(usages[n % 5], goesDown);
                    if (!router.IsBlocked && goesDown)
                    {
                        hardware.Add(usages[n % 5]);
                    }
                    else
                    {
                        hardware.Remove(usages[n % 5]);
                    }

                    break;
                case 5:
                    if (!keyboard.IsOpen)
                    {
                        hardware.Clear();
                    }

                    keyboard.Open();
                    break;
                case 6 when random.Next(2) == 0:
                    close();
                    break;
                case 7 or 8:
                    keyboard.Began(100 + (n % 3), Key(usages[random.Next(4)]));
                    break;
                case 9:
                    keyboard.Ended(100 + (n % 3));
                    break;
                case 10 when random.Next(3) == 0 && keyboard.IsOpen:
                    hardware.Clear();
                    keyboard.Paste("wWa");
                    break;
                case 11:
                    var at = n % 2;
                    connected[at] = !connected[at];
                    if (connected[at])
                    {
                        router.Connected(pads[at]);
                    }
                    else
                    {
                        router.Disconnected(pads[at]);
                    }

                    break;
                case 12 or 13:
                    router.Update(pads[n % 2], new PadState(
                        (PadButtons)random.Next(0x10000),
                        LeftX: (short)random.Next(-32768, 32768), LeftY: (short)random.Next(-32768, 32768),
                        RightX: random.Next(2) == 0 ? (short)0 : (short)random.Next(-32768, 32768)));
                    break;
                case 14 when random.Next(3) == 0:
                    router.IsBlocked = !router.IsBlocked;
                    hardware.Clear();
                    break;
                case 15 when random.Next(3) == 0:
                    router.ControllerPreset = presets[n % 2];
                    play.Touches.Show(ControlPlay.On(presets[n % 2]));
                    break;
            }

            play.After(random.Next(0, 90));
            if (hardware.FirstOrDefault(usage => !play.Down.Contains($"key {usage:x2}")) is var lost && lost != 0)
            {
                return $"step {step} took {lost:x2} from the hardware keyboard";
            }
        }

        // The hands come off.
        router.IsBlocked = false;
        if (!closesTheKeyboardLast)
        {
            close();
        }

        for (var id = 0; id < 8; id++)
        {
            play.Touches.Ended(id);
            keyboard.Ended(100 + id);
        }

        foreach (var pad in pads)
        {
            router.Update(pad, PadState.Neutral);
        }

        foreach (var usage in usages)
        {
            router.Key(usage, false);
        }

        if (closesTheKeyboardLast)
        {
            close();
        }

        play.After(3000);
        play.Take();
        play.After(3000);
        var goesOn = play.Take();
        return play.Down.Count == 0 && goesOn.Length == 0 && play.Later.Pending == 0
            ? string.Empty
            : $"down [{string.Join(',', play.Down)}], goes on {goesOn.Length} ({goesOn.FirstOrDefault()}), timers {play.Later.Pending}";
    }

    private static TimeProvider TimeOf(ControlPlay play) => (TimeProvider)typeof(ControlPlay)
        .GetField("_time", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(play)!;

    private void Lock()
    {
        for (var tap = 0; tap < 2; tap++)
        {
            _keyboard.Began(1, Key(Shift));
            _later.Advance(TimeSpan.FromMilliseconds(60));
            _keyboard.Ended(1);
            _later.Advance(TimeSpan.FromMilliseconds(60));
        }

        Assert.Equal(BoardKeyState.Locked, _keyboard.StateOf(Key(Shift)));
    }

    private static BoardKey Key(int usage, KeyboardPage page = KeyboardPage.Main) =>
        KeyboardLayout.KeysToChoose(page).First(key => key.Usages[0] == usage);
}
