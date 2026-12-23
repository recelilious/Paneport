// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The string blocks of paneport/session.h as bytes, and the refusals before any call. Non-ASCII
// text is written as (char)0x... because tools turn backslash-u escapes into characters.
public sealed class StringBlockTests
{
    private static KeyValuePair<string, string> Variable(string name, string value) => new(name, value);

    [Fact]
    public void AnEmptyListMakesNoBlock()
    {
        Assert.Null(StringBlock.Environment([]));
        Assert.Null(StringBlock.Arguments([]));
        Assert.Null(StringBlock.Programs([], "programs"));
    }

    [Fact]
    public void TheEnvironmentBlockEndsWithAnEmptyString()
    {
        var block = StringBlock.Environment([Variable("A", "b"), Variable("WINE_X2", string.Empty)]);

        Assert.Equal("A=b\0WINE_X2=\0\0"u8.ToArray(), block);
    }

    [Fact]
    public void TheArgumentsBlockEndsWithAnEmptyString()
    {
        var block = StringBlock.Arguments(["-a", "two words"]);

        Assert.Equal("-a\0two words\0\0"u8.ToArray(), block);
    }

    [Fact]
    public void TheBlockOfProgramsEndsWithAnEmptyString()
    {
        var block = StringBlock.Programs(["crash.exe", "tools/report.exe"], "programs");

        Assert.Equal("crash.exe\0tools/report.exe\0\0"u8.ToArray(), block);
    }

    [Fact]
    public void TextIsWrittenInUtf8()
    {
        // U+00E9 is C3 A9, and U+20AC is E2 82 AC.
        var text = new string([(char)0x00E9, (char)0x20AC]);

        var environment = StringBlock.Environment([Variable("V", text)]);
        var arguments = StringBlock.Arguments([text]);

        Assert.Equal(new byte[] { 0x56, 0x3D, 0xC3, 0xA9, 0xE2, 0x82, 0xAC, 0, 0 }, environment);
        Assert.Equal(new byte[] { 0xC3, 0xA9, 0xE2, 0x82, 0xAC, 0, 0 }, arguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1A")]
    [InlineData("a")]
    [InlineData("A-B")]
    [InlineData("A=B")]
    [InlineData("A B")]
    public void AMalformedEnvironmentNameIsRefused(string name)
    {
        Assert.Throws<ArgumentException>(() => StringBlock.Environment([Variable(name, "v")]));
    }

    [Fact]
    public void ANonAsciiEnvironmentNameIsRefused()
    {
        var name = "A" + (char)0x00C9;

        Assert.Throws<ArgumentException>(() => StringBlock.Environment([Variable(name, "v")]));
    }

    [Fact]
    public void ANulInAnEnvironmentValueIsRefused()
    {
        Assert.Throws<ArgumentException>(() => StringBlock.Environment([Variable("A", "x\0y")]));
    }

    [Fact]
    public void AnEmptyArgumentIsRefused()
    {
        Assert.Throws<ArgumentException>(() => StringBlock.Arguments(["a", string.Empty]));
    }

    [Fact]
    public void ANulInAnArgumentIsRefused()
    {
        Assert.Throws<ArgumentException>(() => StringBlock.Arguments(["a\0b"]));
    }
}
