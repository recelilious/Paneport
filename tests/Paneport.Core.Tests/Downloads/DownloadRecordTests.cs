// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Steam;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2: download.json (section 8) reads back as written; another format or damage reads as null.
public sealed class DownloadRecordTests
{
    private static DownloadRecord Sample() => new()
    {
        AppId = 4_100_000_100,
        Name = "Lantern Test App",
        InstallFolder = "Lantern Test",
        BuildId = 123456,
        Language = "english",
        Depots =
        [
            new DownloadDepot(new DepotVersion(4_100_000_100, 4_100_000_101, 9_000_000_000_000_000_001), 5_000_000_000),
            new DownloadDepot(new DepotVersion(4_100_000_100, 4_100_000_102, 77), 12),
        ],
        Kind = DownloadKind.Update,
        StartedByUser = true,
        StartedUtc = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero),
        Order = 4_000_000_000_000,
        State = DownloadState.Failed,
        Reason = DownloadStopReason.NoSpace,
        Phase = DownloadPhase.Committing,
    };

    [Fact]
    public void ARecordReadsBackAsItWasWritten()
    {
        var read = DownloadRecord.Parse(Sample().ToBytes());

        Assert.NotNull(read);
        Assert.Equal(4_100_000_100u, read.AppId);
        Assert.Equal("Lantern Test App", read.Name);
        Assert.Equal("Lantern Test", read.InstallFolder);
        Assert.Equal(123456ul, read.BuildId);
        Assert.Equal("english", read.Language);
        Assert.Equal(DownloadKind.Update, read.Kind);
        Assert.True(read.StartedByUser);
        Assert.Equal(Sample().StartedUtc, read.StartedUtc);
        Assert.Equal(Sample().StartedUtc, read.Clone().StartedUtc);
        Assert.Equal(4_000_000_000_000, read.Order);
        Assert.Equal(DownloadState.Failed, read.State);
        Assert.Equal(DownloadStopReason.NoSpace, read.Reason);
        Assert.Equal(DownloadPhase.Committing, read.Phase);
        Assert.Equal(2, read.Depots.Count);
        Assert.Equal(new DepotVersion(4_100_000_100, 4_100_000_101, 9_000_000_000_000_000_001), read.Depots[0].Version);
        Assert.Equal(5_000_000_000ul, read.Depots[0].Size);
    }

    [Fact]
    public void TheNotedFlagsAndWhatSteamSaidSurviveAndAreCopied()
    {
        var record = Sample();
        record.Depots[0].CustomExecutable = true;
        record.Depots[1].CustomExecutable = false;
        record.SteamFacts = Facts(Option(description: "Play")) with { Keys = new(SteamKeyState.Found, SteamKeyState.NotFound, SteamKeyState.NotRead) };

        var read = DownloadRecord.Parse(record.Clone().ToBytes())!.Clone();

        Assert.Equal([true, false], read.Depots.Select(depot => depot.CustomExecutable));
        Assert.Equal(record.SteamFacts.Keys, read.SteamFacts!.Keys);
        Assert.Equal("Play", Assert.Single(read.SteamFacts.Launch).Description);
    }

    // What an older version wrote has neither member, and what it reads of a newer file it skips.
    [Fact]
    public void ARecordWithoutTheNewMembersReadsAndAnUnknownMemberIsSkipped()
    {
        var text = Encoding.UTF8.GetString(Sample().ToBytes());
        Assert.DoesNotContain("customExecutable", text, StringComparison.Ordinal);
        Assert.DoesNotContain("steamFacts", text, StringComparison.Ordinal);

        var newer = text.Replace("\"format\": 1", "\"format\": 1, \"laterMember\": { \"a\": [1] }", StringComparison.Ordinal);
        var read = DownloadRecord.Parse(Encoding.UTF8.GetBytes(newer));

        Assert.NotNull(read);
        Assert.Null(read.SteamFacts);
        Assert.All(read.Depots, depot => Assert.Null(depot.CustomExecutable));
    }

    [Fact]
    public void FactsThatAreNotWholeAreDroppedAndTheRecordStays()
    {
        var text = Encoding.UTF8.GetString(Sample().ToBytes()).Replace("\"format\": 1", "\"format\": 1, \"steamFacts\": {}", StringComparison.Ordinal);

        var read = DownloadRecord.Parse(Encoding.UTF8.GetBytes(text));

        Assert.NotNull(read);
        Assert.Null(read.SteamFacts);
    }

    // A state that a later build adds must not cost the download and what it has staged.
    [Theory]
    [InlineData("\"cegPublicKey\": \"Found\"", "\"cegPublicKey\": \"Maybe\"")]
    [InlineData("\"missingToken\": false", "\"missingToken\": \"perhaps\"")]
    [InlineData("\"steamFacts\": {", "\"steamFacts\": 5, \"laterMember\": {")]
    public void FactsThatThisBuildCannotReadAreDroppedAndTheRecordStays(string from, string to)
    {
        var record = Sample();
        record.SteamFacts = Facts(Option()) with { Keys = new(SteamKeyState.Found, SteamKeyState.NotFound, SteamKeyState.NotFound) };
        var text = Encoding.UTF8.GetString(record.ToBytes());
        Assert.Contains(from, text, StringComparison.Ordinal);

        var read = DownloadRecord.Parse(Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal)));

        Assert.NotNull(read);
        Assert.Null(read.SteamFacts);
        Assert.Equal(2, read.Depots.Count);
        Assert.Equal(DownloadPhase.Committing, read.Phase);
    }

    [Fact]
    public void TheFileHoldsTheNamesOfTheStatesAndNoPath()
    {
        var text = Encoding.UTF8.GetString(Sample().ToBytes());

        Assert.Contains("\"state\": \"Failed\"", text, StringComparison.Ordinal);
        Assert.Contains("\"phase\": \"Committing\"", text, StringComparison.Ordinal);
        Assert.Contains("\"format\": 1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherFormatReadsAsNull()
    {
        var text = Encoding.UTF8.GetString(Sample().ToBytes()).Replace("\"format\": 1", "\"format\": 2", StringComparison.Ordinal);

        Assert.Null(DownloadRecord.Parse(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void EveryTruncationOfARecordReadsAsNull()
    {
        var bytes = Sample().ToBytes();

        for (var length = 0; length < bytes.Length - 2; length++)
        {
            Assert.Null(DownloadRecord.Parse(bytes.AsSpan(0, length)));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"format\":1,\"state\":\"Exploding\"}")]
    [InlineData("{\"format\":1,\"state\":7}")]
    [InlineData("{\"format\":1,\"appId\":\"x\"}")]
    [InlineData("{\"format\":1,\"appId\":-1}")]
    [InlineData("{\"format\":1,\"depots\":null}")]
    [InlineData("{\"format\":1,\"depots\":[null]}")]
    [InlineData("{\"format\":1,\"name\":null}")]
    [InlineData("{\"format\":1,\"depots\":{}}")]
    public void DamagedOrUnknownContentReadsAsNull(string text) =>
        Assert.Null(DownloadRecord.Parse(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void AMinimalRecordOfTheRightFormatReads()
    {
        var read = DownloadRecord.Parse("""{"format":1,"appId":5}"""u8);

        Assert.NotNull(read);
        Assert.Equal(5u, read.AppId);
        Assert.Equal(DownloadState.Queued, read.State);
        Assert.Null(read.StartedUtc);
    }
}
