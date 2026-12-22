// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.2: every rule of the pin table reader has its own failing case, and each refuses the whole table.
public sealed class ClientPinReaderTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string LibraryPin = $$"""{"file":"steamclient64.dll","size":7,"sha256":"{{Hash}}"}""";
    private const string Library = $"\"library\":{LibraryPin},\"unpackedListSha256\":\"{Hash}\"";

    private static ClientPinReadResult Read(string json) => ClientPinReader.Read(Encoding.UTF8.GetBytes(json));

    private static string Table(
        string schema = "1",
        string server = "\"https://example.com/\"",
        string id = "\"b1\"",
        string file = "\"f.vz\"",
        string size = "10",
        string sha = $"\"{Hash}\"",
        string library = LibraryPin,
        string list = $"\"{Hash}\"") =>
        $$"""{"schema":{{schema}},"updateServer":{{server}},"builds":[{"id":{{id}},"packages":[{"file":{{file}},"size":{{size}},"sha256":{{sha}}}],"library":{{library}},"unpackedListSha256":{{list}}}]}""";

    private static void AssertRefused(string json)
    {
        var result = Read(json);

        Assert.False(result.IsLoaded);
        Assert.Null(result.Table);
        Assert.False(string.IsNullOrWhiteSpace(result.Problem));
        Assert.Empty(result.TableOrEmpty.Builds);
    }

    [Fact]
    public void ValidTableIsRead()
    {
        var result = Read(Table());

        Assert.True(result.IsLoaded, result.Problem);
        var build = Assert.Single(result.Table!.Builds);
        Assert.Equal("b1", build.Id);
        var package = Assert.Single(build.Packages);
        Assert.Equal(new ClientPackagePin("f.vz", 10, Hash), package);
        Assert.Equal("https://example.com/", result.Table.UpdateServer.AbsoluteUri);
    }

    [Fact]
    public void TableWithNoBuildIsRead() =>
        Assert.True(Read("""{"schema":1,"updateServer":"https://example.com/","builds":[]}""").IsLoaded);

    [Theory]
    [InlineData("""{"updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":2,"updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":0,"updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":"1","updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":1.5,"updateServer":"https://example.com/","builds":[]}""")]
    public void UnknownOrMissingSchemaRefusesTheTable(string json) => AssertRefused(json);

    [Theory]
    [InlineData("\"http://example.com/\"")]
    [InlineData("\"example.com/\"")]
    [InlineData("\"/relative/\"")]
    [InlineData("\"https://example.com/?a=b\"")]
    [InlineData("\"https://example.com/?\"")]
    [InlineData("\"https://example.com/#x\"")]
    // User information with no name, so that no line holds an e-mail address.
    [InlineData("\"https://:@example.com/\"")]
    [InlineData("\"https://example.com\"")]
    [InlineData("\"ftp://example.com/\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    [InlineData("5")]
    public void BadUpdateServerRefusesTheTable(string server) => AssertRefused(Table(server: server));

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"..\"")]
    [InlineData("\".\"")]
    [InlineData("\"a/b\"")]
    [InlineData("\"a\\\\b\"")]
    [InlineData("\"a b\"")]
    [InlineData("\"b\\u00e9\"")]
    [InlineData("null")]
    public void BadBuildIdRefusesTheTable(string id) => AssertRefused(Table(id: id));

    [Fact]
    public void TooLongBuildIdRefusesTheTable() => AssertRefused(Table(id: $"\"{new string('a', 129)}\""));

    [Fact]
    public void DuplicateBuildIdRefusesTheTable() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[],{{Library}}},{"id":"b","packages":[],{{Library}}}]}""");

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"..\"")]
    [InlineData("\"...\"")]
    [InlineData("\"a/b\"")]
    [InlineData("\"..\\\\x\"")]
    [InlineData("\"a?b\"")]
    [InlineData("\"a:b\"")]
    [InlineData("\"caf\\u00e9\"")]
    [InlineData("5")]
    public void BadFileNameRefusesTheTable(string file) => AssertRefused(Table(file: file));

    [Fact]
    public void DuplicateFileNameInOneBuildRefusesTheTable() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[{"file":"f","size":1,"sha256":"{{Hash}}"},{"file":"f","size":2,"sha256":"{{Hash}}"}],{{Library}}}]}""");

    [Fact]
    public void SameFileNameInTwoBuildsIsAllowed() => Assert.True(Read(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"a","packages":[{"file":"f","size":1,"sha256":"{{Hash}}"}],{{Library}}},{"id":"b","packages":[{"file":"f","size":1,"sha256":"{{Hash}}"}],{{Library}}}]}""").IsLoaded);

    [Theory]
    [InlineData("\"a.partial\"")]
    [InlineData("\"a.PARTIAL\"")]
    [InlineData("\"a.Partial\"")]
    public void FileNameEndingInPartialRefusesTheTable(string file) => AssertRefused(Table(file: file));

    [Fact]
    public void BuildIdEndingInPartialRefusesTheTable() => AssertRefused(Table(id: "\"b.partial\""));

    [Fact]
    public void BuildIdsThatDifferOnlyInCaseRefuseTheTable() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"Build","packages":[],{{Library}}},{"id":"build","packages":[],{{Library}}}]}""");

    [Fact]
    public void FileNamesThatDifferOnlyInCaseRefuseTheTable() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[{"file":"File.vz","size":1,"sha256":"{{Hash}}"},{"file":"file.VZ","size":2,"sha256":"{{Hash}}"}],{{Library}}}]}""");

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1073741825")]
    [InlineData("1.5")]
    [InlineData("\"10\"")]
    [InlineData("99999999999999999999")]
    [InlineData("null")]
    public void BadSizeRefusesTheTable(string size) => AssertRefused(Table(size: size));

    [Theory]
    [InlineData("1")]
    [InlineData("1073741824")]
    public void SizeAtTheBoundsIsAccepted(string size) => Assert.True(Read(Table(size: size)).IsLoaded);

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef\"")]
    [InlineData("\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde\"")]
    [InlineData("\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeff\"")]
    [InlineData("\"g123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\"")]
    [InlineData("null")]
    public void BadHashRefusesTheTable(string sha) => AssertRefused(Table(sha: sha));

    [Theory]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[],"extra":1}""")]
    [InlineData($$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[],{{Library}},"note":"x"}]}""")]
    [InlineData("""{"schema":1,"schema":1,"updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[],"builds":[]}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/"}""")]
    [InlineData("""{"schema":1,"builds":[]}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":{}}""")]
    [InlineData($$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b",{{Library}}}]}""")]
    [InlineData($$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"packages":[],{{Library}}}]}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[5]}""")]
    [InlineData($$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[{"file":"f","size":1}],{{Library}}}]}""")]
    [InlineData($$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[{"file":"f","size":1,"sha256":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef","extra":0}],{{Library}}}]}""")]
    public void UnknownDuplicateOrMissingPropertiesRefuseTheTable(string json) => AssertRefused(json);

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[],}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[]} x""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[]}{}""")]
    [InlineData("""{"schema":1, /* c */ "updateServer":"https://example.com/","builds":[]}""")]
    [InlineData("""{"schema":1,"updateServer":"https://example.com/","builds":[]} // c""")]
    public void BrokenJsonRefusesTheTable(string json) => AssertRefused(json);

    [Fact]
    public void LibraryPinIsRead() => Assert.Equal(
        new ClientLibraryPin("steamclient64.dll", 7, Hash),
        Assert.Single(Read(Table()).Table!.Builds).Unpacked!.Library);

    [Fact]
    public void TheHashOfTheUnpackedListIsReadAndABuildOfTheFileIsNoCandidate()
    {
        var build = Assert.Single(Read(Table()).Table!.Builds);

        Assert.Equal(Hash, build.Unpacked!.ListSha256);
        Assert.False(build.IsCandidate);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("\"\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef\"")]
    [InlineData($"\"{Hash}\",\"unpackedListSha256\":\"{Hash}\"")]
    public void ABadHashOfTheUnpackedListRefusesTheTable(string list) => AssertRefused(Table(list: list));

    [Theory]
    [InlineData($$""" "id":"b","packages":[],"library":{{LibraryPin}} """)]
    [InlineData($$""" "id":"b","packages":[],"unpackedListSha256":"{{Hash}}" """)]
    public void ABuildThatLacksOneOfTheTwoUnpackedPinsRefusesTheTable(string members) => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{ {{members}} }]}""");

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("\"steamclient64.dll\"")]
    [InlineData("{}")]
    [InlineData($$"""{"size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"steamclient64.dll","sha256":"{{Hash}}"}""")]
    [InlineData("""{"file":"steamclient64.dll","size":7}""")]
    [InlineData($$"""{"file":"steamclient64.dll","size":7,"sha256":"{{Hash}}","extra":0}""")]
    [InlineData($$"""{"file":"steamclient64.dll","size":7,"size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"steamclient64.dll","size":0,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"steamclient64.dll","size":1073741825,"sha256":"{{Hash}}"}""")]
    [InlineData("""{"file":"steamclient64.dll","size":7,"sha256":"abc"}""")]
    [InlineData($$"""{"file":"steamclient.dll","size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"SteamClient64.dll","size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"bin/steamclient64.dll","size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"../steamclient64.dll","size":7,"sha256":"{{Hash}}"}""")]
    [InlineData($$"""{"file":"","size":7,"sha256":"{{Hash}}"}""")]
    [InlineData("""{"file":null,"size":7,"sha256":"abc"}""")]
    public void BadLibraryPinRefusesTheTable(string library)
    {
        AssertRefused(Table(library: library));

        Assert.Contains("library", Read(Table(library: library)).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildWithoutALibraryPinRefusesTheTable()
    {
        const string Json = """{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[]}]}""";

        AssertRefused(Json);

        Assert.Contains("library", Read(Json).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void LibraryPinnedTwiceRefusesTheTable() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[],{{Library}},{{Library}}}]}""");

    [Fact]
    public void OneBuildWithoutALibraryPinRefusesTheOtherBuildsToo() => AssertRefused(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"a","packages":[],{{Library}}},{"id":"b","packages":[]}]}""");

    [Fact]
    public void ByteOrderMarkRefusesTheTable()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Table())).ToArray();

        Assert.False(ClientPinReader.Read(bytes).IsLoaded);
    }

    [Fact]
    public void ShippedFileIsEmbeddedAndMatchesTheFileInTheRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "guest", "dockhost", "client-pins.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var onDisk = File.ReadAllBytes(Path.Combine(directory.FullName, "src", "guest", "dockhost", "client-pins.json"));
        var fromFile = ClientPinReader.Read(onDisk);
        var shipped = ClientPins.LoadShipped();

        Assert.True(fromFile.IsLoaded, fromFile.Problem);
        Assert.True(shipped.IsLoaded, shipped.Problem);
        Assert.Equal(fromFile.Table!.UpdateServer, shipped.Table!.UpdateServer);
        Assert.Equal(fromFile.Table.Builds.Count, shipped.Table.Builds.Count);
    }
}
