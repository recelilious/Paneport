// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;
using System.Text;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Saves;

// S8.5.31: the entries of a prefix's registry files that did not come with the prefix, written as a file
// that Windows can import (docs/design/save-export.md section 9.6). The registry text is in Wine's form.
public sealed class RegistryFileTests
{
    private const string User = "HKEY_CURRENT_USER";
    private const string Machine = "HKEY_LOCAL_MACHINE";
    private const string First = "Windows Registry Editor Version 5.00\r\n";

    // A backslash, so that no escape stands in this file that a tool could turn into its character.
    private const char Slash = '\\';

    // The text is the one that the harness's program imports with Wine's reg.exe, which holds it as a
    // file of the repository (tests/win32/programs/registry_import.c).
    [Fact]
    public void TheSampleOfTheRepositoryIsWhatTheWriterWrites()
    {
        var word = $"\"Word\"=\"{Slash}x4e2d{Slash}x6587\"";
        var user = Read(
            """
            [Software\\Orchard] 1700000000
            #time=1d9
            @="the default value"
            "Binary"=hex:00,01,02,03,04,05,06,07,08,09,0a,0b,0c,0d,0e,0f,10,11,12,13,14,15,\
              16,17,18,19,1a,1b,1c,1d
            "Empty"=""
            "Expand"=str(2):"%APPDATA%\\Orchard"
            "Level"=dword:0000002a
            "Lines"="one\r\ntwo"
            "List"=str(7):"red\0green\0"
            "Name \"A\\B\""="C:\\Saves \"one\""
            "None"=hex(0):
            "Old"=hex(4):01,02
            "Time"=hex(b):2a,00,00,00,00,00,00,00
            """
            + "\n" + word
            + """


            [Software\\Orchard\\Empty] 1700000000
            #time=1d9
            """);
        var system = Read(
            """
            [Software\\Wow6432Node\\Orchard] 1700000000
            #time=1d9
            "Path"="C:\\Orchard"
            """);

        var file = RegistryFile.Write([new(User, user, null), new(Machine, system, null)], out var unread);

        Assert.Equal(0, unread);
        var sample = File.ReadAllBytes(CompatTestFiles.Repository("tests", "win32", "programs", "registry_import.reg"));
        Assert.Equal(sample, file);
    }

    [Theory]
    [InlineData("a string that names its type")]
    [InlineData("a number of one digit")]
    [InlineData("a zero inside a string")]
    [InlineData("a string without its zero")]
    [InlineData("a lone surrogate")]
    [InlineData("a letter before a hexadecimal digit")]
    [InlineData("a type of six digits")]
    [InlineData("24 bytes")]
    [InlineData("25 bytes")]
    public void EachKindOfDataHasItsForm(string kind)
    {
        var line = string.Join(",", Enumerable.Range(0, 24).Select(number => number.ToString("x2", null)));
        var (raw, expected) = kind switch
        {
            "a string that names its type" => ("str:\"a\"", "\"a\""),
            "a number of one digit" => ("dword:5", "dword:00000005"),
            "a zero inside a string" => ($"\"a{Slash}0b\"", "hex(1):61,00,00,00,62,00,00,00"),
            "a string without its zero" => ("hex(1):61,00", "hex(1):61,00"),
            "a lone surrogate" => ($"\"{Slash}xd800\"", $"\"{(char)0xD800}\""),
            "a letter before a hexadecimal digit" => ($"\"{Slash}x00e9a\"", $"\"{(char)0xE9}a\""),
            "a type of six digits" => ("hex(100000):1,2", "hex(100000):01,02"),
            "24 bytes" => ("hex:" + line, "hex:" + line),
            _ => ("hex:" + line + ",\\\n  18", "hex:" + line + ",\\\r\n  18"),
        };
        var user = Read("[Software\\\\Orchard] 1\n\"v\"=" + raw);

        var file = RegistryFile.Write([new(User, user, null)], out var unread);

        Assert.Equal(0, unread);
        Assert.Equal(Bytes($"{First}\r\n[{User}\\Software\\Orchard]\r\n\"v\"={expected}\r\n\r\n"), file);
    }

