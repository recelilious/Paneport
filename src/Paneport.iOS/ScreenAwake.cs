// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using UIKit;

namespace Paneport.IOS;

// The app's one use of UIKit's idle timer switch, which holds for the whole process. A running game
// (RootViewController) and a copy of a game's files (CopyHold) each take a hold of their own, so that
// neither ends the other's. The gate pages of the device test flavor set the switch themselves.
internal static class ScreenAwake
{
    public static KeepAwake Shared { get; } =
        new(new AvaloniaUiDispatcher(), on => UIApplication.SharedApplication.IdleTimerDisabled = on);
}
