// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

/// <summary>
/// A part of the registry that an update of an installed prefix takes from the template
/// (docs/design/runtime-ios.md section 7). An update adds every key and value under it that the
/// prefix lacks, and removes none.
/// </summary>
/// <param name="File">The registry's file at the root of the template and of the prefix, such as <c>system.reg</c>.</param>
/// <param name="Key">The key, relative to the file's root, with single backslashes, such as <c>Software\Wow6432Node</c>.</param>
/// <param name="ReplaceExisting">
/// Whether a value that the prefix has already takes the template's data. False keeps what a title or
/// an installer wrote.
/// </param>
public sealed record RegistryRule(string File, string Key, bool ReplaceExisting)
{
    /// <summary>Whether a key of a file is this rule's, or one of the two lies below the other.</summary>
    /// <param name="file">The registry's file.</param>
    /// <param name="key">The key, with single backslashes.</param>
    /// <returns>True when a rule for that key would cover keys of this one.</returns>
    internal bool Overlaps(string file, string key) =>
        string.Equals(file, File, StringComparison.Ordinal)
        && ((Key + '\\').StartsWith(key + '\\', StringComparison.OrdinalIgnoreCase)
            || (key + '\\').StartsWith(Key + '\\', StringComparison.OrdinalIgnoreCase));
}
