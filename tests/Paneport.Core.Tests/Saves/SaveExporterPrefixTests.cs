// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Saves;

// S8.5.31: what an export takes of a prefix beside its user folder (docs/design/save-export.md section
// 9.6): the registry entries and three places of drive C, without what the bundle's template has.
public sealed class SaveExporterPrefixTests : IDisposable
{
    private const string Stamp = "20261115T120000Z";
    private const string Own = "local-lantern";
    private const string Public = "drive_c/users/Public/";
    private const string Data = "drive_c/ProgramData/";
    private const string Keys = "WINE REGISTRY Version 2\n\n[Software\\\\Orchard] 1\n\"level\"=\"1\"\n";

    private readonly SaveWorkspace _workspace = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task TheRegistryAndTheThreePlacesLieBesideTheUserFolder()
    {
        AddEverything("shared");
        _workspace.Write("shared", "system.reg", Keys.Replace("Orchard", "Mill", StringComparison.Ordinal));
        Directory.CreateDirectory(Path.Combine(_workspace.PrefixOf("shared"), "drive_c", "ProgramData", "Empty"));
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        var copy = Path.Combine(_workspace.SavesFolder, "shared-" + Stamp);
        Assert.Equal(
            [
                "Documents/", "Documents/slot.sav=progress", "drive_c/", "drive_c/ProgramData/", "drive_c/ProgramData/Mill/",
                "drive_c/ProgramData/Mill/profile.bin=data", "drive_c/users/", "drive_c/users/Public/",
                "drive_c/users/Public/Orchard/", "drive_c/users/Public/Orchard/save.dat=shared", "drive_c/windows/",
                "drive_c/windows/orchard.ini=ini",
                "registry.reg=Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\Software\\Orchard]\r\n"
                    + "\"level\"=\"1\"\r\n\r\n[HKEY_LOCAL_MACHINE\\Software\\Mill]\r\n\"level\"=\"1\"\r\n\r\n",
            ],
            PrefixWorkspace.Tree(copy));
        Assert.Equal((5, SaveWorkspace.SizeOf(copy)), (result.Files, result.Bytes));
        Assert.Equal(0, result.RegistryEntriesLeft);
    }

    // On the phone every prefix is a copy of the template, which keeps its empty folders with hidden files.
    [Fact]
    public async Task WhatCameWithThePrefixStays()
    {
        await Install("shared");
        _workspace.Write("shared", "drive_c/windows/win.ini", "changed by a program");
        _workspace.Write("shared", "drive_c/windows/orchard.dat", "new");
        using var exporter = _workspace.Exporter(withTemplate: true);

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(
            [
                ".paneport-keep=", "drive_c/", "drive_c/windows/", "drive_c/windows/orchard.dat=new",
                "drive_c/windows/win.ini=changed by a program",
            ],
            PrefixWorkspace.Tree(Path.Combine(_workspace.SavesFolder, Assert.Single(result.Exports).FolderName)));
    }

    [Theory]
    [InlineData("orchard.ini", true)]
    [InlineData("Orchard.cfg", true)]
    [InlineData("orchard.SAV", true)]
    [InlineData("orchard.dat", true)]
    [InlineData("orchard.dll", false)]
    [InlineData("orchard.log", false)]
    [InlineData("system32/orchard.ini", false)]
    public async Task OfWindowsOnlySettingsAndSavesDirectlyInItAreTaken(string path, bool taken)
    {
        _workspace.Write("shared", "drive_c/windows/" + path, "content");
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(taken ? 1 : 0, result.Files);
        Assert.Equal(taken, Directory.Exists(_workspace.SavesFolder));
    }

    [Theory]
    [InlineData(Data + "Steam/config/loginusers.vdf", false)]
    [InlineData(Data + "STEAM/orchard.dat", false)]
    [InlineData(Data + "package cache/setup.exe", false)]
    [InlineData(Data + "Microsoft/Windows/Start Menu/orchard.lnk", false)]
    [InlineData(Data + "MICROSOFT/netframework/orchard.dat", false)]
    [InlineData(Public + "AppData/Local/Steam/local.vdf", false)]
    [InlineData(Public + "appdata/locallow/STEAM/orchard.dat", false)]
    [InlineData(Public + "AppData/Roaming/Steam/orchard.dat", false)]
    [InlineData(Data + "SteamLike/orchard.dat", true)]
    [InlineData(Data + "Package Cached/orchard.dat", true)]
    [InlineData(Data + "Microsoft/Orchard/orchard.dat", true)]
    [InlineData(Public + "AppData/Local/Steamboat/orchard.dat", true)]
    public async Task WhatInstallersAndValvesClientKeepStays(string path, bool taken)
    {
        _workspace.Write("shared", path, "content");
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(taken ? 1 : 0, result.Files);
        Assert.Equal(taken, Directory.Exists(_workspace.SavesFolder));
    }

