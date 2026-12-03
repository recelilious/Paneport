// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Listens to the touches that the game view and the overlay report.</summary>
public interface ITouchObserver
{
    /// <summary>Reports one touch.</summary>
    /// <param name="sample">The touch.</param>
    void OnTouch(in TouchSample sample);

    /// <summary>
    /// Lists the touches that the latest UIKit event still contains, in any phase, after the
    /// event's touches were reported.
    /// </summary>
    /// <param name="ids">The numbers of those touches.</param>
    void OnOpenTouches(IReadOnlyCollection<long> ids);
}
