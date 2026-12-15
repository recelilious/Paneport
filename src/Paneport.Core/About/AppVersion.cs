// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;

namespace Paneport.Core.About;

/// <summary>
/// The app's version as the bundle states it, and where the source of that version is
/// (release-engineering.md section 12).
/// </summary>
/// <param name="Version">The bundle's <c>CFBundleShortVersionString</c>, such as <c>0.1.0</c>.</param>
/// <param name="Build">The bundle's <c>CFBundleVersion</c>, such as <c>123</c>; empty where there is none, as on the desktop.</param>
/// <param name="Commit">The commit that was built, or null where none was recorded.</param>
/// <param name="ReleaseTag">The release tag that the build was made from, such as <c>v0.1.0</c>, or null for a build that no release made.</param>
public sealed record AppVersion(string Version, string Build, string? Commit = null, string? ReleaseTag = null)
{
    /// <summary>The public repository of Paneport.</summary>
    public const string Repository = "https://github.com/recelilious/Paneport";

    private static readonly SearchValues<char> s_tagCharacters =
        SearchValues.Create("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.-");

    private static readonly SearchValues<char> s_hexDigits = SearchValues.Create("0123456789abcdef");

    /// <summary>Gets a version that says it is not known.</summary>
    public static AppVersion Unknown { get; } = new("Unknown", string.Empty);

    /// <summary>Gets the version as the About section shows it, such as <c>0.1.0 (123)</c>.</summary>
    public string Text => Build.Length == 0 ? Version : $"{Version} ({Build})";

    /// <summary>
    /// Gets the page that holds the source of this version: the release's page, whose assets hold
    /// the source archives of this repository, of every fork and of the other LGPL components
    /// (C-0009 section 6); for a build that no release made, the repository at the commit that was
    /// built; and the repository itself when neither is known.
    /// </summary>
    public string SourceLink =>
        IsTag(ReleaseTag) ? $"{Repository}/releases/tag/{ReleaseTag}"
        : IsCommit(Commit) ? $"{Repository}/tree/{Commit}"
        : Repository;

    // A tag as release-engineering.md section 9.2 defines it, checked only for what may go into a
    // URL's path: a v, then letters, digits, dots and hyphens.
    private static bool IsTag(string? tag) =>
        tag is { Length: > 1 } && tag[0] == 'v' && !tag.AsSpan(1).ContainsAnyExcept(s_tagCharacters);

    private static bool IsCommit(string? commit) =>
        commit is { Length: 40 } && !commit.AsSpan().ContainsAnyExcept(s_hexDigits);
}
