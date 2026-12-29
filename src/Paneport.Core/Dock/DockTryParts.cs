// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;

namespace Paneport.Core.Dock;

/// <summary>What <see cref="DockTry"/> works with.</summary>
public sealed class DockTryParts
{
    /// <summary>Gets the native host, for the session's events and the memory.</summary>
    public required IRuntimeHost Host { get; init; }

    /// <summary>Gets the JIT flow.</summary>
    public required JitFlow Jit { get; init; }

    /// <summary>Gets what makes the prefix of the try.</summary>
    public required IPrefixInstaller Prefixes { get; init; }

    /// <summary>Gets the host's session calls.</summary>
    public required IGameSession Session { get; init; }

    /// <summary>Gets what deletes Valve's cached state after the session.</summary>
    public required IValveClientCacheCleaner ValveCache { get; init; }

    /// <summary>
    /// Gets the token's channel. Rounds 1 and 2 only clear it; the third round's hand-off sets it.
    /// </summary>
    public required IDockTokenChannel Tokens { get; init; }

    /// <summary>
    /// Gets the app's one token store, which knows whether this run ever had a token and holds sign-ins back.
    /// </summary>
    public required SecureTokenStore SignIns { get; init; }

    /// <summary>Gets what unpacks the candidate.</summary>
    public required IDockTryUnpacker Unpacker { get; init; }

    /// <summary>Gets where the packages come from.</summary>
    public required IClientPackageSource PackageSource { get; init; }

    /// <summary>Gets the package files.</summary>
    public required IClientPackageFiles PackageFiles { get; init; }

    /// <summary>Gets the app container's root folder.</summary>
    public required string ContainerRoot { get; init; }

    /// <summary>Gets the app's folder that holds <c>dockhost.exe</c>.</summary>
    public required string HostFolder { get; init; }

    /// <summary>Gets the folder of the shader caches.</summary>
    public required string ShaderCacheRoot { get; init; }

    /// <summary>
    /// Gets what makes the program's arguments. The device test flavor gives it, so that the shipped app
    /// holds no argument of the try.
    /// </summary>
    public required Func<DockTryClient, IReadOnlyList<string>> Arguments { get; init; }

    /// <summary>
    /// Gets what makes the program's arguments for the second round, which also needs the build's version.
    /// The device test flavor gives it too.
    /// </summary>
    public required Func<ClientBuildPin, DockTryClient, IReadOnlyList<string>> SecondRoundArguments { get; init; }

    /// <summary>Gets the prefix of the second round, which is deleted after it.</summary>
    public required DockRoundPrefix SecondRoundPrefix { get; init; }

    /// <summary>
    /// Gets the step of the third round that the package was built for, or
    /// <see cref="DockThirdRoundStep.None"/>, which offers no third round.
    /// </summary>
    public DockThirdRoundStep ThirdRoundStep { get; init; }

    /// <summary>
    /// Gets what makes the program's arguments for the third round: its mode, "sign-in" or
    /// "licenses", and for the second when the token is overwritten, "after-u1" or "after-answer".
    /// The device test flavor gives it.
    /// </summary>
    public required Func<string, string?, ClientBuildPin, DockTryClient, IReadOnlyList<string>> ThirdRoundArguments { get; init; }

    /// <summary>Gets the prefix of the third round, which is deleted after it.</summary>
    public required DockRoundPrefix ThirdRoundPrefix { get; init; }

    /// <summary>Gets what signs Paneport off for the third round and hands the token to the
    /// program.</summary>
    public required IDockSteamHandoff Handoff { get; init; }

    /// <summary>Gets the app's one Steam service, or null when its creation failed.</summary>
    public required ISteamService? Steam { get; init; }

    /// <summary>Gets what says what the service knows of the known app, or null without a
    /// service.</summary>
    public required IDockKnownApp? KnownApp { get; init; }

    /// <summary>Gets what masks the values that only the app can name in the names of the files that are left.</summary>
    public required PersonalDataRedactor Redactor { get; init; }

    /// <summary>Gets the names of the device, as iOS and as the host name give them, which are masked there too.</summary>
    public required IReadOnlyList<string> DeviceNames { get; init; }

    /// <summary>Gets who has the one session of this launch of the app, the launch flow's own object.</summary>
    public required LaunchSession LaunchSession { get; init; }

    /// <summary>Gets what runs work on the UI thread.</summary>
    public required IUiDispatcher Dispatcher { get; init; }

    /// <summary>Gets the clock.</summary>
    public required TimeProvider Time { get; init; }

    /// <summary>Gets the log.</summary>
    public required ILog Log { get; init; }
}
