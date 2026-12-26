// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;

namespace Paneport.IOS;

// Where the app is, from what the scene reports (AppLifecycle), for the sheet that waits until the player is back
// from the helper app (native-pages.md section 20). Main thread.
internal sealed class DevicePresence : IAppPresence
{
    public DevicePresence(AppLifecycle lifecycle)
    {
        lifecycle.Deactivated += (_, _) => Become(AppPresence.Inactive);
        lifecycle.EnteredBackground += (_, _) => Become(AppPresence.Background);
        lifecycle.Activated += (_, _) => Become(AppPresence.Active);
    }

    public event EventHandler? Changed;

    // The scene becomes active for the first time once the app has started.
    public AppPresence Current { get; private set; } = AppPresence.Inactive;

    private void Become(AppPresence presence)
    {
        if (presence != Current)
        {
            Current = presence;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
