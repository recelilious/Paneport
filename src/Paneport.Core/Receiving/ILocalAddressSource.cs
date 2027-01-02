// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

/// <summary>Knows at which address a computer in the same network reaches the phone.</summary>
public interface ILocalAddressSource
{
    /// <summary>
    /// Gets the address now: that of the Wi-Fi, else that of the phone's own hotspot, else null. It is asked once a
    /// second on the UI thread, so it only gives what was found out before.
    /// </summary>
    LocalAddress? Current { get; }
}
