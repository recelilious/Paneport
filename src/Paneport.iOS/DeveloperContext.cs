// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Prefixes;

namespace Paneport.IOS;

// What the composition root gives the device test flavor's developer menu: the app's services, the
// app's lifecycle, the downloads folder of C-0004 section 4, below which the Steam gate's test
// downloads go, the folder Library/Caches/Paneport, where the Signal gate page keeps its record and
// DXMT its shader cache, and the shared prefix with the launch's run of its installer, which the
// console awaits before it starts a session, and the game input stack, which the Input page turns on.
internal sealed record DeveloperContext(
    AppServices Services,
    AppLifecycle Lifecycle,
    string DownloadsFolder,
    string CachesFolder,
    string PrefixFolder,
    Task<PrefixInstallResult> PrefixInstall,
    GameAudioSession Audio,
    DeviceGameInput Input);
