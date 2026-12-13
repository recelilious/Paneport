// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.5: the app manifest's text byte for byte, round trips, and a reader that takes more than
// the writer gives and never throws on content.
public sealed class AppManifestTextTests
{
    private const string Expected =
        "\"AppState\"\n"
        + "{\n"
        + "\t\"appid\"\t\t\"4100000100\"\n"
        + "\t\"Universe\"\t\t\"1\"\n"
        + "\t\"name\"\t\t\"Lantern Test App\"\n"
        + "\t\"StateFlags\"\t\t\"6\"\n"
        + "\t\"installdir\"\t\t\"Lantern Test App\"\n"
        + "\t\"LastUpdated\"\t\t\"1700000000\"\n"
        + "\t\"SizeOnDisk\"\t\t\"987654321\"\n"
        + "\t\"buildid\"\t\t\"12345\"\n"
        + "\t\"InstalledDepots\"\n"
        + "\t{\n"
        + "\t\t\"4100000101\"\n"
        + "\t\t{\n"
        + "\t\t\t\"manifest\"\t\t\"111\"\n"
        + "\t\t\t\"size\"\t\t\"600\"\n"
        + "\t\t}\n"
        + "\t\t\"4100000102\"\n"
        + "\t\t{\n"
        + "\t\t\t\"manifest\"\t\t\"222\"\n"
        + "\t\t\t\"size\"\t\t\"387\"\n"
        + "\t\t}\n"
        + "\t}\n"
        + "\t\"UserConfig\"\n"
        + "\t{\n"
        + "\t\t\"language\"\t\t\"schinese\"\n"
        + "\t}\n"
        + "\t\"MountedConfig\"\n"
        + "\t{\n"
        + "\t\t\"language\"\t\t\"schinese\"\n"
        + "\t}\n"
        + "}\n";

    [Fact]
    public void TheWriterGivesTheExpectedTextByteForByte() =>
        Assert.Equal(Expected, AppManifestText.Write(Sample()));

    [Fact]
    public void TheStateFlagIs4WhenNoUpdateIsNeeded() =>
        Assert.Contains("\"StateFlags\"\t\t\"4\"\n", AppManifestText.Write(Sample() with { UpdateNeeded = false }), StringComparison.Ordinal);

    [Fact]
    public void ThereIsNoOwnerAndNoCarriageReturn()
    {
        var text = AppManifestText.Write(Sample());

        Assert.DoesNotContain("LastOwner", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);
    }

    [Fact]
    public void TheTextReadsBackToTheSameManifest()
    {
        Assert.True(AppManifestText.TryRead(Expected, out var read));

        var sample = Sample();
        Assert.Equal(sample.AppId, read.AppId);
        Assert.Equal(sample.Name, read.Name);
        Assert.Equal(sample.InstallFolder, read.InstallFolder);
        Assert.Equal(sample.BuildId, read.BuildId);
        Assert.Equal(sample.Language, read.Language);
        Assert.Equal(sample.UpdateNeeded, read.UpdateNeeded);
        Assert.Equal(sample.LastUpdated, read.LastUpdated);
        Assert.Equal(sample.SizeOnDisk, read.SizeOnDisk);
        Assert.Equal(sample.Depots, read.Depots);
    }

    [Theory]
    [InlineData("Say \"hello\"")]
    [InlineData("C:\\Games\\Lantern")]
    [InlineData("a\\\"b\\\\")]
    [InlineData("two\tparts")]
    [InlineData("two\nlines")]
    [InlineData("\u706F\u7B3C\u6D4B\u8BD5\u5E94\u7528")]
    [InlineData("mixed \u706F \"quoted\" \\ and \t tab")]
    [InlineData("")]
    public void NamesSurviveAWriteAndARead(string name)
    {
        var manifest = Sample() with { Name = name, InstallFolder = "Folder " + name + "x" };

        Assert.True(AppManifestText.TryRead(AppManifestText.Write(manifest), out var read));
        Assert.Equal(manifest.Name, read.Name);
        Assert.Equal(manifest.InstallFolder, read.InstallFolder);
    }

