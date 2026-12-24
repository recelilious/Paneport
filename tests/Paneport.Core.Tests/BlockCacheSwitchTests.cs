// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// The switch of the device test flavor for FEX's cache of blocks (tests/device/BlockCacheSwitch.cs).
public sealed class BlockCacheSwitchTests
{
    [Fact]
    public async Task ItIsOffUntilTheTesterTurnsItOn()
    {
        using var prefix = new TempFolder();
        var cache = new BlockCacheSwitch(prefix.Path);
        var page = cache.CreatePage(new RecordingLog());

        Assert.Empty(cache.SessionVariables);
        Assert.Equal("Off for a session that starts now. No files.", page.Result);

        await RunAsync(page, "Turn on");

        Assert.Equal(
            [new("FEX_DISKCACHE", "1"), new("FEX_DISKCACHEPATH", "C:/paneport-block-cache/")],
            cache.SessionVariables);
        Assert.Equal("On for a session that starts now. No files.", page.Result);

        await RunAsync(page, "Turn off");

        Assert.Empty(cache.SessionVariables);
    }

    [Fact]
    public async Task ItCountsAndDeletesOnlyTheCachesFiles()
    {
        using var prefix = new TempFolder();
        var drive = Path.Combine(prefix.Path, "drive_c");
        var folder = Path.Combine(drive, "paneport-block-cache", "machine");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "blocks"), new byte[300], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(folder, "index"), new byte[45], TestContext.Current.CancellationToken);
        var other = Path.Combine(drive, "other");
        await File.WriteAllBytesAsync(other, new byte[1], TestContext.Current.CancellationToken);
        var page = new BlockCacheSwitch(prefix.Path).CreatePage(new RecordingLog());

        await RunAsync(page, "Show the files");

        Assert.Equal("Off for a session that starts now. Files: 2, with 345 bytes.", page.Result);

        await RunAsync(page, "Delete the files");

        Assert.Equal("Off for a session that starts now. No files.", page.Result);
        Assert.True(File.Exists(other));
    }

    private static Task RunAsync(DeveloperToolViewModel page, string label) =>
        page.RunCommand.ExecuteAsync(page.Actions.Single(action => action.Label == label));

    private sealed class TempFolder : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("paneport-block-cache-");

        public string Path => _directory.FullName;

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
