// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Files;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.Saves;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

/// <summary>
/// The deletion of the Windows files that a title has of its own, when it is removed with them
/// (<c>docs/design/runtime-ios.md</c> section 7).
/// </summary>
public sealed class PrefixRemovalTests : IDisposable
{
    private static readonly TitleId s_orchard = TitleId.Local("orchard");

    private readonly PrefixWorkspace _workspace = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Own => Path.Combine(_workspace.PrefixesFolder, "local-orchard");

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task TheOwnFilesGoAndNothingElseDoes()
    {
        var outside = Path.Combine(_workspace.Container, "outside");
        PrefixWorkspace.Write(outside, "kept.txt", "outside");
        AddPrefix("shared");
        AddPrefix("local-orchard");
        AddPrefix("local-meadow");
        AddPrefix("steam-480");
        Directory.CreateDirectory(Path.Combine(Own, "dosdevices"));

        // A prefix holds links, such as those of its drives, and what they point to has to stay.
        ImportWorkspace.LinkFolder(Path.Combine(Own, "dosdevices", "z"), outside);
        ImportWorkspace.LinkFolder(Path.Combine(Own, "drive_c", "linked"), Path.Combine(_workspace.PrefixesFolder, "shared"));
        using var installer = _workspace.Installer();

        Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));

        Assert.Equal(["local-meadow", "shared", "steam-480"], Prefixes());
        foreach (var name in Prefixes())
        {
            Assert.Equal(name, await File.ReadAllTextAsync(SaveOf(name), Token));
        }

        Assert.Equal("outside", await File.ReadAllTextAsync(Path.Combine(outside, "kept.txt"), Token));
    }

    [Fact]
    public async Task ATitleWithoutFilesOfItsOwnHasNoneToDelete()
    {
        AddPrefix("shared");
        using var installer = _workspace.Installer();

        Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));

        Assert.Equal(["shared"], Prefixes());
    }

    [Fact]
    public async Task ARenameThatFailsChangesNothing()
    {
        AddPrefix("local-orchard");
        var before = PrefixWorkspace.Tree(_workspace.PrefixesFolder);
        using var installer = _workspace.Installer(new WatchedPrefixFiles(failMove: 1));

        Assert.False(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));

        Assert.Equal(before, PrefixWorkspace.Tree(_workspace.PrefixesFolder));
    }

    [Fact]
    public async Task ItRefusesWhileASessionIsThere()
    {
        AddPrefix("local-orchard");
        var before = PrefixWorkspace.Tree(_workspace.PrefixesFolder);
        using var installer = _workspace.Installer();

        Assert.False(await installer.DeleteOwnAsync(s_orchard, static () => true, Token));

        Assert.Equal(before, PrefixWorkspace.Tree(_workspace.PrefixesFolder));
    }

    [Fact]
    public async Task ADeletionThatIsCutShortIsFinishedByTheFirstRunOfTheNextInstaller()
    {
        AddPrefix("local-orchard");
        AddPrefix("local-meadow");
        using (var installer = _workspace.Installer(CutShort()))
        {
            Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));
        }

        // The title has no files of its own any more, and what is left has no prefix's name.
        Assert.False(Directory.Exists(Own));
        var left = Assert.Single(Prefixes(), name => name != "local-meadow");
        Assert.StartsWith(".removed-", left, StringComparison.Ordinal);
        var line = Assert.Single(_workspace.Log.Lines).Message;
        Assert.Contains("are left (IOException)", line, StringComparison.Ordinal);
        Assert.DoesNotContain("orchard", line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(left, line, StringComparison.Ordinal);

        _workspace.MakeTemplate(1, new Dictionary<string, string> { ["system.reg"] = "registry" });
        using var next = _workspace.Installer();
        var result = await next.InstallAsync(PrefixNames.Shared, Token);

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.Equal(["local-meadow", "shared"], Prefixes());
    }

    [Fact]
    public async Task WhatStillCannotBeDeletedDoesNotFailTheInstall()
    {
        AddPrefix("local-orchard");
        _workspace.MakeTemplate(1, new Dictionary<string, string> { ["system.reg"] = "registry" });
        using (var installer = _workspace.Installer(CutShort()))
        {
            Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));
        }

        using var next = _workspace.Installer(CutShort());
        var result = await next.InstallAsync(PrefixNames.Shared, Token);

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.Equal(2, Prefixes().Count);
    }

    [Fact]
    public async Task ADeletionWaitsForARunOfTheInstaller()
    {
        AddPrefix("local-orchard");
        _workspace.MakeTemplate(1, new Dictionary<string, string> { ["system.reg"] = "registry" });
        var copies = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var files = new WatchedPrefixFiles(beforeCopy: _ =>
        {
            copies.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        });
        using var installer = _workspace.Installer(files);
        var install = installer.InstallAsync(PrefixNames.Shared, Token);
        await copies.Task.WaitAsync(Token);

        var deletion = installer.DeleteOwnAsync(s_orchard, static () => false, Token);

        Assert.True(installer.DeletionWaited);
        Assert.False(deletion.IsCompleted);
        Assert.True(Directory.Exists(Own));
        release.Set();
        Assert.True(await deletion);
        Assert.Equal(PrefixInstallOutcome.Installed, (await install).Outcome);
        Assert.False(Directory.Exists(Own));
    }

    [Fact]
    public async Task TheFileManagerDoesNotShowWhatIsStillBeingDeleted()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        workspace.AddDrive("local-orchard");
        using var installer = new PrefixInstaller(
            workspace.Container, _workspace.Template, CutShort(), _workspace.Marks, _workspace.Log);
        Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));
        Assert.Equal(2, Directory.GetDirectories(workspace.PathOf(StorageLayout.Prefixes)).Length);
        using var manager = workspace.Manager();

        var places = await manager.PlacesAsync(Token);

        Assert.Equal(["drive/shared"], places.Where(place => place.Kind == FilePlaceKind.DriveC).Select(place => place.Id));
    }

    [Fact]
    public async Task TheExportOfTheSavesLeavesOutWhatIsStillBeingDeleted()
    {
        using var saves = new SaveWorkspace();
        saves.AddUserFiles("shared");
        saves.AddUserFiles("local-orchard");
        using var installer = saves.Prefixes.Installer(CutShort());
        Assert.True(await installer.DeleteOwnAsync(s_orchard, static () => false, Token));
        Assert.Equal(2, Directory.GetDirectories(saves.PrefixesFolder).Length);
        using var exporter = saves.Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(["shared"], result.Exports.Select(export => export.SourceName));
    }

    // The files of a deletion that stops before anything has gone, as when the system ends the app
    // in it.
    private static WatchedPrefixFiles CutShort() => new(failDelete: path =>
        Path.GetFileName(path).StartsWith(".removed-", StringComparison.Ordinal) ? new IOException("In use.") : null);

    private void AddPrefix(string name) =>
        PrefixWorkspace.Write(_workspace.PrefixesFolder, name + "/drive_c/users/paneport/slot.sav", name);

    private string SaveOf(string name) =>
        Path.Combine(_workspace.PrefixesFolder, name, "drive_c", "users", "paneport", "slot.sav");

    private List<string> Prefixes() =>
        [.. Directory.GetDirectories(_workspace.PrefixesFolder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
}
