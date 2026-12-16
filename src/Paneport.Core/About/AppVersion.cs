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
/// <param name="RunUrl">The page of the CI run that built the app, whose artifacts hold the archives of SteamKit2 and LLVM, or null where no CI run built it.</param>
public sealed record AppVersion(string Version, string Build, string? Commit = null, string? ReleaseTag = null, string? RunUrl = null)
{
    /// <summary>The public repository of Paneport.</summary>
    public const string Repository = "https://github.com/recelilious/Paneport";

    private static readonly SearchValues<char> s_tagCharacters =
        SearchValues.Create("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.-");

    private static readonly SearchValues<char> s_hexDigits = SearchValues.Create("0123456789abcdef");

    private static readonly SearchValues<char> s_digits = SearchValues.Create("0123456789");

    /// <summary>The start of the page of a CI run of the repository, which a run's number follows.</summary>
    public const string RunPrefix = Repository + "/actions/runs/";

    /// <summary>Gets a version that says it is not known.</summary>
    public static AppVersion Unknown { get; } = new("unknown", string.Empty);

    /// <summary>Gets the first 12 digits of the commit, or null when no commit was recorded.</summary>
    public string? ShortCommit => IsCommit(Commit) ? Commit![..12] : null;

    /// <summary>Gets what <see cref="SourceLink"/> leads to.</summary>
    public SourceKind Source =>
        IsTag(ReleaseTag) ? SourceKind.Release
        : IsRun(RunUrl) ? SourceKind.Run
        : SourceKind.Repository;

    /// <summary>Gets the version as the About section shows it, such as <c>0.1.0 (123)</c>.</summary>
    public string Text => Build.Length == 0 ? Version : $"{Version} ({Build})";

    /// <summary>
    /// Gets the page that holds the source of this version: the release's page, whose assets hold
    /// the source archives of this repository, of every fork and of the other LGPL components
    /// (C-0009 section 6); for a build of the ios job, the page of its CI run, whose artifacts hold
    /// the archives of SteamKit2 and LLVM, while Paneport and the forks are in the repository at its
    /// commit (C-0003 section 3); and otherwise the repository, at the commit that was built when one
    /// was recorded, which holds Paneport's own source and the forks as submodules but no archive.
    /// </summary>
    public string SourceLink => Source switch
    {
        SourceKind.Release => $"{Repository}/releases/tag/{ReleaseTag}",
        SourceKind.Run => RunUrl!,
        _ => IsCommit(Commit) ? $"{Repository}/tree/{Commit}" : Repository,
    };

    // A tag as release-engineering.md section 9.2 defines it, checked only for what may go into a
    // URL's path: a v, then letters, digits, dots and hyphens.
    private static bool IsTag(string? tag) =>
        tag is { Length: > 1 } && tag[0] == 'v' && !tag.AsSpan(1).ContainsAnyExcept(s_tagCharacters);

    // The page of a run of this repository's CI: the prefix, then the run's number in digits.
    private static bool IsRun(string? url) =>
        url is not null
        && url.Length > RunPrefix.Length
        && url.Length <= RunPrefix.Length + 20
        && url.StartsWith(RunPrefix, StringComparison.Ordinal)
        && !url.AsSpan(RunPrefix.Length).ContainsAnyExcept(s_digits);

    private static bool IsCommit(string? commit) =>
        commit is { Length: 40 } && !commit.AsSpan().ContainsAnyExcept(s_hexDigits);
}
