// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The phone's keyboard over a game (docs/design/input.md section 7.1): it turns the text that the
/// player types into presses of a US keyboard. The text may be a password, so nothing here is
/// logged, and a text that is refused is not repeated. Used from the main thread only.
/// </summary>
public sealed class GameKeyboard
{
    /// <summary>What the player reads after a character that a US keyboard has on no key.</summary>
    public const string UnknownCharacter = "For now you can type only the letters, digits and signs of a US keyboard.";

    /// <summary>What the player reads after more text than waits at a time.</summary>
    public const string TooMuchText = "That was too much text at once. Type it in smaller parts.";

    private readonly GameInputRouter _router;
    private readonly IKeyboardPanel _panel;
    private readonly KeySender _sender;

    /// <summary>Creates the keyboard, closed.</summary>
    /// <param name="router">The input that goes to the game.</param>
    /// <param name="panel">The system's keyboard.</param>
    /// <param name="runLater">Runs an action on the UI thread after a delay; disposing what it returns cancels it.</param>
    public GameKeyboard(GameInputRouter router, IKeyboardPanel panel, Func<TimeSpan, Action, IDisposable> runLater)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(panel);
        _router = router;
        _panel = panel;
        _sender = new KeySender(router.TypeKey, runLater);
        _router.Released += OnReleased;
    }

    /// <summary>Raised after <see cref="IsOpen"/> or <see cref="Notice"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets whether the keyboard is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Gets why the last text was refused, until text is taken or the keyboard closes, or an empty text.</summary>
    public string Notice { get; private set; } = string.Empty;

    /// <summary>Lets go of everything that the game holds and opens the keyboard, while a game has the input.</summary>
    public void Open()
    {
        if (IsOpen || !_router.IsActive || _router.IsBlocked)
        {
            return;
        }

        IsOpen = true;
        _router.IsTyping = true;
        if (!_panel.Show(this))
        {
            Close();
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the keyboard and forgets what was not typed yet.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Notice = string.Empty;
        _sender.Drop();
        _router.IsTyping = false;
        _panel.Hide();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Types a text, all of it or nothing, because half of a name or a password is worse than none.
    /// While the menu is open, the text goes nowhere.
    /// </summary>
    /// <param name="text">The text.</param>
    public void Insert(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsOpen || _router.IsBlocked)
        {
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

            keys.Add(key);
        }

        Send(keys);
    }

    /// <summary>Types Backspace.</summary>
    public void DeleteBackward()
    {
        if (IsOpen && !_router.IsBlocked)
        {
            Send([UsKeyboard.Backspace]);
        }
    }

    private void Send(IReadOnlyCollection<UsKey> keys) => Show(_sender.TrySend(keys) ? string.Empty : TooMuchText);

    private void Show(string notice)
    {
        if (notice != Notice)
        {
            Notice = notice;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // The menu opened, the app left the foreground, or the game's screen closes.
    private void OnReleased(object? sender, EventArgs e)
    {
        _sender.Drop();
        if (!_router.IsActive)
        {
            Close();
        }
    }
}
