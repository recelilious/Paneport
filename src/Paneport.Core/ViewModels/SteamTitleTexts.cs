// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

// Words of the Steam pages that more than one page uses.
internal static class SteamTitleTexts
{
    // Why the library did not take a request: both numbers when there is not enough space.
    public static string Refusal(InstallAnswer answer) =>
        answer is { SpaceNeeded: { } needed, SpaceFree: { } free }
            ? $"Needs {LibraryText.Size(needed)} free, with 2 GB to spare for the game. Free now: {LibraryText.Size(free)}."
            : answer.Message ?? "The request was not accepted.";
}
