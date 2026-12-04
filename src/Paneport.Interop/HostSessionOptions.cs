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
}
