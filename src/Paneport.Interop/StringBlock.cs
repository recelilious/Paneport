// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.Interop;

// The string blocks of paneport/session.h, built as bytes without pointers so that tests can
// check them: UTF-8 strings, each NUL-terminated, ending with an empty string. The format cannot
// carry an empty string or one with a NUL inside, so those are refused here. The host checks the
// sizes.
internal static class StringBlock
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // The environment block of pp_session_config_t, "NAME=value" strings; null for an empty list.
    internal static byte[]? Environment(IReadOnlyList<KeyValuePair<string, string>> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        if (variables.Count == 0)
        {
            return null;
        }

        var entries = new List<string>(variables.Count);
        foreach (var variable in variables)
        {
            if (!IsName(variable.Key))
            {
                throw new ArgumentException("An environment name holds capital letters, digits and underscores, and does not start with a digit.", nameof(variables));
            }

            RequireNoNul(variable.Value, nameof(variables));
            entries.Add(string.Concat(variable.Key, "=", variable.Value));
        }

        return Build(entries);
    }

    // The arguments block of pp_process_config_t; null for an empty list.
    internal static byte[]? Arguments(IReadOnlyList<string> arguments) =>
        Strings(arguments, "An argument is not empty: the host's block format cannot carry an empty one.", nameof(arguments));

    // One of the two blocks of programs of pp_session_config_t; null for an empty list.
    internal static byte[]? Programs(IReadOnlyList<string> programs, string parameter) =>
        Strings(programs, "A program's path is not empty: an empty string ends the host's block.", parameter);

    // Refuses null and an embedded NUL, which would cut the string short in the host.
    internal static void RequireNoNul(string? value, string parameter)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A string holds no NUL character.", parameter);
        }
    }

    private static byte[]? Strings(IReadOnlyList<string> strings, string emptyMessage, string parameter)
    {
        ArgumentNullException.ThrowIfNull(strings, parameter);
        if (strings.Count == 0)
        {
            return null;
        }

        foreach (var text in strings)
        {
            RequireNoNul(text, parameter);
            if (text.Length == 0)
            {
                throw new ArgumentException(emptyMessage, parameter);
            }
        }

        return Build(strings);
    }

    private static bool IsName(string? name)
    {
        if (string.IsNullOrEmpty(name) || (name[0] >= '0' && name[0] <= '9'))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static byte[] Build(IReadOnlyList<string> strings)
    {
        var size = 1;
        foreach (var text in strings)
        {
            size += s_utf8.GetByteCount(text) + 1;
        }

        var block = new byte[size];
        var offset = 0;
        foreach (var text in strings)
        {
            offset += s_utf8.GetBytes(text, 0, text.Length, block, offset) + 1;
        }

        return block;
    }
}
