// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// S7.1.5: the app manifest's text read with SteamKit2's own key-value parser, which is the
// closest stand-in for Valve's client that the tests have.
public sealed class AppManifestParserTests
{
    [Fact]
    public void SteamKit2sParserFindsEveryFieldOfOurText()
    {
        var manifest = new AppManifest(
            4_100_000_100,
            "Lantern \"Test\" App \\ \u706F\u7B3C\ttab\nline",
            "Lantern Test App",
            12345,
            "schinese",
            UpdateNeeded: true,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            987_654_321,
            [new AppManifestDepot(4_100_000_101, 111, 600), new AppManifestDepot(4_100_000_102, ulong.MaxValue, 387)]);

        var root = KeyValue.LoadFromString(AppManifestText.Write(manifest));

        Assert.NotNull(root);
        Assert.Equal("AppState", root.Name);
        Assert.Equal(4_100_000_100u, root["appid"].AsUnsignedInteger());
        Assert.Equal(1u, root["Universe"].AsUnsignedInteger());
        Assert.Equal(manifest.Name, root["name"].AsString());
        Assert.Equal(6u, root["StateFlags"].AsUnsignedInteger());
        Assert.Equal("Lantern Test App", root["installdir"].AsString());
        Assert.Equal(1_700_000_000L, root["LastUpdated"].AsLong());
        Assert.Equal(987_654_321UL, root["SizeOnDisk"].AsUnsignedLong());
        Assert.Equal(12345u, root["buildid"].AsUnsignedInteger());
        Assert.Equal("schinese", root["UserConfig"]["language"].AsString());
        Assert.Equal("schinese", root["MountedConfig"]["language"].AsString());

        var depots = root["InstalledDepots"];
        Assert.Equal(2, depots.Children.Count);
        Assert.Equal(111UL, depots["4100000101"]["manifest"].AsUnsignedLong());
        Assert.Equal(600UL, depots["4100000101"]["size"].AsUnsignedLong());
        Assert.Equal(ulong.MaxValue, depots["4100000102"]["manifest"].AsUnsignedLong());
        Assert.Equal(387UL, depots["4100000102"]["size"].AsUnsignedLong());
    }

    [Fact]
    public void OurReaderTakesWhatSteamKit2sWriterWrites()
    {
        var root = new KeyValue("AppState");
        root.Children.Add(new KeyValue("appid", "4100000100"));
        root.Children.Add(new KeyValue("name", "Lantern \"Test\" App"));
        root.Children.Add(new KeyValue("installdir", "Lantern Test App"));
        root.Children.Add(new KeyValue("StateFlags", "4"));
        using var stream = new MemoryStream();
        root.SaveToStream(stream, asBinary: false);

        Assert.True(AppManifestText.TryRead(System.Text.Encoding.UTF8.GetString(stream.ToArray()), out var read));
        Assert.Equal(4_100_000_100u, read.AppId);
        Assert.Equal("Lantern \"Test\" App", read.Name);
        Assert.False(read.UpdateNeeded);
    }
}
