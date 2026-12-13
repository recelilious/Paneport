// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Steam.Ports;

// One entry of a PICS product information request: an app or package and its access token, 0 when
// it has none. The token is never logged.
internal readonly record struct ProductRequest(uint Id, ulong AccessToken);
