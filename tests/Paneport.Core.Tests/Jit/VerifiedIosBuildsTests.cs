// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using Paneport.Core.Jit;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Jit;

// S3.0.1: the list of verified iOS builds (C-0006 section 6) is read as strictly as the repository
// check reads it, and a list that does not read counts as empty.
public sealed class VerifiedIosBuildsTests
{
    private const string OneBuild = """
        {
          "schemaVersion": 1,
          "builds": [
            {
              "iosVersion": "26.1",
              "iosBuild": "23B85",
              "deviceModel": "iPhone18,1",
              "evidence": ["docs/evidence/2026-12-01-l3-jit.md"]
            }
          ]
        }
        """;

    [Fact]
    public void AValidListIsReadAndFoundByBuild()
    {
        var builds = Parse(OneBuild);

        var entry = Assert.Single(builds.Entries);
        Assert.Equal("26.1", entry.IosVersion);
        Assert.Equal("iPhone18,1", entry.DeviceModel);
        Assert.Equal(["docs/evidence/2026-12-01-l3-jit.md"], entry.Evidence);
        Assert.True(builds.IsVerified("23B85"));
        Assert.False(builds.IsVerified("23B86"));
        Assert.False(builds.IsVerified("23b85"));
        Assert.False(builds.IsVerified(string.Empty));
    }

    [Fact]
    public void AnEmptyListVerifiesNothing()
    {
        var builds = Parse("""{ "schemaVersion": 1, "builds": [] }""");

        Assert.Empty(builds.Entries);
        Assert.False(builds.IsVerified("23B85"));
    }

    // The file that the app ships is the repository's own, which the bundle carries.
    [Fact]
    public void TheRepositorysOwnListReads()
    {
        var path = CompatTestFiles.Repository("compat", "ios-builds.json");

        var builds = VerifiedIosBuilds.Load(path, new RecordingLog());

        Assert.NotNull(builds);
        Assert.All(builds.Entries, entry => Assert.True(builds.IsVerified(entry.IosBuild)));
    }

    [Fact]
    public void TheRepositorysOwnListIsNotMistakenForAMissingOne()
    {
        var log = new RecordingLog();

        _ = VerifiedIosBuilds.Load(CompatTestFiles.Repository("compat", "ios-builds.json"), log);

        Assert.Empty(log.Lines);
    }

    [Fact]
    public void AMissingFileCountsAsEmptyAndIsLoggedByType()
    {
        var log = new RecordingLog();
        var path = Path.Combine(AppContext.BaseDirectory, "no-such-folder", "ios-builds.json");

        var builds = VerifiedIosBuilds.Load(path, log);

        Assert.Same(VerifiedIosBuilds.Empty, builds);
        var line = Assert.Single(log.Lines);
        Assert.Contains(nameof(DirectoryNotFoundException), line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("no-such-folder", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMalformedFileCountsAsEmptyAndIsLoggedByType()
    {
        var log = new RecordingLog();
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "ios-builds.json");
        File.WriteAllText(path, "{ not json");

        var builds = VerifiedIosBuilds.Load(path, log);

        Assert.Same(VerifiedIosBuilds.Empty, builds);
        var line = Assert.Single(log.Lines);
        Assert.Contains(nameof(JsonException), line.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 1 }""", "a missing builds member")]
    [InlineData("""{ "builds": [] }""", "a missing schema version")]
    [InlineData("""{ "schemaVersion": 2, "builds": [] }""", "another schema version")]
    [InlineData("""{ "schemaVersion": 1, "builds": [], "extra": 1 }""", "an unknown member")]
    [InlineData("""{ "schemaVersion": 1, "schemaVersion": 1, "builds": [] }""", "a duplicate member")]
    [InlineData("""{ "schemaVersion": 1, "builds": [], "builds": [] }""", "a duplicate builds member")]
    [InlineData("""{ "schemaVersion": 1, "builds": [] } // note""", "a trailing comment")]
    [InlineData("""{ /* note */ "schemaVersion": 1, "builds": [] }""", "a block comment")]
    [InlineData("""{ "schemaVersion": 1, "builds": [], }""", "a trailing comma")]
    [InlineData("""{ "schemaVersion": 1, "builds": null }""", "a null list")]
    [InlineData("""{ "schemaVersion": 1, "builds": [null] }""", "a null entry")]
    [InlineData("""{ "schemaVersion": 1, "builds": [{ "iosVersion": "26.1", "iosBuild": "23B85", "deviceModel": "iPhone18,1" }] }""", "an entry without evidence")]
    [InlineData("""{ "schemaVersion": 1, "builds": [{ "iosVersion": "26.1", "iosBuild": null, "deviceModel": "iPhone18,1", "evidence": [] }] }""", "a null build")]
    [InlineData("""{ "schemaVersion": 1, "builds": [{ "iosVersion": "26.1", "iosBuild": "", "deviceModel": "iPhone18,1", "evidence": [] }] }""", "an empty build")]
    [InlineData("""{ "schemaVersion": 1, "builds": [{ "iosVersion": "26.1", "iosBuild": "23B85", "deviceModel": "iPhone18,1", "evidence": [], "extra": true }] }""", "an unknown member of an entry")]
    [InlineData("""{ "schemaVersion": 1, "builds": [{ "iosVersion": "26.1", "iosBuild": 23, "deviceModel": "iPhone18,1", "evidence": [] }] }""", "a build that is not text")]
    [InlineData("""[]""", "a list at the root")]
    [InlineData("""null""", "a null document")]
    [InlineData("", "an empty file")]
    public void AListThatBreaksTheSchemaIsRefused(string json, string reason)
    {
        Assert.True(
            Record.Exception(() => VerifiedIosBuilds.Parse(Encoding.UTF8.GetBytes(json))) is JsonException,
            $"The list with {reason} should be refused with a JsonException.");
    }

    [Fact]
    public void ARefusedListCountsAsEmptyThroughLoad()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "ios-builds.json");
        File.WriteAllText(path, """{ "schemaVersion": 1, "builds": [], "extra": 1 }""");

        Assert.Same(VerifiedIosBuilds.Empty, VerifiedIosBuilds.Load(path, new RecordingLog()));
    }

    private static VerifiedIosBuilds Parse(string json) => VerifiedIosBuilds.Parse(Encoding.UTF8.GetBytes(json));
}
