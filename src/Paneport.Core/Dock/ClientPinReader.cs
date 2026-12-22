// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;

namespace Paneport.Core.Dock;

/// <summary>
/// Reads the pin table (<c>src/guest/dockhost/client-pins.json</c>) strictly, with no reflection.
/// Any rule broken refuses the whole table with a plain reason, so that a damaged table never
/// pins half a build (C-0007 section 6). The refused rules are: a schema other than 1; an update
/// server that is not an absolute https address, or that carries a query, a fragment or user
/// information; a build id or file name that is empty, longer than 128 characters, made only of
/// dots, ends in <c>.partial</c> in any case, or holds a character outside letters, digits, dot, underscore and hyphen; a build id
/// that appears twice, or a file name twice in one build, compared without regard to case; a size below 1 or above
/// <see cref="MaxPackageSize"/>; a SHA-256 that is not 64 lowercase hex digits; a build without the
/// pin of its library or without the SHA-256 of its unpacked list, or one whose library is not
/// <see cref="ClientLibraryPin.RequiredFile"/>; a property that
/// the format does not define, one that appears twice or one of the wrong type; a comment or a
/// trailing comma; and text after the JSON value.
/// </summary>
public static class ClientPinReader
{
    /// <summary>The largest size that a pin may state, 1 GiB; a client package is far smaller.</summary>
    public const long MaxPackageSize = 1024L * 1024 * 1024;

    /// <summary>The longest build id or file name.</summary>
    public const int MaxNameLength = 128;

    private const int Schema = 1;

    /// <summary>Reads the pin table from its JSON text.</summary>
    /// <param name="json">The file's UTF-8 bytes, with no byte order mark.</param>
    /// <returns>The table, or why it was refused.</returns>
    public static ClientPinReadResult Read(ReadOnlySpan<byte> json)
    {
        try
        {
            return ReadTable(json);
        }
        catch (JsonException)
        {
            return ClientPinReadResult.Refused("The pin table is not valid JSON.");
        }
        catch (InvalidOperationException)
        {
            return ClientPinReadResult.Refused("The pin table holds a value of the wrong type.");
        }
        catch (FormatException)
        {
            return ClientPinReadResult.Refused("The pin table holds a value of the wrong type.");
        }
    }

