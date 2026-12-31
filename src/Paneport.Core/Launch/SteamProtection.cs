// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

// What is known of Steam's copy protection of a title, a SteamStub wrapper or CEG. A start without
// Steam is offered and made whatever it is; only what the player reads differs
// (docs/design/start-without-steam.md section 6).
internal enum SteamProtection
{
    None,
    NotRuledOut,
    Found,
}
