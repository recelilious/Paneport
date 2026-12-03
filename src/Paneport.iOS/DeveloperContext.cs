// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Prefixes;

namespace Paneport.IOS;

// What the composition root gives the device test flavor's developer menu: the app's services, the
// app's lifecycle, the downloads folder of C-0004 section 4, below which the Steam gate's test
// downloads go, the shared prefix with the launch's run of its installer, which the console awaits
// before it starts a session, and the folder of the session's shader cache, which DXMT creates.
internal sealed record DeveloperContext(
    AppServices Services,
    AppLifecycle Lifecycle,
    string DownloadsFolder,
    string PrefixFolder,
    string ShaderCacheFolder,
    Task<PrefixInstallResult> PrefixInstall);
