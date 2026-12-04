// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;

namespace Paneport.Desktop.Fakes;

// The desktop head has no StikDebug to open, so the system "refuses" every URL. The JIT setup
// screen shows that iOS did not open StikDebug, and nothing leaves the process.
internal sealed class DesktopUrlOpener : IUrlOpener
{
    public Task<bool> OpenAsync(string url) => Task.FromResult(false);
}