    [Fact]
    public void AManifestWithoutDepotsRoundTrips()
    {
        var manifest = Sample() with { Depots = [], UpdateNeeded = false, Language = "english" };

        Assert.True(AppManifestText.TryRead(AppManifestText.Write(manifest), out var read));
        Assert.Empty(read.Depots);
        Assert.False(read.UpdateNeeded);
        Assert.Equal("english", read.Language);
    }

    [Fact]
    public void LargeNumbersRoundTrip()
    {
        var manifest = Sample() with
        {
            AppId = uint.MaxValue,
            BuildId = uint.MaxValue,
            SizeOnDisk = ulong.MaxValue,
            Depots = [new AppManifestDepot(uint.MaxValue, ulong.MaxValue, ulong.MaxValue)],
        };

        Assert.True(AppManifestText.TryRead(AppManifestText.Write(manifest), out var read));
        Assert.Equal(manifest.AppId, read.AppId);
        Assert.Equal(manifest.SizeOnDisk, read.SizeOnDisk);
        Assert.Equal(manifest.Depots, read.Depots);
    }

    [Fact]
    public void ControlCharactersOtherThanNewlineAndTabAreDroppedWhenWriting()
    {
        var manifest = Sample() with { Name = "A\u0000B\rC\u001BD\u007FE\nF\tG" };

        var text = AppManifestText.Write(manifest);

        Assert.Contains("\"name\"\t\t\"ABCDE\\nF\\tG\"\n", text, StringComparison.Ordinal);
        Assert.True(AppManifestText.TryRead(text, out var read));
        Assert.Equal("ABCDE\nF\tG", read.Name);
    }

    [Fact]
    public void TheReaderTakesOtherFieldsOrderCaseCommentsUnquotedTokensAndCarriageReturns()
    {
        const string Text =
            "// a comment\r\n"
            + "\"APPSTATE\"\r\n{\r\n"
            + "  // another\r\n"
            + "  \"LastOwner\" \"1234\"\r\n"
            + "  \"BUILDID\" 77\r\n"
            + "  \"SizeOnDisk\" \"5\"\r\n"
            + "  \"installdir\" Folder\r\n"
            + "  \"StateFlags\" \"4\"\r\n"
            + "  \"AppId\" \"4100000100\"\r\n"
            + "  \"AutoUpdateBehavior\" \"0\"\r\n"
            + "  \"MountedConfig\" { \"language\" \"french\" }\r\n"
            + "  \"installeddepots\" { \"4100000101\" { \"size\" \"9\" \"MANIFEST\" \"8\" } \"junk\" \"x\" }\r\n"
            + "}\r\n";

        Assert.True(AppManifestText.TryRead(Text, out var read));
        Assert.Equal(4_100_000_100u, read.AppId);
        Assert.Equal("Folder", read.InstallFolder);
        Assert.Equal(77u, read.BuildId);
        Assert.Equal(5UL, read.SizeOnDisk);
        Assert.False(read.UpdateNeeded);
        Assert.Equal(string.Empty, read.Name);
        Assert.Equal("french", read.Language);
        Assert.Equal([new AppManifestDepot(4_100_000_101, 8, 9)], read.Depots);
    }

    [Fact]
    public void TheReaderTakesAFlagWithMoreBitsAndSeesTheUpdateBit() =>
        Assert.True(Read("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" \"StateFlags\" \"1030\" }").UpdateNeeded);

