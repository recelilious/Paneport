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

    private static ClientFileList? Read(string files, string head = "\"schema\":1,\"build\":\"b\"") =>
        ClientFileList.TryParse(Encoding.UTF8.GetBytes($$"""{{{head}},"packages":["{{Hash}}"],"files":[{{files}}]}"""));

    private static string Entry(string path = "a.dll", string size = "1", string hash = Hash, string package = "p.zip") =>
        $$"""{"path":"{{path}}","size":{{size}},"sha256":"{{hash}}","package":"{{package}}"}""";

    [Fact]
    public void AListIsReadBackAsItWasWritten()
    {
        var list = new ClientFileList("b", [Hash], [new ClientFile("b/c.dll", 2, Hash, "q.zip"), new ClientFile("a.dll", 1, Hash, "p.zip")]);

        var read = ClientFileList.TryParse(list.Write());

        Assert.NotNull(read);
        Assert.Equal("b", read.BuildId);
        Assert.Equal([Hash], read.Packages);
        Assert.Equal(list.Files.Reverse(), read.Files);
        Assert.Equal(list.Write(), read.Write());
    }

    [Theory]
    [InlineData("../up.dll")]
    [InlineData("/absolute.dll")]
    [InlineData("a\\\\b.dll")]
    [InlineData("C:/a.dll")]
    [InlineData("")]
    [InlineData("userdata/1/save.dat")]
    [InlineData("SteamApps/common/game.exe")]
    public void AnUnsafePathMakesTheListInvalid(string path)
    {
        Assert.NotNull(Read(Entry()));
        Assert.Null(Read($"{Entry()},{Entry(path)}"));
    }

    [Fact]
    public void AnyOtherProblemMakesTheListInvalid()
    {
        Assert.Null(Read($"{Entry("a.dll")},{Entry("A.dll")}"));
        Assert.Null(Read(Entry(size: "-1")));
        Assert.Null(Read(Entry(size: "\"1\"")));
        Assert.Null(Read(Entry(hash: "abc")));
        Assert.Null(Read(Entry(package: "../p.zip")));
        Assert.Null(Read("{}"));
        Assert.Null(Read("5"));
        Assert.Null(Read(Entry(), "\"schema\":2,\"build\":\"b\""));
        Assert.Null(Read(Entry(), "\"schema\":1"));
        Assert.Null(ClientFileList.TryParse([]));
        Assert.Null(ClientFileList.TryParse("[]"u8.ToArray()));
    }
}
