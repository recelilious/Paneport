// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The controller combination that opens the in-game menu: the View and Menu buttons held together
/// for half a second (docs/design/session-flow.md section 5). The input layer feeds it the state of
/// the two buttons.
/// </summary>
public sealed class MenuChord
{
    /// <summary>How long both buttons are held.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(500);

    private readonly TimeProvider _time;
    private long? _since;
    private bool _fired;

    /// <summary>Creates the detector.</summary>
    /// <param name="time">The clock.</param>
    public MenuChord(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
    }

    /// <summary>
    /// Takes the state of the buttons now. Call it on every change and, while both are held, again
    /// once <see cref="Hold"/> has passed.
    /// </summary>
    /// <param name="view">Whether the View button is down.</param>
    /// <param name="menu">Whether the Menu button is down.</param>
    /// <returns>True once per hold, when both have been down for long enough.</returns>
    public bool Update(bool view, bool menu)
    {
        if (!view || !menu)
        {
            // Both are released before the combination counts again.
            _since = null;
            _fired &= view || menu;
            return false;
        }

        _since ??= _time.GetTimestamp();
        if (_fired || _time.GetElapsedTime(_since.Value) < Hold)
        {
            return false;
        }

        _fired = true;
        return true;
    }
}