    [Fact]
    public void WhatTheTemplateHasStaysAndWhatIsNewOrChangedComes()
    {
        var template = Read(
            """
            [Software\\Orchard] 1
            "Same"="same"
            "Changed"="old"

            [Software\\Orchard\\Kept] 1
            "Same"="same"

            [Software\\Orchard\\Empty] 1

            [Software\\Mill\\Below] 1
            "a"="a"
            """);
        var installed = Read(
            """
            [SOFTWARE\\orchard] 2
            "Same"="same"
            "Changed"="new"
            "New"=dword:00000001

            [Software\\Orchard\\Kept] 2
            "Same"="same"

            [software\\orchard\\empty] 2

            [Software\\Mill] 2

            [Software\\Pond] 2
            """);

        var file = RegistryFile.Write([new(User, installed, template)], out var unread);

        Assert.Equal(0, unread);
        Assert.Equal(
            $"{First}\r\n[{User}\\SOFTWARE\\orchard]\r\n\"Changed\"=\"new\"\r\n\"New\"=dword:00000001\r\n"
            + $"\r\n[{User}\\Software\\Pond]\r\n\r\n",
            Text(file));
    }

    [Theory]
    [InlineData("Classes")]
    [InlineData("Clients")]
    [InlineData("Policies")]
    [InlineData("RegisteredApplications")]
    [InlineData("Registered Applications")]
    [InlineData("Wine")]
    [InlineData(@"Valve\Steam")]
    [InlineData("dotnet")]
    [InlineData(@"Microsoft\.NETFramework")]
    [InlineData(@"Microsoft\NET Framework Setup")]
    [InlineData(@"Microsoft\ASP.NET")]
    [InlineData(@"Microsoft\Fusion")]
    [InlineData(@"Microsoft\MSBuild")]
    [InlineData(@"Microsoft\VisualStudio")]
    [InlineData(@"Microsoft\DevDiv")]
    [InlineData(@"Microsoft\DirectX")]
    [InlineData(@"Microsoft\XNA")]
    [InlineData(@"Microsoft\Updates")]
    [InlineData(@"Microsoft\ActiveMovie")]
    [InlineData(@"Microsoft\Installer")]
    [InlineData(@"Microsoft\Multimedia")]
    [InlineData(@"Microsoft\PCHealth")]
    [InlineData(@"Microsoft\Windows Error Reporting")]
    [InlineData(@"Microsoft\SystemCertificates")]
    [InlineData(@"Microsoft\EnterpriseCertificates")]
    [InlineData(@"Microsoft\Windows")]
    [InlineData(@"Microsoft\Windows NT")]
    public void EachRowOfTheTableStays(string name)
    {
        var text = new StringBuilder();
        foreach (var view in new[] { "Software", "Software\\Wow6432Node", "SOFTWARE\\WOW6432NODE" })
        {
            foreach (var key in new[] { name, name + "\\Below", name.ToUpperInvariant() + "\\Other" })
            {
                text.Append('[').Append($"{view}\\{key}".Replace("\\", "\\\\", StringComparison.Ordinal)).Append("] 1\n\"a\"=\"b\"\n\n");
            }
        }

        var installed = Read(text.ToString());

        var file = RegistryFile.Write([new(User, installed, null), new(Machine, installed, null)], out var unread);

        Assert.Null(file);
        Assert.Equal(0, unread);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Classes2")]
    [InlineData("Orchard\\Classes")]
    [InlineData("Valve")]
    [InlineData("Valve\\Orchard")]
    [InlineData("Valve\\SteamLike")]
    [InlineData("Microsoft")]
    [InlineData("Microsoft\\Orchard")]
    [InlineData("Microsoft\\WindowsLike")]
    [InlineData("Wow6432Node\\Microsoft\\Orchard")]
    public void NamesThatOnlyLookLikeTheTablesAreTaken(string name)
    {
        var key = name.Length == 0 ? "Software" : "Software\\" + name;
        var installed = Read($"[{key.Replace("\\", "\\\\", StringComparison.Ordinal)}] 1\n\"a\"=\"b\"");

        var file = RegistryFile.Write([new(Machine, installed, null)], out _);

        Assert.Equal($"{First}\r\n[{Machine}\\{key}]\r\n\"a\"=\"b\"\r\n\r\n", Text(file));
    }

    // Windows' own branches below Microsoft are those that the template has, in either file.
    [Fact]
    public void ANameOfMicrosoftInTheTemplateStaysEverywhere()
    {
        var templateUser = Read("[Software\\\\Orchard] 1");
        var templateSystem = Read("[Software\\\\Microsoft\\\\Mill\\\\Below] 1\n\"a\"=\"a\"");
        var installed = Read(
            """
            [Software\\Microsoft\\mill] 1
            "new"="new"

            [Software\\Wow6432Node\\Microsoft\\Mill\\Other] 1
            "new"="new"

            [Software\\Microsoft\\Orchard] 1
            "new"="new"
            """);

        var file = RegistryFile.Write([new(User, installed, templateUser), new(Machine, null, templateSystem)], out _);

        Assert.Equal($"{First}\r\n[{User}\\Software\\Microsoft\\Orchard]\r\n\"new\"=\"new\"\r\n\r\n", Text(file));
    }

    [Fact]
    public void KeysOutsideSoftwareAndLinksStay()
    {
        var installed = Read(
            """
            [System\\CurrentControlSet\\Orchard] 1
            "a"="b"

            [Control Panel\\Desktop] 1
            "a"="b"

            [SoftwareLike\\Orchard] 1
            "a"="b"

            [Software\\Orchard] 1
            #link
            "SymbolicLinkValue"=hex(6):4f,00
            """);

        var file = RegistryFile.Write([new(User, installed, null)], out var unread);

        Assert.Null(file);
        Assert.Equal(0, unread);
    }

    [Theory]
    [InlineData("a key without an end")]
    [InlineData("a name without an end")]
    [InlineData("a string without an end")]
    [InlineData("something after a string")]
    [InlineData("a broken byte")]
    [InlineData("three digits")]
    [InlineData("cut off after a comma")]
    [InlineData("cut off after a backslash")]
    [InlineData("a number without digits")]
    [InlineData("a type without its colon")]
    [InlineData("a deletion")]
    [InlineData("a strange line")]
    [InlineData("a key with a line end")]
    [InlineData("a value name with a line end")]
    public void WhatCannotBeReadIsCountedAndTheRestComes(string kind)
    {
        var broken = kind switch
        {
            "a key without an end" => "[Software\\\\Broken\n\"a\"=\"1\"\n\"b\"=\"2\"",
            "a name without an end" => "\"broken=1",
            "a string without an end" => "\"a\"=\"open",
            "something after a string" => "\"a\"=\"x\"y",
            "a broken byte" => "\"a\"=hex:0g",
            "three digits" => "\"a\"=hex:001",
            "cut off after a comma" => "\"a\"=hex:01,",
            "cut off after a backslash" => "\"a\"=hex:01,\\\n",
            "a number without digits" => "\"a\"=dword:",
            "a type without its colon" => "\"a\"=str(2)\"x\"",
            "a deletion" => "\"a\"=-",
            "a strange line" => "what is this",
            "a key with a line end" => $"[Software\\\\Bad{Slash}nKey] 1\n\"a\"=\"1\"",
            _ => $"\"a{Slash}nb\"=\"1\"",
        };
        var installed = Read("[Software\\\\Orchard] 1\n\"good\"=\"yes\"\n" + broken);

        var file = RegistryFile.Write([new(User, installed, null)], out var unread);

        Assert.Equal(1, unread);
        Assert.Equal($"{First}\r\n[{User}\\Software\\Orchard]\r\n\"good\"=\"yes\"\r\n\r\n", Text(file));
    }

    [Fact]
    public void NothingNewGivesNoFile()
    {
        const string Keys = "[Software\\\\Orchard] 1\n\"a\"=\"b\"\n\n[Software\\\\Orchard\\\\Empty] 1\n";

        var same = RegistryFile.Write([new(User, Read(Keys), Read(Keys))], out var unread);
        var none = RegistryFile.Write([new(User, null, Read(Keys)), new(Machine, Read(string.Empty), null)], out var other);

        Assert.Null(same);
        Assert.Null(none);
        Assert.Equal((0, 0), (unread, other));
    }

    private static RegistryAdditions Read(string sections)
    {
        var read = RegistryAdditions.TryRead(Encoding.UTF8.GetBytes("WINE REGISTRY Version 2\n" + sections + "\n"));
        Assert.NotNull(read);
        return read;
    }

    // The bytes of a .reg file with a text, character by character: a lone surrogate stays what it is.
    private static byte[] Bytes(string text) => [0xFF, 0xFE, .. MemoryMarshal.AsBytes(text.AsSpan())];

    private static string Text(byte[]? file)
    {
        Assert.NotNull(file);
        Assert.Equal([0xFF, 0xFE], file.Take(2));
        return Encoding.Unicode.GetString(file, 2, file.Length - 2);
    }
}