    /// <summary>Checks whether a build id or file name is allowed.</summary>
    /// <param name="name">The text.</param>
    /// <returns>True when it is 1 to 128 characters of letters, digits, dot, underscore and hyphen, not only dots and not ending in <c>.partial</c> in any case.</returns>
    public static bool IsSafeName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return false;
        }

        var onlyDots = true;
        foreach (var c in name)
        {
            var ok = c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '_' or '-';
            if (!ok)
            {
                return false;
            }

            onlyDots &= c == '.';
        }

        return !onlyDots && !name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase);
    }

    private static ClientPinReadResult ReadTable(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        });

        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return ClientPinReadResult.Refused("The pin table must be one JSON object.");
        }

        long? schema = null;
        Uri? server = null;
        List<ClientBuildPin>? builds = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            if (!reader.Read())
            {
                return ClientPinReadResult.Refused("The pin table ends early.");
            }

            switch (name)
            {
                case "schema" when schema is null:
                    if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var number))
                    {
                        return ClientPinReadResult.Refused("The schema number must be an integer.");
                    }

                    schema = number;
                    if (number != Schema)
                    {
                        return ClientPinReadResult.Refused(string.Create(CultureInfo.InvariantCulture, $"The pin table has schema {number}; only schema {Schema} is known."));
                    }

                    break;
                case "updateServer" when server is null:
                    if (reader.TokenType != JsonTokenType.String)
                    {
                        return ClientPinReadResult.Refused("The update server must be text.");
                    }

                    server = ReadServer(reader.GetString(), out var serverProblem);
                    if (server is null)
                    {
                        return ClientPinReadResult.Refused(serverProblem!);
                    }

                    break;
                case "builds" when builds is null:
                    if (reader.TokenType != JsonTokenType.StartArray)
                    {
                        return ClientPinReadResult.Refused("The builds must be a list.");
                    }

                    builds = ReadBuilds(ref reader, out var buildsProblem);
                    if (builds is null)
                    {
                        return ClientPinReadResult.Refused(buildsProblem!);
                    }

                    break;
                case "schema" or "updateServer" or "builds":
                    return ClientPinReadResult.Refused($"The pin table states \"{name}\" twice.");
                default:
                    return ClientPinReadResult.Refused("The pin table holds a property that the format does not define.");
            }
        }

        if (reader.TokenType != JsonTokenType.EndObject)
        {
            return ClientPinReadResult.Refused("The pin table is not valid JSON.");
        }

        if (reader.Read())
        {
            return ClientPinReadResult.Refused("The pin table holds text after its JSON object.");
        }

        if (schema is null)
        {
            return ClientPinReadResult.Refused("The pin table has no schema number.");
        }

        if (server is null)
        {
            return ClientPinReadResult.Refused("The pin table has no update server.");
        }

        return builds is null
            ? ClientPinReadResult.Refused("The pin table has no list of builds.")
            : ClientPinReadResult.Loaded(new ClientPinTable(server, builds));
    }

    // The rules of an update server's address, for one that does not come from the file.
    internal static bool IsServer(Uri server) => ReadServer(server.OriginalString, out _) is not null;

    private static Uri? ReadServer(string? text, out string? problem)
    {
        problem = "The update server is not an absolute https address with no query or fragment.";
        if (string.IsNullOrEmpty(text)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0
            || uri.UserInfo.Length != 0
            || text.Contains('?', StringComparison.Ordinal)
            || text.Contains('#', StringComparison.Ordinal)
            || !text.EndsWith('/'))
        {
            if (!string.IsNullOrEmpty(text) && !text.EndsWith('/'))
            {
                problem = "The update server address must end in a slash.";
            }

            return null;
        }

        problem = null;
        return uri;
    }

    private static List<ClientBuildPin>? ReadBuilds(ref Utf8JsonReader reader, out string? problem)
    {
        var builds = new List<ClientBuildPin>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                problem = "Each build must be an object.";
                return null;
            }

            string? id = null;
            List<ClientPackagePin>? packages = null;
            ClientLibraryPin? library = null;
            string? list = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString();
                if (!reader.Read())
                {
                    problem = "The pin table ends early.";
                    return null;
                }

                switch (name)
                {
                    case "id" when id is null:
                        if (reader.TokenType != JsonTokenType.String || !IsSafeName(reader.GetString()))
                        {
                            problem = "A build id is empty, too long, or holds a character outside letters, digits, dot, underscore and hyphen.";
                            return null;
                        }

                        id = reader.GetString();
                        break;
                    case "packages" when packages is null:
                        if (reader.TokenType != JsonTokenType.StartArray)
                        {
                            problem = "The packages of a build must be a list.";
                            return null;
                        }

                        packages = ReadPackages(ref reader, out problem);
                        if (packages is null)
                        {
                            return null;
                        }

                        break;
                    case "library" when library is null:
                        if (reader.TokenType != JsonTokenType.StartObject)
                        {
                            problem = "The library of a build must be an object.";
                            return null;
                        }

                        if (ReadFilePin(ref reader, "library", out problem) is not { } pin)
                        {
                            return null;
                        }

                        // The Dock host loads exactly this name, so another one, also in another case, is a mistake.
                        if (pin.File != ClientLibraryPin.RequiredFile)
                        {
                            problem = $"The library of a build must be {ClientLibraryPin.RequiredFile}.";
                            return null;
                        }

                        library = new ClientLibraryPin(pin.File, pin.Size, pin.Sha256);
                        break;
                    case "unpackedListSha256" when list is null:
                        if (reader.TokenType != JsonTokenType.String || !IsLowerHex64(reader.GetString()))
                        {
                            problem = "The SHA-256 of a build's unpacked list must be 64 lowercase hex digits.";
                            return null;
                        }

                        list = reader.GetString();
                        break;
                    case "id" or "packages" or "library" or "unpackedListSha256":
                        problem = $"A build states \"{name}\" twice.";
                        return null;
                    default:
                        problem = "A build holds a property that the format does not define.";
                        return null;
                }
            }

            if (reader.TokenType != JsonTokenType.EndObject || id is null || packages is null || library is null || list is null)
            {
                problem = "A build needs an id, a list of packages, the pin of its library and the SHA-256 of its unpacked list.";
                return null;
            }

            if (!ids.Add(id))
            {
                problem = "A build id appears twice.";
                return null;
            }

            builds.Add(new ClientBuildPin(id, packages, library, list));
        }

        if (reader.TokenType != JsonTokenType.EndArray)
        {
            problem = "The builds end early.";
            return null;
        }

        problem = null;
        return builds;
    }

    private static List<ClientPackagePin>? ReadPackages(ref Utf8JsonReader reader, out string? problem)
    {
        var packages = new List<ClientPackagePin>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                problem = "Each package must be an object.";
                return null;
            }

            if (ReadFilePin(ref reader, "package", out problem) is not { } pin)
            {
                return null;
            }

            if (!files.Add(pin.File))
            {
                problem = "A package file name appears twice in one build.";
                return null;
            }

            packages.Add(pin);
        }

        if (reader.TokenType != JsonTokenType.EndArray)
        {
            problem = "The packages end early.";
            return null;
        }

        problem = null;
        return packages;
    }

    // Reads the members of an object that pins one file, a package or the library, up to its end.
    private static ClientPackagePin? ReadFilePin(ref Utf8JsonReader reader, string what, out string? problem)
    {
        string? file = null;
        long? size = null;
        string? hash = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            if (!reader.Read())
            {
                problem = "The pin table ends early.";
                return null;
            }

            switch (name)
            {
                case "file" when file is null:
                    if (reader.TokenType != JsonTokenType.String || !IsSafeName(reader.GetString()))
                    {
                        problem = $"A {what} file name is empty, too long, only dots, or holds a character outside letters, digits, dot, underscore and hyphen.";
                        return null;
                    }

                    file = reader.GetString();
                    break;
                case "size" when size is null:
                    if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var number) || number < 1 || number > MaxPackageSize)
                    {
                        problem = $"A {what} size must be a whole number of bytes from 1 to 1 GiB.";
                        return null;
                    }

                    size = number;
                    break;
                case "sha256" when hash is null:
                    if (reader.TokenType != JsonTokenType.String || !IsLowerHex64(reader.GetString()))
                    {
                        problem = $"A {what} SHA-256 must be 64 lowercase hex digits.";
                        return null;
                    }

                    hash = reader.GetString();
                    break;
                case "file" or "size" or "sha256":
                    problem = $"A {what} states \"{name}\" twice.";
                    return null;
                default:
                    problem = $"A {what} holds a property that the format does not define.";
                    return null;
            }
        }

        if (reader.TokenType != JsonTokenType.EndObject || file is null || size is null || hash is null)
        {
            problem = $"A {what} needs a file name, a size and a SHA-256.";
            return null;
        }

        problem = null;
        return new ClientPackagePin(file, size.Value, hash);
    }

    internal static bool IsLowerHex64(string? text)
    {
        if (text is null || text.Length != 64)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
