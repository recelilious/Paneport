// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.NativePage;

// Nothing to do at launch: Info.plist names the scene delegate, which builds the page.
[Register("PaneportNativePageAppDelegate")]
internal sealed class AppDelegate : UIApplicationDelegate
{
}
