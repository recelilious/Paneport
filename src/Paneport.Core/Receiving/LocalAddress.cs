// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;

namespace Paneport.Core.Receiving;

/// <summary>The phone's address in a local network.</summary>
/// <param name="Address">The IPv4 address.</param>
/// <param name="PrefixLength">How many of its bits name the network, such as 24.</param>
public sealed record LocalAddress(IPAddress Address, int PrefixLength);
