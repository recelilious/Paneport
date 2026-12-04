// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Jit;
using UIKit;

namespace Paneport.IOS;

// Opens a URL in another app, as the JIT flow's request to StikDebug needs (C-0006 section 3 step
// 2). It does not ask canOpenURL first, which would need StikDebug's scheme in Info.plist's list
// of queried schemes and would say nothing that the answer of OpenUrl does not. The URL holds the
// re-signed bundle identifier, so nothing here logs it. Main thread only.
internal sealed class UrlOpener : IUrlOpener
{
    public Task<bool> OpenAsync(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var target = NSUrl.FromString(url);
        if (target is null)
        {
            return Task.FromResult(false);
        }

        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        UIApplication.SharedApplication.OpenUrl(target, new UIApplicationOpenUrlOptions(), result.SetResult);
        return result.Task;
    }
}
