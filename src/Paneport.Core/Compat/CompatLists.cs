// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Frozen;

namespace Paneport.Core.Compat;

/// <summary>
/// The lists of the title schema that the app checks in code: the allow-lists of translator
/// options and environment variables, and the fixed list of runtimes (C-0008 section 2). A test
/// keeps them equal to <c>compat/schema/title.schema.json</c>.
/// </summary>
/// <remarks>
/// A later stage adds an entry to the schema and here in one change (C-0008 section 5). The
/// translator options are <see cref="TranslatorOptions"/>, each with the values it takes. The
/// environment allow-list is still empty; it never holds <c>SteamAppId</c>, <c>SteamGameId</c>,
/// <c>SteamAppPath</c> or any other variable that <c>steam_api</c> or a DRM wrapper reads, and none
/// of the variables that the session sets itself (<see cref="Sessions.GameSessionConfig"/>).
/// </remarks>
public static class CompatLists
{
    // The JIT pool sizes in MiB that the pages offer. An entry may hold any size in its range.
    internal static IReadOnlyList<int> OfferedJitPoolSizes { get; } = [256, 512, 896];

    /// <summary>Gets the translator options that an entry may set.</summary>
    public static IReadOnlySet<string> TranslatorKeys { get; } =
        TranslatorOptions.All.Select(option => option.Key).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets the environment variables that an entry may set.</summary>
    public static IReadOnlySet<string> EnvironmentKeys { get; } = FrozenSet<string>.Empty;

    /// <summary>
    /// Gets the runtime identifiers, such as <c>vcredist-v14-x64</c> for the Microsoft Visual C++
    /// v14 redistributable.
    /// </summary>
    public static IReadOnlySet<string> RuntimeIds { get; } =
        FrozenSet.Create(StringComparer.Ordinal, "vcredist-v14-x64", "vcredist-v14-x86");
}
