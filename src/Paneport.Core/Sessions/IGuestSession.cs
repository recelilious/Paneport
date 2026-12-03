// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Paneport.Core.Hosting;
using Paneport.Core.Prefixes;

namespace Paneport.Core.Sessions;

/// <summary>
/// What the console needs to run a Windows program: the session of the native host, as the app
/// sees it. The device test flavor implements it over Paneport.Interop. A failed call throws a
/// <see cref="NativeHostException"/> whose <see cref="NativeHostException.Status"/> is the name of
/// the host's status, such as <c>JitNotReady</c>, <c>SessionExists</c> or <c>NoSession</c>.
/// </summary>
public interface IGuestSession
{
    /// <summary>
    /// Gets why nothing can run in this build, such as the iOS simulator, which has no JIT; or null
    /// when programs can run.
    /// </summary>
    string? Unavailable { get; }

    /// <summary>Gets the programs that the console offers.</summary>
    IReadOnlyList<GuestProgram> Programs { get; }

    /// <summary>Gets the sample program, <c>console.exe</c>, or null when the build has none.</summary>
    GuestProgram? Sample { get; }

    /// <summary>Gets the launch's run of the prefix installer, which completes once, when the run ended.</summary>
    Task<PrefixInstallResult> PrefixInstall { get; }

    /// <summary>Starts the session. UI thread.</summary>
    /// <exception cref="NativeHostException">The host refused, such as with <c>JitNotReady</c> or <c>SessionExists</c>.</exception>
    void Start();

    /// <summary>
    /// Launches a program in the session. It runs off the UI thread and returns once the program
    /// finished its start or failed to start; the process's end comes as an event.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <returns>A task with the handle of the process.</returns>
    /// <exception cref="NativeHostException">The host refused, such as with <c>NoSession</c>.</exception>
    Task<ulong> LaunchAsync(GuestProgram program);

    /// <summary>Ends a process of the session.</summary>
    /// <param name="process">The process's handle.</param>
    /// <exception cref="NativeHostException">The host refused.</exception>
    void Terminate(ulong process);

    /// <summary>Stops the session. UI thread; it may block for up to 30 seconds.</summary>
    /// <exception cref="NativeHostException">The host refused.</exception>
    // The name is the host's own (pp_session_stop); no other language implements this interface.
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The name follows pp_session_stop, and only C# implements the interface.")]
    void Stop();
}
