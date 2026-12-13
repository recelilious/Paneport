// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.IOS;

// The app's entry into the foreground, which the scene delegate reports, the first one at launch
// too. The JIT flow has the host read the debugger flags then (ios-app-head.md section 2). The Steam
// service logs on again, because iOS may have closed the socket of the suspended app
// (steam-service.md section 4). The scene's loss and gain of focus are reported too: the input layer
// lets go of what is held when the scene deactivates, and asks for the pointer lock again when it
// activates (input.md section 7). Raised on the main thread.
internal sealed class AppLifecycle
{
    public event EventHandler? EnteredForeground;

    // The scene is about to stop being active: a call, the app switcher, a system sheet, the background.
    public event EventHandler? Deactivated;

    // The scene is active, also once at launch.
    public event EventHandler? Activated;

    public void NotifyEnteredForeground() => EnteredForeground?.Invoke(this, EventArgs.Empty);

    public void NotifyDeactivated() => Deactivated?.Invoke(this, EventArgs.Empty);

    public void NotifyActivated() => Activated?.Invoke(this, EventArgs.Empty);
}
