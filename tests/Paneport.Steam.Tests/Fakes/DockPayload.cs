// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Paneport.Steam.Tests.Fakes;

// The payload that the Dock host takes (docs/design/dock-host.md section 5), made without the app's
// code, and the vectors that the Dock host's test shares with the tests here.
internal static partial class DockPayload
{
    public static byte[] Of(string name, string token)
    {
        var lengths = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(lengths, Encoding.UTF8.GetByteCount(name));
        BinaryPrimitives.WriteInt32LittleEndian(lengths.AsSpan(4), Encoding.UTF8.GetByteCount(token));
        return [.. lengths, .. Encoding.UTF8.GetBytes(name), 0, .. Encoding.UTF8.GetBytes(token), 0];
    }

    // The entries PAYLOAD(what, name, token, bytes) of the header that dockhost_unit.c includes.
    public static TheoryData<string, string, string> Vectors()
    {
        var data = new TheoryData<string, string, string>();
        foreach (Match match in Entry().Matches(File.ReadAllText(PathOf("tests/win32/dockhost/payload_vectors.h"))))
        {
            data.Add(TextOf(match.Groups["name"].Value), TextOf(match.Groups["token"].Value), match.Groups["bytes"].Value);
        }

        Assert.True(data.Count >= 3, "The header holds too few vectors.");
        return data;
    }

    // The entry LIMITS(name, payload) of the same header.
    public static (int Name, int Payload) Limits()
    {
        var match = LimitsEntry().Match(File.ReadAllText(PathOf("tests/win32/dockhost/payload_vectors.h")));
        Assert.True(match.Success, "The header holds no limits.");
        return (
            int.Parse(match.Groups["name"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["payload"].Value, CultureInfo.InvariantCulture));
    }

    // A C string whose escapes are bytes of UTF-8.
    private static string TextOf(string literal) =>
        Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(
            Escape().Replace(literal, match => ((char)Convert.ToByte(match.Groups[1].Value, 16)).ToString())));

    private static string PathOf(string file)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "global.json")))
            {
                return Path.Combine(folder.FullName, file);
            }
        }

        throw new InvalidOperationException("The repository's root was not found.");
    }

    [GeneratedRegex("""^PAYLOAD\("[^"]*", "(?<name>[^"]+)", "(?<token>[^"]+)",\s+"(?<bytes>[0-9a-f]+)"\)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Entry();

    [GeneratedRegex(@"^LIMITS\((?<name>[0-9]+), (?<payload>[0-9]+)\)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LimitsEntry();

    [GeneratedRegex(@"\\x([0-9a-f]{2})", RegexOptions.CultureInvariant)]
    private static partial Regex Escape();
}
