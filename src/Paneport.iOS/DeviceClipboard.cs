// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using UIKit;

namespace Paneport.IOS;

// iOS's clipboard, to which the app only writes. What it takes in comes through iOS's own paste button.
internal sealed class DeviceClipboard : ITextClipboard
{
    public void Copy(string text) => UIPasteboard.General.String = text;
}
