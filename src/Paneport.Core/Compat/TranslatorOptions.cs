// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Frozen;

namespace Paneport.Core.Compat;

/// <summary>
/// One option of the translator that an entry may set: its key in the entry's <c>translator</c>
/// object, the variable that gives it to the translator, and the values it takes (C-0008 section 2).
/// </summary>
/// <param name="Key">
/// The name of the option in FEX's configuration, which is also its key in the entry.
/// </param>
/// <param name="Variable">
/// The variable of the session's environment that FEX reads the option from: <c>FEX_</c> and the name
/// in capitals.
/// </param>
/// <param name="Values">The values that the option takes, as the text that the entry holds.</param>
public sealed record TranslatorOption(string Key, string Variable, IReadOnlyList<string> Values)
{
    /// <summary>Gets whether a value is one that the option takes.</summary>
    /// <param name="value">The text of the entry.</param>
    /// <returns>True when the option takes the value, in exactly that spelling.</returns>
    public bool Accepts(string? value) => value is not null && Values.Contains(value, StringComparer.Ordinal);
}

/// <summary>
/// The translator options that an entry may set, which the schema's <c>translator</c> allow-list
/// lists under <c>properties</c> (C-0008 sections 2 and 5; docs/design/compat-db.md section 2). The
/// session gives each one to FEX as an environment variable, which FEX reads before its
/// configuration files (docs/design/session-flow.md section 4).
/// </summary>
/// <remarks>
/// <para>
/// FEX reads a flag with <c>strtoull</c>, so <c>0</c> and <c>1</c> are the spellings that mean what
/// they say; <c>true</c> would read as 0. That is why the flags take those two values only.
/// </para>
/// <para>
/// A later stage adds an option here, to the schema and to the harness's cases in one change
/// (C-0008 section 5): a row of the table, its property in the schema with the values it takes, and a
/// case of <c>tests/runtime/cases/</c> that runs a program under it.
/// </para>
/// </remarks>
public static class TranslatorOptions
{
    // The option that the pages set: whether FEX keeps x86's order of memory accesses.
    internal const string TsoEnabled = "TSOEnabled";

    // The memory-ordering options that the research names as the main lever (x86_to_arm_translation.md,
    // KQ2). FEX's defaults are TSOEnabled 1, VectorTSOEnabled 0 and MemcpySetTSOEnabled 0.
    private static readonly TranslatorOption[] s_options =
    [
        Flag(TsoEnabled),
        Flag("VectorTSOEnabled"),
        Flag("MemcpySetTSOEnabled"),

        // S8.4.3: what an unaligned access of a program costs, how large the blocks are that the
        // translator compiles at once, and how exact the x87 unit is. The defaults are 1, 1 and 0.
        Flag("HalfBarrierTSOEnabled"),
        Flag("Multiblock"),
        Flag("X87ReducedPrecision"),
    ];

    private static readonly FrozenDictionary<string, TranslatorOption> s_byKey =
        s_options.ToFrozenDictionary(option => option.Key, StringComparer.Ordinal);

    /// <summary>Gets the options, in the order of the schema's list.</summary>
    public static IReadOnlyList<TranslatorOption> All => s_options;

    /// <summary>Finds an option by its key.</summary>
    /// <param name="key">The key in the entry's <c>translator</c> object, in exactly that spelling.</param>
    /// <returns>The option, or null when the allow-list has none of that name.</returns>
    public static TranslatorOption? Find(string key) => s_byKey.GetValueOrDefault(key);

    // The options with one set, or taken away where the value is null; null where none is left.
    internal static IReadOnlyDictionary<string, string>? With(
        IReadOnlyDictionary<string, string>? options, string key, string? value)
    {
        var changed = options?.ToDictionary(StringComparer.Ordinal) ?? new(StringComparer.Ordinal);
        if (value is null)
        {
            changed.Remove(key);
        }
        else
        {
            changed[key] = value;
        }

        return changed.Count > 0 ? changed : null;
    }

    // A flag of FEX: FEX_ and the name in capitals, with the values 0 and 1.
    private static TranslatorOption Flag(string key) =>
        new(key, "FEX_" + key.ToUpperInvariant(), ["0", "1"]);
}
