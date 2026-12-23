// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.IOS;

// The app's entries into the foreground and the background, which the scene delegate reports; the
// first foreground entry comes at launch, when the scene connects. The JIT flow has the host read the
// debugger flags at each foreground entry (ios-app-head.md section 2). The Steam library hears both
// entries, and the Steam service logs on again at a return, because iOS may have closed the socket of
// the suspended app (steam-service.md section 4). The scene's loss and gain of focus are reported too:
// the input layer lets go of what is held when the scene deactivates, and asks for the pointer lock
// again when it activates (input.md section 7). The session's record notes the trips out of the app
// (session-flow.md section 8). On the way to the background iOS reports
// Deactivated before EnteredBackground, and at a return EnteredForeground before Activated. Raised on
// the main thread.
internal sealed class AppLifecycle
{
    public event EventHandler? EnteredForeground;

    public event EventHandler? EnteredBackground;

    // The scene is about to stop being active: a call, the app switcher, a system sheet, the background.
    public event EventHandler? Deactivated;

    // The scene is active, also once at launch.
    public event EventHandler? Activated;

    public void NotifyEnteredForeground() => EnteredForeground?.Invoke(this, EventArgs.Empty);

    public void NotifyEnteredBackground() => EnteredBackground?.Invoke(this, EventArgs.Empty);

    public void NotifyDeactivated() => Deactivated?.Invoke(this, EventArgs.Empty);

    public void NotifyActivated() => Activated?.Invoke(this, EventArgs.Empty);
}