    [Fact]
    public void ALanguageIsEnglishWhenNoneIsGiven() =>
        Assert.Equal("english", Read("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" }").Language);

    [Fact]
    public void ACommentBehindATokenEndsTheLineButASlashInAValueStays()
    {
        var read = Read("\"AppState\" { \"appid\" \"5\" // c\n \"installdir\" \"a//b\" }");

        Assert.Equal("a//b", read.InstallFolder);
    }

    [Fact]
    public void AnEscapeThatTheFormatDoesNotNameStaysAsWritten() =>
        Assert.Equal("a\\qb", Read("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" \"name\" \"a\\qb\" }").Name);

    [Fact]
    public void ABomAtTheStartIsSkipped() =>
        Assert.Equal(5u, Read("\uFEFF\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" }").AppId);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"AppState\"")]
    [InlineData("\"AppState\" {")]
    [InlineData("\"AppState\" { \"appid\" }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" } }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" ")]
    [InlineData("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\\")]
    [InlineData("{ \"appid\" \"5\" }")]
    [InlineData("\"AppState\" { { } }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" } \"dangling\"")]
    [InlineData("\"Other\" { \"appid\" \"5\" \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"appid\" \"0\" \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"appid\" \"-3\" \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"appid\" \"abc\" \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"appid\" \"4294967296\" \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" }")]
    [InlineData("\"AppState\" { \"appid\" \"5\" \"installdir\" \"\" }")]
    [InlineData("\"AppState\" { \"appid\" { } \"installdir\" \"x\" }")]
    [InlineData("\"AppState\" \"text\"")]
    public void MalformedOrIncompleteTextIsRefused(string text) =>
        Assert.False(AppManifestText.TryRead(text, out _));

    [Fact]
    public void TextCutOffAtAnyLengthNeverThrows()
    {
        // A small file: every prefix is read without an exception, and only the whole one, or
        // one that lacks just the last line end, can be a manifest.
        var text = AppManifestText.Write(Sample() with { Depots = [new AppManifestDepot(4_100_000_101, 1, 2)] });

        for (var length = 0; length < text.TrimEnd().Length; length++)
        {
            var found = AppManifestText.TryRead(text[..length], out var manifest);

            Assert.Equal(found, manifest is not null);
            Assert.False(found, $"A cut at {length} was read.");
        }

        Assert.True(AppManifestText.TryRead(text, out _));
    }

    [Fact]
    public void NestingUpToTheLimitIsReadAndDeeperNestingIsRefused()
    {
        Assert.True(AppManifestText.TryRead(Nested(AppManifestText.MaxDepth), out _));
        Assert.False(AppManifestText.TryRead(Nested(AppManifestText.MaxDepth + 1), out _));
        Assert.False(AppManifestText.TryRead(Nested(100_000), out _));
    }

    [Fact]
    public void DeepNestingThatNeverClosesIsRefusedWithoutAStackOverflow() =>
        Assert.False(AppManifestText.TryRead(Open(100_000), out _));

    [Fact]
    public void TextOverTheSizeLimitIsRefused()
    {
        var padding = new string(' ', AppManifestText.MaxLength);

        Assert.False(AppManifestText.TryRead(AppManifestText.Write(Sample()) + padding, out _));
        Assert.True(AppManifestText.TryRead(AppManifestText.Write(Sample()), out _));
    }

    [Fact]
    public void ATimeOutsideTheRangeReadsAsTheStartOf1970()
    {
        var read = Read("\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" \"LastUpdated\" \"99999999999999\" }");

        Assert.Equal(DateTimeOffset.UnixEpoch, read.LastUpdated);
    }

    [Fact]
    public void ARandomLookingTextNeverThrows()
    {
        var random = new Random(7);
        var alphabet = "\"{}\\/ \t\r\n\u0000abc01 appid installdir//".ToCharArray();
        for (var i = 0; i < 2000; i++)
        {
            var text = new string([.. Enumerable.Range(0, random.Next(0, 60)).Select(_ => alphabet[random.Next(alphabet.Length)])]);

            _ = AppManifestText.TryRead(text, out _);
        }
    }

    private static AppManifest Read(string text)
    {
        Assert.True(AppManifestText.TryRead(text, out var manifest));
        return manifest;
    }

    // An app state with that many levels of sections in all, the app state itself the first.
    private static string Nested(int levels) =>
        "\"AppState\" { \"appid\" \"5\" \"installdir\" \"x\" "
        + string.Concat(Enumerable.Repeat("\"a\" {", levels - 1))
        + string.Concat(Enumerable.Repeat("}", levels));

    private static string Open(int levels) => Nested(levels)[..^levels];

    private static AppManifest Sample() => new(
        4_100_000_100,
        "Lantern Test App",
        "Lantern Test App",
        12345,
        "schinese",
        UpdateNeeded: true,
        DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
        987_654_321,
        [new AppManifestDepot(4_100_000_101, 111, 600), new AppManifestDepot(4_100_000_102, 222, 387)]);
}