    [Fact]
    public async Task ANameThatTheUserFolderHasGetsANumber()
    {
        AddEverything("shared");
        _workspace.Write("shared", SaveWorkspace.User + "REGISTRY.reg", "the player's own");
        _workspace.Write("shared", SaveWorkspace.User + "Drive_C/keep.txt", "another");
        using var exporter = _workspace.Exporter();

        await exporter.ExportAsync(null, null, Token);

        var copy = Path.Combine(_workspace.SavesFolder, "shared-" + Stamp);
        Assert.Equal("the player's own", File.ReadAllText(Path.Combine(copy, "REGISTRY.reg")));
        Assert.Equal("another", File.ReadAllText(Path.Combine(copy, "Drive_C", "keep.txt")));
        Assert.Contains("Orchard", File.ReadAllText(Path.Combine(copy, "registry-2.reg")), StringComparison.Ordinal);
        Assert.Equal("ini", File.ReadAllText(Path.Combine(copy, "drive_c-2", "windows", "orchard.ini")));
    }

    [Fact]
    public async Task TheExportOfOneTitleTakesItsOwnPrefixOnly()
    {
        AddEverything("shared");
        _workspace.Write(Own, "user.reg", Keys);
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(TitleId.Local("lantern"), null, Token);
        var none = await exporter.ExportAsync(TitleId.Local("pond"), null, Token);

        Assert.Equal(Own, Assert.Single(result.Exports).SourceName);
        Assert.Empty(none.Exports);
        Assert.Equal([Own + "-" + Stamp], _workspace.SavesEntries());
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("files of Windows")]
    [InlineData("a save")]
    [InlineData("a save among the temporary files")]
    [InlineData("a registry entry")]
    public async Task APrefixWithNothingNewIsNoSourceOfOneTitle(string what)
    {
        await Install(Own);
        if (what == "a save")
        {
            _workspace.Write(Own, SaveWorkspace.User + "slot.sav", "progress");
        }
        else if (what == "a save among the temporary files")
        {
            _workspace.Write(Own, SaveWorkspace.User + "AppData/Local/Temp/Mill/slot.sav", "progress");
        }
        else if (what == "a registry entry")
        {
            _workspace.Write(Own, "user.reg", Keys + "\"new\"=\"2\"\n");
        }
        else if (what == "files of Windows")
        {
            _workspace.Write(Own, SaveWorkspace.User + "AppData/Local/Microsoft/Windows/INetCookies/index.dat", "1");
            _workspace.Write(Own, SaveWorkspace.User + "appdata/roaming/microsoft/windows/Recent/a.lnk", "2");
        }

        using var exporter = _workspace.Exporter(withTemplate: true);

        var one = await exporter.ExportAsync(TitleId.Local("lantern"), null, Token);
        var all = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(what is "nothing" or "files of Windows" ? 0 : 1, one.Exports.Count);

        // An export of everything takes the user folder as it is, with the hidden file that came with it.
        Assert.Equal(what == "files of Windows" ? 3 : what == "nothing" ? 1 : 2, all.Files);
        var folder = Path.Combine(_workspace.SavesFolder, Assert.Single(all.Exports).FolderName);
        if (what == "nothing")
        {
            Assert.Equal([".paneport-keep="], PrefixWorkspace.Tree(folder));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APrefixWithoutAUserFolderStillGivesItsRegistry(bool oneTitle)
    {
        _workspace.Write(Own, "user.reg", Keys);
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(oneTitle ? TitleId.Local("lantern") : null, null, Token);

        Assert.Equal(1, result.Files);
        Assert.Equal(
            ["registry.reg"],
            Directory.GetFileSystemEntries(Path.Combine(_workspace.SavesFolder, Own + "-" + Stamp)).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("missing", 0)]
    [InlineData("another form", 1)]
    [InlineData("a read that fails", 1)]
    public async Task ARegistryThatCannotBeReadIsCountedAndTheRestIsExported(string what, int left)
    {
        _workspace.Write("shared", "system.reg", Keys);
        if (what != "missing")
        {
            _workspace.Write("shared", "user.reg", what == "another form" ? "REGEDIT4" : Keys);
        }

        var files = new WatchedPrefixFiles(failRead: path =>
            what == "a read that fails" && path.EndsWith("user.reg", StringComparison.Ordinal) ? new IOException("private") : null);
        using var exporter = _workspace.Exporter(files);

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal((left, 1), (result.RegistryEntriesLeft, result.Files));
        var registry = File.ReadAllText(Path.Combine(_workspace.SavesFolder, "shared-" + Stamp, "registry.reg"));
        Assert.Contains("HKEY_LOCAL_MACHINE\\Software\\Orchard", registry, StringComparison.Ordinal);
        Assert.Contains(_workspace.Log.Lines, line => line.Message.EndsWith($"registry entries not read {left}).", StringComparison.Ordinal));
        Assert.Equal(
            what == "a read that fails",
            _workspace.Log.Lines.Any(line => line.Message == "A registry file could not be read: IOException."));
        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("private", StringComparison.Ordinal));
    }

    // Where there is no folder at all, the result says it too.
    [Fact]
    public async Task ARegistryThatCannotBeReadIsSaidAlsoWithNothingToExport()
    {
        _workspace.Write("shared", "user.reg", "REGEDIT4");
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal((0, 1), (result.Exports.Count, result.RegistryEntriesLeft));
    }

    [Fact]
    public async Task TheNewFilesCountForTheFreeSpace()
    {
        AddEverything("shared");
        using var exporter = _workspace.Exporter();
        var size = (await exporter.ExportAsync(null, null, Token)).Bytes;
        _workspace.FreeBytes = size + SaveExporter.SpaceMargin - 1;

        await Assert.ThrowsAsync<SaveExportException>(() => exporter.ExportAsync(null, null, Token));

        _workspace.FreeBytes++;
        Assert.Equal(size, (await exporter.ExportAsync(null, null, Token)).Bytes);
    }

    [Fact]
    public async Task APlaceThatIsALinkIsNotEntered()
    {
        var outside = Path.Combine(_workspace.Container, "outside");
        PrefixWorkspace.Write(outside, "secret.txt", "not a save");
        var users = Path.Combine(_workspace.PrefixOf("shared"), "drive_c", "users");
        Directory.CreateDirectory(users);
        Assert.True(LinkSupport.TryCreateFolderLink(Path.Combine(users, "Public"), outside));
        using var exporter = _workspace.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Empty(result.Exports);
    }

    [Fact]
    public async Task ThePrefixIsNotChanged()
    {
        await Install("shared");
        AddEverything("shared");
        var before = (SaveWorkspace.Describe(_workspace.PrefixesFolder), SaveWorkspace.Describe(_workspace.Prefixes.Template));
        var files = new WatchedPrefixFiles();
        using var exporter = _workspace.Exporter(files, withTemplate: true);

        await exporter.ExportAsync(null, null, Token);

        Assert.Equal(before.Item1, SaveWorkspace.Describe(_workspace.PrefixesFolder));
        Assert.Equal(before.Item2, SaveWorkspace.Describe(_workspace.Prefixes.Template));
        Assert.All(
            files.Changes,
            path => Assert.True(
                path.StartsWith(_workspace.StagingFolder, StringComparison.Ordinal)
                    || path.StartsWith(_workspace.SavesFolder, StringComparison.Ordinal),
                "A call changes something outside the staging folder and the Saves folder."));
    }

    // A file in the user folder and in each of the three places, and a registry entry.
    private void AddEverything(string prefix)
    {
        _workspace.Write(prefix, SaveWorkspace.User + "Documents/slot.sav", "progress");
        _workspace.Write(prefix, Public + "Orchard/save.dat", "shared");
        _workspace.Write(prefix, Data + "Mill/profile.bin", "data");
        _workspace.Write(prefix, "drive_c/windows/orchard.ini", "ini");
        _workspace.Write(prefix, "user.reg", Keys);
    }

    // A prefix that the installer made from a template with a little of each place.
    private async Task Install(string prefix)
    {
        _workspace.Prefixes.MakeTemplate(
            1,
            new Dictionary<string, string>
            {
                [SaveWorkspace.User + ".paneport-keep"] = string.Empty,
                [Public + "Desktop/.paneport-keep"] = string.Empty,
                [Data + "Mill/.paneport-keep"] = string.Empty,
                ["drive_c/windows/win.ini"] = "as it came",
                ["drive_c/windows/system.ini"] = "as it came",
                ["system.reg"] = Keys,
                ["user.reg"] = Keys,
            });
        using var installer = _workspace.Prefixes.Installer();
        await installer.InstallAsync(prefix, Token);
    }
}
