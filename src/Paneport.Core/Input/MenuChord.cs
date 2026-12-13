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

    private static readonly TimeSpan s_shortest = TimeSpan.FromMilliseconds(1);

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
    /// Gets how long the buttons that are held now must stay down until the combination counts, at
    /// least one millisecond, and <see cref="Hold"/> when they are not both held.
    /// </summary>
    public TimeSpan Remaining
    {
        get
        {
            if (_since is not { } since)
            {
                return Hold;
            }

            var left = Hold - _time.GetElapsedTime(since);
            return left > s_shortest ? left : s_shortest;
        }
    }

    /// <summary>
    /// Takes the state of the buttons now. Call it on every change and, while both are held, again
    /// once <see cref="Remaining"/> has passed.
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
