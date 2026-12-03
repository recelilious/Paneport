// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Logging;

namespace Paneport.Core.Jit;

/// <summary>
/// The iOS builds on which the JIT request protocol has been verified: <c>compat/ios-builds.json</c>,
/// which ships in the app (C-0006 section 6). On a build that the list does not hold the app warns
/// and still runs.
/// </summary>
public sealed class VerifiedIosBuilds
{
    private readonly HashSet<string> _builds;

    private VerifiedIosBuilds(IReadOnlyList<VerifiedIosBuild> entries)
    {
        Entries = entries;
        _builds = new HashSet<string>(entries.Select(entry => entry.IosBuild), StringComparer.Ordinal);
    }

    /// <summary>Gets a list with no entry, which is what a missing or unreadable file counts as.</summary>
    public static VerifiedIosBuilds Empty { get; } = new([]);

    /// <summary>Gets the entries, in the file's order.</summary>
    public IReadOnlyList<VerifiedIosBuild> Entries { get; }

    /// <summary>Reads the list from the text of the file.</summary>
    /// <param name="json">The file's UTF-8 bytes.</param>
    /// <returns>The list.</returns>
    /// <exception cref="JsonException">The text is not a list as the schema defines it: it has a comment, a trailing comma, a member twice or an unknown member, lacks a member or holds a null, has a schema version other than 1, or an entry holds an empty text.</exception>
    public static VerifiedIosBuilds Parse(ReadOnlySpan<byte> json)
    {
        var document = JsonSerializer.Deserialize(json, IosBuildsJsonContext.Default.IosBuildsDocument)
            ?? throw new JsonException("The list is null.");
        if (document.SchemaVersion != 1)
        {
            throw new JsonException("The schema version is not 1.");
        }

        foreach (var entry in document.Builds)
        {
            if (entry is null || entry.IosBuild.Length == 0 || entry.IosVersion.Length == 0 || entry.DeviceModel.Length == 0)
            {
                throw new JsonException("An entry holds an empty text.");
            }
        }

        return new VerifiedIosBuilds(document.Builds);
    }

    /// <summary>
    /// Reads the list from a file. A file that is missing or cannot be read counts as an empty
    /// list, and the log gets the failure's type, never its message, which can hold a path.
    /// </summary>
    /// <param name="path">The path of <c>ios-builds.json</c> in the bundle.</param>
    /// <param name="log">The log.</param>
    /// <returns>The list, which is empty when the file did not read.</returns>
    public static VerifiedIosBuilds Load(string path, ILog log)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            return Parse(File.ReadAllBytes(path));
        }
        catch (Exception exception)
        {
            log.Write(
                LogLevel.Warning,
                nameof(VerifiedIosBuilds),
                $"The list of verified iOS builds could not be read ({exception.GetType().Name}); it counts as empty.");
            return Empty;
        }
    }

    /// <summary>Tells whether any entry names an iOS build.</summary>
    /// <param name="systemBuild">The build's text, such as <c>23B85</c>, as <c>IDeviceInfo.SystemBuild</c> gives it.</param>
    /// <returns>True when the protocol was verified on that build.</returns>
    public bool IsVerified(string systemBuild)
    {
        ArgumentNullException.ThrowIfNull(systemBuild);
        return _builds.Contains(systemBuild);
    }
}
