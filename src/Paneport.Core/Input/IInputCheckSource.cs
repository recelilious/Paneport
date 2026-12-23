// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// What the Input check page reads (docs/design/input.md section 11): the controllers, the keyboard and
/// the mouse, through the same capture, mapping and router as a game's, with the page as the sink. The
/// source and a game never read the same devices at once: the source takes a reading back by itself
/// before a game's input starts and when the app goes to the background. UI thread, except where a member
/// says otherwise.
/// </summary>
public interface IInputCheckSource
{
    /// <summary>
    /// Raised after <see cref="Access"/> or the connected keyboard or mouse changed. When the access is
    /// no longer <see cref="InputCheckAccess.Free"/>, the reading has already ended.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>Gets whether the page may read now.</summary>
    InputCheckAccess Access { get; }

    /// <summary>Gets whether a keyboard is connected. False without a reading.</summary>
    bool HasKeyboard { get; }

    /// <summary>Gets whether a mouse is connected. False without a reading.</summary>
    bool HasMouse { get; }

    /// <summary>
    /// Asks the system for its devices on another thread, because its first answer can take long. One
    /// question is out at a time, whichever page asked it: until it is answered, each call gives its task.
    /// </summary>
    /// <returns>A task that ends when the system answered.</returns>
    Task PrepareAsync();

    /// <summary>Starts a reading.</summary>
    /// <param name="sink">Gets the events, those of the controllers that are connected already included.</param>
    /// <returns>The reading. Disposing it gives everything back; doing so again does nothing.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Access"/> is not <see cref="InputCheckAccess.Free"/>.</exception>
    IDisposable Start(IInputSink sink);

    /// <summary>Names a controller as the system does.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <returns>The name, or null when the slot is empty or the system gives no name.</returns>
    string? ControllerName(int slot);

    /// <summary>Queues an action to run on the UI thread. Any thread.</summary>
    /// <param name="action">The action.</param>
    void Post(Action action);

    /// <summary>Runs an action once on the UI thread after a delay.</summary>
    /// <param name="delay">The delay.</param>
    /// <param name="action">The action.</param>
    /// <returns>What cancels the action.</returns>
    IDisposable RunLater(TimeSpan delay, Action action);
}
