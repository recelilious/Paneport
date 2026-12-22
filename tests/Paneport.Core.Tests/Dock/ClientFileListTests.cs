// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.3: files are deleted by the paths of the kept list, so a list with a problem counts as no list.
public sealed class ClientFileListTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Other = "1123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Head = $"paneport-unpacked-files 1\nbuild b\npackage {Hash} p.zip\n";

    private static ClientFileList? Read(string text) => ClientFileList.TryParse(Encoding.UTF8.GetBytes(text));

    private static string Entry(string path = "a.dll", string size = "1", string hash = Hash, string kind = "program", string package = "p.zip") =>
        $"file {hash} {size} {kind} {package} {path}\n";

    // The pinned SHA-256 of a list depends on every byte, so the form is written out here once.
    [Fact]
    public void AListIsWrittenInOneFixedFormAndReadBack()
    {
        var list = new ClientFileList(
            "b",
            [new ClientPackageMark(Other, "z.zip"), new ClientPackageMark(Hash, "p.zip")],
            [
                new ClientFile("b/c d.dll", 2, Hash, true, "z.zip"),
                new ClientFile("a.txt", 1000, Other, false, "p.zip"),
                new ClientFile("B+'é.dll", 0, Hash, false, "p.zip"),
            ]);

        var bytes = list.Write();

        Assert.Equal(
            $"paneport-unpacked-files 1\nbuild b\npackage {Other} z.zip\npackage {Hash} p.zip\n"
            + $"file {Hash} 0 data p.zip B+'é.dll\nfile {Other} 1000 data p.zip a.txt\nfile {Hash} 2 program z.zip b/c d.dll\n",
            Encoding.UTF8.GetString(bytes));
        var read = ClientFileList.TryParse(bytes);
        Assert.NotNull(read);
        Assert.Equal("b", read.BuildId);
        Assert.Equal(list.Packages, read.Packages);
        Assert.Equal(list.Files.OrderBy(file => file.Path, StringComparer.Ordinal), read.Files);
        Assert.Equal(bytes, read.Write());
    }

    [Theory]
    [InlineData("../up.dll")]
    [InlineData("/absolute.dll")]
    [InlineData("b\\c.dll")]
    [InlineData("C:/a.dll")]
    [InlineData("")]
    [InlineData("userdata/1/save.dat")]
    [InlineData("SteamApps/common/game.exe")]
    [InlineData("link?")]
    public void AnUnsafePathMakesTheListInvalid(string path)
    {
        Assert.NotNull(Read(Head + Entry("A") + Entry("zz")));
        Assert.Null(Read(Head + Entry("!") + Entry(path)));
        Assert.Null(Read(Head + Entry(path)));
    }

    [Fact]
    public void AnyOtherProblemMakesTheListInvalid()
    {
        Assert.NotNull(Read(Head));
        Assert.Null(Read(Head + Entry("A.dll") + Entry("a.dll")));
        Assert.Null(Read(Head + Entry("b.dll") + Entry("a.dll")));
        Assert.Null(Read(Head + Entry(size: "-1")));
        Assert.Null(Read(Head + Entry(size: "01")));
        Assert.Null(Read(Head + Entry(size: "99999999999999999999")));
        Assert.Null(Read(Head + Entry(hash: "abc")));
        Assert.Null(Read(Head + Entry(kind: "other")));
        Assert.Null(Read(Head + Entry(package: "../p.zip")));
        Assert.Null(Read(Head + Entry()[..^1]));
        Assert.Null(Read(Head + Entry() + "\n"));
        Assert.Null(Read(Head.Replace("\n", "\r\n", StringComparison.Ordinal)));
        Assert.Null(Read("\uFEFF" + Head));
        Assert.Null(Read(Head.Replace("files 1", "files 2", StringComparison.Ordinal)));
        Assert.Null(Read(Head.Replace("build b", "build ../b", StringComparison.Ordinal)));
        Assert.Null(Read(Head.Replace("build b\n", string.Empty, StringComparison.Ordinal)));
        Assert.Null(Read("paneport-unpacked-files 1\n"));
        Assert.Null(ClientFileList.TryParse([]));
        Assert.Null(ClientFileList.TryParse([.. Encoding.UTF8.GetBytes(Head), 0xFF, (byte)'\n']));
    }

    // The list's own pin does not say that it belongs to the build's other pins; this comparison does.
    [Fact]
    public void AListMatchesOnlyTheBuildThePackagesAndTheLibraryThatItCameFrom()
    {
        var library = new ClientLibraryPin(ClientLibraryPin.RequiredFile, 5, Hash);
        var build = new ClientBuildPin("b", [new ClientPackagePin("p.zip", 9, Hash), new ClientPackagePin("q.zip", 9, Other)], library, Hash);
        var file = new ClientFile("SteamClient64.dll", 5, Hash, true, "p.zip");
        var list = ClientFileList.Of(build, [file]);

        Assert.True(list.Matches(build, library));
        Assert.False(new ClientFileList("B", list.Packages, list.Files).Matches(build, library));
        Assert.False(new ClientFileList("b", [list.Packages[0]], list.Files).Matches(build, library));
        Assert.False(new ClientFileList("b", [list.Packages[1], list.Packages[0]], list.Files).Matches(build, library));
        Assert.False(new ClientFileList("b", [list.Packages[0], list.Packages[1] with { Sha256 = Hash }], list.Files).Matches(build, library));
        Assert.False(list.Matches(build, library with { Size = 6 }));
        Assert.False(list.Matches(build, library with { Sha256 = Other }));
        Assert.False(ClientFileList.Of(build, [file with { Path = "bin/steamclient64.dll" }]).Matches(build, library));
        Assert.False(ClientFileList.Of(build, []).Matches(build, library));
    }
}
