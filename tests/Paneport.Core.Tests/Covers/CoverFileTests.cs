// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Covers;
using Xunit;

namespace Paneport.Core.Tests.Covers;

/// <summary>Which texts are taken as the name of a cover's file.</summary>
public sealed class CoverFileTests
{
    private const string Digits = "0123456789abcdef0123456789abcdef01234567";

    [Theory]
    [InlineData("library_600x900_2x.jpg")]
    [InlineData("library_600x900.png")]
    [InlineData(Digits + "/library_600x900_schinese_2x.jpg")]
    public void TakesAPlainNameAlsoInAFolderOfDigits(string name) => Assert.True(CoverFile.IsName(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../cover.jpg")]
    [InlineData("folder\\cover.jpg")]
    [InlineData(Digits + "\\cover.jpg")]
    [InlineData(Digits + "/" + Digits + "/cover.jpg")]
    [InlineData("0123456789abcdef0123456789abcdef0123456/cover.jpg")]
    [InlineData(Digits + "8/cover.jpg")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567/cover.jpg")]
    [InlineData("a cover.jpg")]
    [InlineData("cover.jpg?t=1")]
    [InlineData("cover.jpg\n")]
    [InlineData("cover")]
    [InlineData("cover.gif")]
    [InlineData("cover.jpeg")]
    public void RefusesEverythingElse(string? name) => Assert.False(CoverFile.IsName(name));

    [Fact]
    public void TheNameHasAtMost64CharactersBeforeTheExtension()
    {
        Assert.True(CoverFile.IsName(new string('a', 64) + ".jpg"));
        Assert.False(CoverFile.IsName(new string('a', 65) + ".jpg"));
    }
}
