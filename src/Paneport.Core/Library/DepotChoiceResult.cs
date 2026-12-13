// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// What the depot choice found: the depots to install in order, or the reason why there are none.
internal sealed record DepotChoiceResult(
    DepotChoiceProblem Problem,
    IReadOnlyList<ChosenDepot> Depots,
    string Language,
    ulong? TotalSize)
{
    /// <summary>Gets whether the app can be installed.</summary>
    public bool CanInstall => Problem == DepotChoiceProblem.None;
}
