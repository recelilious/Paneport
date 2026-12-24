// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest.NativePages;
using UIKit;

namespace Paneport.IOS;

// The device test flavor's part of the scene delegate: the native pages in place of the shell, for the pictures.
internal sealed partial class SceneDelegate
{
    static partial void ShowInstead(ref UIViewController? controller) => controller = NativePageShow.Create();
}
