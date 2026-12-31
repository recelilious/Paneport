// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using Paneport.Core.Downloads;
using Paneport.Core.Steam;
using Paneport.Steam.SteamKit;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// S7.1.3: the adapter copies SteamKit2's file flags into the manifest's own entries, and keeps the
// parts of their names.
public sealed class SteamKitContentTests
{
    [Theory]
    [InlineData(EDepotFileFlag.Symlink, true, false)]
    [InlineData(EDepotFileFlag.UserConfig, false, true)]
    [InlineData(EDepotFileFlag.VersionedUserConfig, false, true)]
    [InlineData(EDepotFileFlag.Executable | EDepotFileFlag.ReadOnly, false, false)]
    [InlineData(EDepotFileFlag.Symlink | EDepotFileFlag.UserConfig, true, true)]
    public void TheFileFlagsGiveLinksAndUserConfiguration(EDepotFileFlag flags, bool link, bool userConfig)
    {
        var manifest = ManifestOf(4_100_000_111, 4_100_000_000_111, File("data/a.bin", flags));

        var file = Assert.Single(SteamKitContent.Copy(4_100_000_111, 4_100_000_000_111, manifest).Files);

        Assert.Equal(link, file.IsLink);
        Assert.Equal(userConfig, file.IsUserConfig);
        Assert.False(file.IsDirectory);
    }

    [Theory]
    [InlineData(EDepotFileFlag.CustomExecutable, true)]
    [InlineData(EDepotFileFlag.CustomExecutable | EDepotFileFlag.Executable, true)]
    [InlineData(EDepotFileFlag.Executable | EDepotFileFlag.Encrypted, false)]
    public void AManifestSaysWhetherOneOfItsFilesHasTheFlagOfCeg(EDepotFileFlag flags, bool marked)
    {
        var manifest = ManifestOf(1, 2, File("data/a.bin", EDepotFileFlag.Executable), File("game.exe", flags));

        Assert.Equal(marked, SteamKitContent.Copy(1, 2, manifest).HasCustomExecutable);
    }

    [Fact]
    public void AFolderKeepsItsFlagAndNoLinkOrConfigurationMark()
    {
        var manifest = ManifestOf(1, 2, File("data", EDepotFileFlag.Directory));

        var file = Assert.Single(SteamKitContent.Copy(1, 2, manifest).Files);

        Assert.True(file.IsDirectory);
        Assert.False(file.IsLink);
        Assert.False(file.IsUserConfig);
    }

    // SteamKit2 hands a name over with the separator of the platform that read it (backslashes on
    // Windows), so a consumer takes both; the test compares what both spellings have in common.
    [Fact]
    public void FileNamesKeepTheirPartsWhateverTheSeparator()
    {
        var manifest = ManifestOf(1, 2, File("Data\\sub/a.bin", EDepotFileFlag.Executable));

        var file = Assert.Single(SteamKitContent.Copy(1, 2, manifest).Files);

        Assert.Equal("Data/sub/a.bin", file.Name.Replace('\\', '/'));
    }

    [Theory]
    [InlineData(1UL, 2UL, true)]
    [InlineData(9UL, 2UL, false)]
    [InlineData(1UL, 9UL, false)]
    public void AManifestOfAnotherDepotOrVersionThanTheOneAskedForIsRefused(ulong depotId, ulong manifestId, bool accepted)
    {
        var manifest = ManifestOf((uint)depotId, manifestId, File("data/a.bin", EDepotFileFlag.Executable));

        if (accepted)
        {
            Assert.Single(SteamKitContent.Copy(1, 2, manifest).Files);
        }
        else
        {
            Assert.Throws<SteamStepException>(() => SteamKitContent.Copy(1, 2, manifest));
        }
    }

    private static DepotManifest.FileData File(string name, EDepotFileFlag flags)
    {
        var constructor = typeof(DepotManifest.FileData).GetConstructor([typeof(string), typeof(byte[]), typeof(EDepotFileFlag), typeof(ulong), typeof(byte[]), typeof(string), typeof(bool), typeof(int)])
            ?? throw new InvalidOperationException("SteamKit2's FileData has no constructor from its values.");
        return (DepotManifest.FileData)constructor.Invoke([name, Array.Empty<byte>(), flags, 5UL, Array.Empty<byte>(), null, false, 0]);
    }

    // SteamKit2 makes its manifests by parsing them, so the test builds one with its files set.
    private static DepotManifest ManifestOf(uint depotId, ulong manifestId, params DepotManifest.FileData[] files)
    {
        var constructor = typeof(DepotManifest).GetConstructor(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, [])
            ?? throw new InvalidOperationException("SteamKit2's DepotManifest has no empty constructor.");
        var manifest = (DepotManifest)constructor.Invoke([]);
        var property = typeof(DepotManifest).GetProperty(nameof(DepotManifest.Files))!;
        property.GetSetMethod(nonPublic: true)!.Invoke(manifest, [files.ToList()]);
        typeof(DepotManifest).GetProperty(nameof(DepotManifest.DepotID))!.GetSetMethod(nonPublic: true)!.Invoke(manifest, [depotId]);
        typeof(DepotManifest).GetProperty(nameof(DepotManifest.ManifestGID))!.GetSetMethod(nonPublic: true)!.Invoke(manifest, [manifestId]);
        return manifest;
    }
}
