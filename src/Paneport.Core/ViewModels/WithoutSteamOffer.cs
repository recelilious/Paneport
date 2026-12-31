// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

// What the page of a Steam title offers where only the game's Steam files keep it from starting and
// this build cannot start it through Steam's software (docs/design/start-without-steam.md section
// 6). The page only offers and asks: whether the game starts is what its preparation decides.
// IsOn is the player's choice, IsInLibrary whether the account's latest list has the game, and
// CanStart whether the launch flow would take a start now.
internal sealed record WithoutSteamOffer(bool IsOn, bool IsInLibrary, bool CanStart);
