// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.Steam;

namespace Paneport.IOS;

// What the composition root gives the device test flavor's developer menu: the app's services, the
// app's lifecycle, the downloads folder of C-0004 section 4, below which the Steam gate's test
// downloads go, the folder Library/Caches/Paneport, where the Signal gate page keeps its record and
// DXMT its shader cache, and the shared prefix with the launch's run of its installer, which the
// console awaits before it starts a session, and the game input stack, which the Input page turns
// on. ContainerRoot, Prefixes and Tokens are for the first try of the Dock host, which has prefixes
// of its own, and whose first two rounds start only in a run of the app that never had a token.
// Steam is the app's one Steam service, or null when its creation failed; the Steam gate page uses
// it, so that no second client logs in with the same account. ResumedAtStart is how that service's
// resume of the saved sign-in at the launch ended, with its time, which the page shows; it is null
// when Steam is.
internal sealed record DeveloperContext(
    AppServices Services,
    AppLifecycle Lifecycle,
    string DownloadsFolder,
    string CachesFolder,
    string PrefixFolder,
    Task<PrefixInstallResult> PrefixInstall,
    GameAudioSession Audio,
    DeviceGameInput Input,
    string ContainerRoot,
    IPrefixInstaller Prefixes,
    SecureTokenStore Tokens,
    SteamServices? Steam = null,
    Task<SignInResult?>? ResumedAtStart = null);
