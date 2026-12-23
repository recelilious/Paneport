// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The settings of <see cref="HostSession.Start"/> (<c>pp_session_config_t</c> of <c>paneport/session.h</c>).</summary>
public sealed record HostSessionOptions
{
    /// <summary>Gets the architecture of the programs the session runs. The default is <see cref="HostArchitecture.X8664"/>.</summary>
    public HostArchitecture Architecture { get; init; } = HostArchitecture.X8664;

    /// <summary>Gets the absolute path of the Wine prefix's folder: an existing folder made from the template prefix.</summary>
    public required string PrefixFolder { get; init; }

    /// <summary>Gets the absolute path of the folder that holds the Wine fork's runtime, in the app's layout or a Wine install's.</summary>
    public required string RuntimeFolder { get; init; }

    /// <summary>
    /// Gets the session's environment variables. A name holds capital letters, digits and
    /// underscores, and does not start with a digit; a value holds no NUL character. The block
    /// is at most 64 KiB in UTF-8, which the host checks. The host adds <c>USER=paneport</c>
    /// unless the list names <c>USER</c>. The default is empty.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> Environment { get; init; } = [];

    /// <summary>
    /// Gets the absolute path of the folder for the graphics layer's shader cache, which that layer
    /// creates; or null, the default, for no shader cache. The host alone sets the variables of the
    /// cache, so <see cref="Environment"/> cannot.
    /// </summary>
    public string? ShaderCacheFolder { get; init; }

    /// <summary>
    /// Gets the folder of the title's files as an absolute Windows path with backslashes: <c>D:\</c> for
    /// a title whose folder is the launch's <see cref="HostProcessOptions.ProgramFolder"/>, or null, the
    /// default, for none. <see cref="BlockedPrograms"/> and <see cref="HelperPrograms"/> need it.
    /// </summary>
    public string? InstallFolder { get; init; }

    /// <summary>
    /// Gets the programs that the session refuses to start, as paths relative to
    /// <see cref="InstallFolder"/>, with backslashes or forward slashes, which the runtime compares
    /// without case. A path is not empty and holds no NUL character, and the block is at most 32 KiB in
    /// UTF-8, which the host checks. The list never names a program that performs a license or DRM check
    /// (C-0005 section 2). The default is empty.
    /// </summary>
    public IReadOnlyList<string> BlockedPrograms { get; init; } = [];

    /// <summary>
    /// Gets the programs that run as helpers, such as the installer of a runtime, in the form of
    /// <see cref="BlockedPrograms"/>. When only helpers are left, the session begins to end. The
    /// launched program is never a helper. The default is empty.
    /// </summary>
    public IReadOnlyList<string> HelperPrograms { get; init; } = [];
}
