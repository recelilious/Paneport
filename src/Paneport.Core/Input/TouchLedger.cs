// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Records every touch from its beginning to its end and counts the ones that went wrong
/// (docs/design/game-view-and-overlay.md section 7). A touch whose beginning was not seen is
/// ignored. Used from one thread.
/// </summary>
public sealed class TouchLedger : ITouchObserver
{
    private readonly Dictionary<long, TouchOwner> _open = [];

    /// <summary>Gets the number of touches that began.</summary>
    public long Began { get; private set; }

    /// <summary>Gets the number of touches that ended.</summary>
    public long Ended { get; private set; }

    /// <summary>Gets the number of touches that the system cancelled.</summary>
    public long Cancelled { get; private set; }

    /// <summary>
    /// Gets the number of touches that the overlay received at a point that the pass-through rule
    /// gives to the game view.
    /// </summary>
    public long Swallowed { get; private set; }

    /// <summary>
    /// Gets the number of touches that changed their owner, or that a later UIKit event no longer
    /// lists. Each counts once.
    /// </summary>
    public long Lost { get; private set; }

    /// <summary>Gets the number of touches that began and have not ended, been cancelled or been lost.</summary>
    public int Open => _open.Count;

    /// <inheritdoc/>
    public void OnTouch(in TouchSample sample)
    {
        if (sample.Phase == TouchPhase.Began)
        {
            // A second beginning of an open touch is a reporter's fault and changes nothing.
            if (_open.TryAdd(sample.Id, sample.Owner))
            {
                Began++;
                if (sample.Owner == TouchOwner.Overlay && sample.BelongsToGameView)
                {
                    Swallowed++;
                }
            }

            return;
        }

        if (!_open.TryGetValue(sample.Id, out var owner))
        {
            return;
        }

        if (owner != sample.Owner)
        {
            // Removed, so that the touch counts as lost once and its later phases are ignored.
            _open.Remove(sample.Id);
            Lost++;
            return;
        }

        switch (sample.Phase)
        {
            case TouchPhase.Ended:
                _open.Remove(sample.Id);
                Ended++;
                break;
            case TouchPhase.Cancelled:
                _open.Remove(sample.Id);
                Cancelled++;
                break;
        }
    }

    /// <inheritdoc/>
    public void OnOpenTouches(IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var missing = new List<long>();
        foreach (var id in _open.Keys)
        {
            if (!ids.Contains(id))
            {
                missing.Add(id);
            }
        }

        foreach (var id in missing)
        {
            _open.Remove(id);
            Lost++;
        }
    }

    /// <summary>Sets every counter to 0. Open touches are forgotten, and their later phases are ignored.</summary>
    public void Reset()
    {
        _open.Clear();
        Began = 0;
        Ended = 0;
        Cancelled = 0;
        Swallowed = 0;
        Lost = 0;
    }
}
