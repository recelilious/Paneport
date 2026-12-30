// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.Input;

/// <summary>
/// The app's own keyboard over a game (docs/design/input.md section 7.1): the keys that fingers press on it, and texts
/// that are pasted, as presses of a US keyboard. A pasted text may be a password, so nothing here is logged, and no
/// notice repeats what was typed. Used from the main thread only.
/// </summary>
public sealed class GameKeyboard
{
    // A modifier that is up again within the first of these, with no other key meanwhile, was tapped. A second tap that
    // begins within the second one of the first one's begin locks it.
    private static readonly TimeSpan s_tap = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan s_doubleTap = TimeSpan.FromMilliseconds(350);

    private readonly GameInputRouter _router;
    private readonly TimeProvider _time;
    private readonly ControlOutput _output;
    private readonly KeySender _sender;

    // The key on which each finger that is down began, and whether it holds it itself: not a key that waits behind a
    // text, nor a combination.
    private readonly Dictionary<long, (BoardKey Key, bool Holds)> _fingers = [];

    // The Shift, Ctrl, Alt and Windows keys that are down, by their usages.
    private readonly Dictionary<int, Modifier> _modifiers = [];

    // The output's count of the times that everything was let go, when what is noted above was pressed.
    private int _round;

    /// <summary>Creates the keyboard, closed.</summary>
    /// <param name="router">The input that goes to the game.</param>
    /// <param name="time">The clock of the taps.</param>
    /// <param name="runLater">Runs an action on the UI thread after a delay; disposing what it returns cancels it.</param>
    public GameKeyboard(GameInputRouter router, TimeProvider time, Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(runLater);
        _router = router;
        _time = time;
        RunLater = runLater;
        _output = router.OutputFor(time, runLater);
        _sender = new KeySender(router.TypeKey, runLater);
        _router.Released += OnReleased;
    }

    /// <summary>Raised after <see cref="IsOpen"/> or <see cref="Notice"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised after what <see cref="StateOf"/> says may have changed.</summary>
    public event EventHandler? KeysChanged;

    /// <summary>What the player reads after a character that a US keyboard has on no key.</summary>
    public static string UnknownCharacter => LaunchTexts.UnknownCharacter;

    /// <summary>What the player reads after more text than waits at a time.</summary>
    public static string TooMuchText => LaunchTexts.TooMuchText;

    /// <summary>What the player reads after pasting where there is no text.</summary>
    public static string NothingToPaste => LaunchTexts.NothingToPaste;

    /// <summary>Gets whether the keyboard is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Gets why the last text was refused, until one is taken or the keyboard closes, or an empty text.</summary>
    public string Notice { get; private set; } = string.Empty;

    // For what shows the keyboard and needs a timer of its own.
    internal Func<TimeSpan, Action, IDisposable> RunLater { get; }

    /// <summary>Lets go of everything that the game holds and opens the keyboard, while a game has the input.</summary>
    public void Open()
    {
        if (IsOpen || !_router.IsActive || _router.IsBlocked)
        {
            return;
        }

        IsOpen = true;
        _router.IsTyping = true;
        _round = _output.Round;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the keyboard, lets go of its keys and forgets what was not typed yet.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Notice = string.Empty;
        LetGoOfAll();
        _sender.Drop();
        _router.IsTyping = false;
        Changed?.Invoke(this, EventArgs.Empty);
        KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes a finger that came down on a key. An ordinary key is down for as long as the finger is on it. A Shift,
    /// Ctrl, Alt or Windows key that is tapped stays down for the next key, and tapped twice it stays locked. A
    /// combination is typed as one.
    /// </summary>
    /// <param name="finger">The finger, for as long as it is down.</param>
    /// <param name="key">The key.</param>
    public void Began(long finger, BoardKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!IsOpen || _router.IsBlocked || key.Usages.Count == 0)
        {
            return;
        }

        Follow();
        if (_fingers.ContainsKey(finger))
        {
            return;
        }

        if (key.IsCombination)
        {
            Combine(finger, key);
        }
        else if (!_sender.IsBusy)
        {
            if (key.IsModifier)
            {
                BeginModifier(finger, key);
            }
            else
            {
                BeginKey(finger, key);
            }
        }
        else if (!key.IsModifier)
        {
            // It waits behind what is still being typed.
            _fingers.Add(finger, (key, false));
            Send([new UsKey(key.Usages[0])]);
        }

        KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes a finger that was lifted.</summary>
    /// <param name="finger">The finger.</param>
    public void Ended(long finger) => Lift(finger, isCancelled: false);

    /// <summary>Takes a finger that iOS took back, which taps nothing.</summary>
    /// <param name="finger">The finger.</param>
    public void Cancelled(long finger) => Lift(finger, isCancelled: true);

    /// <summary>
    /// Lets go of what fingers hold, as when the page of the keys turns. What stays down without a finger stays.
    /// </summary>
    public void LetGoOfFingers()
    {
        foreach (var finger in _fingers.Keys.ToList())
        {
            Lift(finger, isCancelled: true);
        }
    }

    /// <summary>Says whether a key is down.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Its state.</returns>
    public BoardKeyState StateOf(BoardKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!IsOpen || _round != _output.Round)
        {
            return BoardKeyState.Up;
        }

        if (key.IsModifier)
        {
            return !_modifiers.TryGetValue(key.Usages[0], out var modifier) ? BoardKeyState.Up
                : modifier.IsLocked ? BoardKeyState.Locked
                : BoardKeyState.Down;
        }

        return _fingers.Values.Any(finger => finger.Key == key) ? BoardKeyState.Down : BoardKeyState.Up;
    }

