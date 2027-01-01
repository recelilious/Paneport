// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using UIKit;

namespace Paneport.IOS;

// The app's one use of UIKit's idle timer switch, which holds for the whole process. A running game
// (RootViewController), a copy of a game's files (CopyHold), a reading of the Input check page
// (DeviceInputCheck) and, in the device test flavor, a run of the Memory page, a try of the Dock and
// a session of the console (DeveloperMenu) each take a hold of their own, so that none ends
// another's. The gate pages of that flavor set the switch themselves.
internal static class ScreenAwake
{
    public static KeepAwake Shared { get; } =
        new(new AvaloniaUiDispatcher(), on => UIApplication.SharedApplication.IdleTimerDisabled = on);
}
