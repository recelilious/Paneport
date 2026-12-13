// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3: the rules of docs/design/library-and-downloads.md section 9 for the paths of manifests and
// for the name of the install folder.
public sealed class InstallPathTests
{
    private static readonly string s_ae = ((char)0xE9).ToString();

    [Theory]
    [InlineData("a.bin", "a.bin")]
    [InlineData("Data\\a.bin", "Data/a.bin")]
    [InlineData("Data/sub\\a.bin", "Data/sub/a.bin")]
    [InlineData(".hidden", ".hidden")]
    [InlineData("a b\\c d.txt", "a b/c d.txt")]
    [InlineData("com10", "com10")]
    [InlineData("console.log", "console.log")]
    [InlineData("auxiliary", "auxiliary")]
    [InlineData("file.name.v2.tar.gz", "file.name.v2.tar.gz")]
    public void APlainRelativePathIsAccepted(string name, string expected)
    {
        Assert.True(InstallPath.TryParse(name, out var path));
        Assert.Equal(expected, path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("../a")]
    [InlineData("a/../b")]
    [InlineData("a\\..\\b")]
    [InlineData("a/./b")]
    [InlineData("/a")]
    [InlineData("\\a")]
    [InlineData("\\\\" + "server\\share\\a")]
    [InlineData("//server/share/a")]
    [InlineData("C:")]
    [InlineData("C:\\a")]
    [InlineData("C:a")]
    [InlineData("a/C:")]
    [InlineData("a//b")]
    [InlineData("a/")]
    [InlineData("a\\")]
    [InlineData("a.")]
    [InlineData("a ")]
    [InlineData("a./b")]
    [InlineData("a/b.")]
    [InlineData("a/b ")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a\"b")]
    [InlineData("a|b")]
    [InlineData("a?b")]
    [InlineData("a*b")]
    [InlineData("file.txt:stream")]
    public void APathThatCouldLeaveTheFolderOrBreakAFileSystemIsRefused(string name) =>
        Assert.False(InstallPath.TryParse(name, out _));

    [Theory]
    [InlineData("CON")]
    [InlineData("con")]
    [InlineData("PRN")]
    [InlineData("AUX")]
    [InlineData("NUL")]
    [InlineData("nul.txt")]
    [InlineData("Aux.tar.gz")]
    [InlineData("COM1")]
    [InlineData("com9.log")]
    [InlineData("LPT1")]
    [InlineData("lpt9.txt")]
    [InlineData("data/COM3")]
    [InlineData("NUL .txt")]
    [InlineData("CONIN$")]
    public void AReservedDeviceNameIsRefusedWithOrWithoutAnExtension(string name) =>
        Assert.False(InstallPath.TryParse(name, out _));

    [Fact]
    public void AControlCharacterIsRefused()
    {
        Assert.False(InstallPath.TryParse("a" + (char)0 + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)9 + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)10 + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)0x7F + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)0x85 + "b", out _));
    }

    [Fact]
    public void InvalidUnicodeIsRefused()
    {
        Assert.False(InstallPath.TryParse("a" + (char)0xD800 + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)0xDC00 + "b", out _));
        Assert.False(InstallPath.TryParse("a" + (char)0xD800, out _));
        Assert.True(InstallPath.TryParse("a" + (char)0xD83D + (char)0xDE00 + "b", out _));
    }

    [Fact]
    public void APartIsLimitedTo255BytesOfUtf8()
    {
        Assert.True(InstallPath.TryParse(new string('a', 255), out _));
        Assert.False(InstallPath.TryParse(new string('a', 256), out _));
        Assert.True(InstallPath.TryParse(string.Concat(Enumerable.Repeat(s_ae, 127)), out _));
        Assert.False(InstallPath.TryParse(string.Concat(Enumerable.Repeat(s_ae, 128)), out _));
        Assert.True(InstallPath.TryParse(new string('a', 255) + "/" + new string('b', 255), out _));
    }

    [Fact]
    public void AVeryLongPathIsRefused() =>
        Assert.False(InstallPath.TryParse(string.Join('/', Enumerable.Repeat("abcdefgh", 200)), out _));

    [Theory]
    [InlineData("Lantern Test App", true)]
    [InlineData("game-1.2", true)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData("C:", false)]
    [InlineData("aux", false)]
    [InlineData("name.", false)]
    public void TheInstallFolderIsOnePlainName(string name, bool expected) =>
        Assert.Equal(expected, InstallPath.IsFolderName(name));
}