    /// <summary>
    /// Types a text, all of it or nothing, because half of a name or a password is worse than none. What the keyboard
    /// holds is let go of first. While the menu is open, the text goes nowhere.
    /// </summary>
    /// <param name="text">The text.</param>
    public void Paste(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsOpen || _router.IsBlocked)
        {
            return;
        }

        if (text.Length == 0)
        {
            Show(NothingToPaste);
            return;
        }

        var keys = new List<UsKey>();
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n' && index > 0 && text[index - 1] == '\r')
            {
                // One line end, one Return.
                continue;
            }

            if (!UsKeyboard.TryFind(text[index], out var key))
            {
                Show(UnknownCharacter);
                return;
            }

            // With CapsLock on, Windows makes capitals of what comes without Shift.
            if (_router.IsCapsLockOn && char.IsAsciiLetter(text[index]))
            {
                key = key with { Modifiers = key.Modifiers ^ KeyModifiers.Shift };
            }

            keys.Add(key);
        }

        Follow();
        LetGoOfAll();
        _router.LetGoOfKeys();
        Send(keys);
        KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private static ControlAction ActionOf(BoardKey key) => ControlAction.Key(key.Usages[0]);

    private static KeyModifiers ModifierOf(int usage) => usage switch
    {
        0xe0 or 0xe4 => KeyModifiers.Control,
        0xe1 or 0xe5 => KeyModifiers.Shift,
        0xe2 or 0xe6 => KeyModifiers.Alt,
        _ => KeyModifiers.Windows,
    };

    private void Send(IReadOnlyCollection<UsKey> keys) => Show(_sender.TrySend(keys) ? string.Empty : TooMuchText);

    private void Show(string notice)
    {
        if (notice != Notice)
        {
            Notice = notice;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Lets go of everything, latched and locked keys too, and types the combination as one.
    private void Combine(long finger, BoardKey key)
    {
        LetGoOfAll();
        _router.LetGoOfKeys();
        _fingers.Add(finger, (key, false));
        var modifiers = key.Usages.SkipLast(1).Aggregate(KeyModifiers.None, (held, usage) => held | ModifierOf(usage));
        Send([new UsKey(key.Usages[^1], modifiers)]);
    }

    private void BeginKey(long finger, BoardKey key)
    {
        NoteAnotherKey(null);
        foreach (var modifier in _modifiers.Values)
        {
            if (modifier.IsLatched && modifier.Finger is null)
            {
                (modifier.IsLatched, modifier.SpentOn) = (false, finger);
            }
        }

        _fingers.Add(finger, (key, true));
        Show(string.Empty);
        _output.Press(ActionOf(key));
    }

    private void BeginModifier(long finger, BoardKey key)
    {
        var usage = key.Usages[0];
        _modifiers.TryGetValue(usage, out var modifier);
        if (modifier?.Finger is not null)
        {
            return;
        }

        NoteAnotherKey(modifier);
        var isNew = modifier is null;
        if (modifier is null)
        {
            _modifiers.Add(usage, modifier = new Modifier());
        }

        // A finger is back on one that was about to go up.
        modifier.Timer?.Dispose();
        (modifier.Timer, modifier.SpentOn) = (null, null);
        (modifier.Finger, modifier.BeganAt, modifier.IsUsed) = (finger, _time.GetTimestamp(), false);
        _fingers.Add(finger, (key, true));
        if (isNew)
        {
            _output.Press(ActionOf(key));
        }
    }

    // Another key goes down: a modifier under a finger is held as on a real keyboard from now on, and one that the key
    // before this one got goes up first.
    private void NoteAnotherKey(Modifier? itself)
    {
        foreach (var (usage, modifier) in _modifiers.ToList())
        {
            if (modifier == itself)
            {
                continue;
            }

            if (modifier.Finger is not null)
            {
                modifier.IsUsed = true;
            }
            else if (modifier.SpentOn is not null)
            {
                LetGo(usage);
                _output.Hurry(ControlAction.Key(usage));
            }
        }
    }

    private void Lift(long finger, bool isCancelled)
    {
        Follow();
        if (!_fingers.Remove(finger, out var down))
        {
            return;
        }

        if (down.Holds && down.Key.IsModifier)
        {
            var usage = down.Key.Usages[0];
            if (_modifiers.TryGetValue(usage, out var modifier) && modifier.Finger == finger)
            {
                LiftModifier(usage, modifier, isCancelled);
            }
        }
        else if (down.Holds)
        {
            LiftKey(finger, ActionOf(down.Key));
        }

        KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private void LiftKey(long finger, ControlAction action)
    {
        _output.Release(action);

        // What this key got goes up with it, and so not before it has been down long enough.
        var wait = _output.TimeLeft(action);
        foreach (var (usage, modifier) in _modifiers.ToList())
        {
            if (modifier.SpentOn != finger)
            {
                continue;
            }

            if (wait <= TimeSpan.Zero)
            {
                LetGo(usage);
            }
            else
            {
                modifier.Timer = RunLater(wait, () =>
                {
                    Follow();
                    LetGo(usage);
                    KeysChanged?.Invoke(this, EventArgs.Empty);
                });
            }
        }
    }

    private void LiftModifier(int usage, Modifier modifier, bool isCancelled)
    {
        modifier.Finger = null;

        // A finger that iOS took back changes nothing of what stayed down without it.
        if (isCancelled && (modifier.IsLocked || (modifier.IsLatched && !modifier.IsUsed)))
        {
            return;
        }

        var isTap = !isCancelled && !modifier.IsUsed && _time.GetElapsedTime(modifier.BeganAt) <= s_tap;
        if (modifier.IsLocked)
        {
            LetGo(usage);
        }
        else if (modifier.IsLatched)
        {
            if (isTap && _time.GetElapsedTime(modifier.TappedAt, modifier.BeganAt) <= s_doubleTap)
            {
                (modifier.IsLatched, modifier.IsLocked) = (false, true);
            }
            else
            {
                LetGo(usage);
            }
        }
        else if (isTap)
        {
            (modifier.IsLatched, modifier.TappedAt) = (true, modifier.BeganAt);
        }
        else
        {
            LetGo(usage);
        }
    }

    private void LetGo(int usage)
    {
        if (_modifiers.Remove(usage, out var modifier))
        {
            modifier.Timer?.Dispose();
            _output.Release(ControlAction.Key(usage));
        }
    }

    // Everything that the keyboard holds goes up at once, because what is typed next must not get it.
    private void LetGoOfAll()
    {
        Follow();
        foreach (var (key, holds) in _fingers.Values)
        {
            if (holds && !key.IsModifier)
            {
                _output.Release(ActionOf(key));
                _output.Hurry(ActionOf(key));
            }
        }

        foreach (var usage in _modifiers.Keys.ToList())
        {
            LetGo(usage);
            _output.Hurry(ControlAction.Key(usage));
        }

        _fingers.Clear();
    }

    // Where everything was let go of by another, there is nothing left to let go of here.
    private void Follow()
    {
        if (_round != _output.Round)
        {
            Forget();
            KeysChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Forget()
    {
        foreach (var modifier in _modifiers.Values)
        {
            modifier.Timer?.Dispose();
        }

        _modifiers.Clear();
        _fingers.Clear();
        _round = _output.Round;
    }

    // The menu opened, the app left the foreground, a controller came or went, or the game's screen closes.
    private void OnReleased(object? sender, EventArgs e)
    {
        Forget();
        _sender.Drop();
        if (!_router.IsActive)
        {
            Close();
        }

        KeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Modifier
    {
        public long? Finger { get; set; }

        // When the finger came down, and when the tap began that latched it.
        public long BeganAt { get; set; }

        public long TappedAt { get; set; }

        // Whether another key went down while the finger was on it.
        public bool IsUsed { get; set; }

        public bool IsLatched { get; set; }

        public bool IsLocked { get; set; }

        // The finger of the key that got it from a tap, with which it goes up.
        public long? SpentOn { get; set; }

        public IDisposable? Timer { get; set; }
    }
}
