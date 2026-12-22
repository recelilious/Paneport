// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Interop;

namespace Paneport.IOS;

// The Dock host's token channel over pp_steam_set_token (docs/design/native-host.md section 7.3). The
// token never reaches the log: a failure is logged with its type alone. Any thread. Not yet verified on
// device.
internal sealed class HostDockTokenChannel(ILog log) : IDockTokenChannel
{
    // The Steam group is in interface 1.21 (paneport/steam.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 21);

    public bool SetToken(ReadOnlyMemory<byte> token)
    {
        HostExports.Call(s_addedIn, () => HostSteam.SetToken(token.Span));
        return true;
    }

    public void Clear()
    {
        try
        {
            HostExports.Call(s_addedIn, HostSteam.ClearToken);
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, nameof(HostDockTokenChannel), $"Clearing the Dock host's token failed with {exception.GetType().Name}.");
        }
    }
}
