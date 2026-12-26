// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest.NativePages;
using UIKit;

namespace Paneport.IOS;

// The device test flavor's part of the scene delegate: the pages over invented titles in place of the app's own, for the pictures.
internal sealed partial class SceneDelegate
{
    static partial void ShowInstead(ref UIViewController? controller) => controller = NativePageShow.Create();
}
