// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using Paneport.Core.Files;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// The three files that decide how a game connects to Steam come into the folder of a title that Steam installed by no
// way at all (C-0004 section 4, C-0007 section 5, docs/design/file-manager.md section 4). Their content is invented.
public sealed class FileSteamConnectionTests
{
    private const FilePlaceKind Steam = FilePlaceKind.SteamTitle;
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    private static readonly string[] s_names = ["steam_appid.txt", "steam_api.dll", "steam_api64.dll", "Steam_AppID.TXT", "STEAM_API64.dll"];

    // The ways in: what brings a file with a name into the folder of the title.
    private static readonly Dictionary<string, Func<FileWorkspace, FileManager, string, Task<FilePlan>>> s_ways = new(StringComparer.Ordinal)
    {
        ["a copy"] = async (workspace, manager, name) =>
        {
            Write(workspace.Imported, name);
            return await PutAsync(manager, FileWork.Copy, Imported, name, "mods");
        },
        ["a copy of a folder that holds it"] = async (workspace, manager, name) =>
        {
            Write(workspace.Imported, "pack/bin/" + name);
            return await PutAsync(manager, FileWork.Copy, Imported, "pack", string.Empty);
        },
        ["a copy of a folder over one of its name"] = async (workspace, manager, name) =>
        {
            Write(workspace.Imported, "mods/" + name);
            return await PutAsync(manager, FileWork.Copy, Imported, "mods", string.Empty);
        },
        ["a move"] = async (workspace, manager, name) =>
        {
            Write(workspace.Drive, "tool/" + name);
            return await PutAsync(manager, FileWork.Move, Drive, "tool/" + name, string.Empty);
        },
        ["a move of a folder that holds it"] = async (workspace, manager, name) =>
        {
            Write(workspace.Drive, "tool/" + name);
            return await PutAsync(manager, FileWork.Move, Drive, "tool", "mods");
        },
        ["a move within the title"] = async (workspace, manager, name) =>
        {
            Write(workspace.Game, "mods/" + name);
            return await PutAsync(manager, FileWork.Move, Steam, "mods/" + name, string.Empty);
        },
        ["an import"] = async (workspace, manager, name) =>
            await manager.PlanImportAsync([Write(workspace.Outside, name)], await LocationAsync(manager, Steam), Token),
        ["an import of a folder that holds it"] = async (workspace, manager, name) =>
        {
            Write(workspace.Outside, "pack/bin/" + name);
            return await manager.PlanImportAsync([At(workspace.Outside, "pack")], await LocationAsync(manager, Steam), Token);
        },
        ["a new name"] = async (_, manager, name) =>
            await manager.PlanRenameAsync(await LocationAsync(manager, Steam, "mods/extra.dll"), name, Token),
        ["a new name of a folder that holds it"] = async (workspace, manager, name) =>
        {
            Write(workspace.Game, "mods/" + name);
            return await manager.PlanRenameAsync(await LocationAsync(manager, Steam, "mods"), "other", Token);
        },
        ["an archive"] = async (workspace, manager, name) =>
        {
            using (var archive = ZipFile.Open(At(workspace.Game, "mods/pack.zip"), ZipArchiveMode.Create))
            {
                using var writer = new StreamWriter(archive.CreateEntry("pack/bin/" + name).Open());
                writer.Write(name);
            }

            return await manager.PlanUnzipAsync(await LocationAsync(manager, Steam, "mods/pack.zip"), null, Token);
        },
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> WaysAndNames()
    {
        var data = new TheoryData<string, string>();
        foreach (var way in s_ways.Keys)
        {
            foreach (var name in s_names)
            {
                data.Add(way, name);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(WaysAndNames))]
    public async Task NoneOfThemComesIntoASteamTitle(string way, string name)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        using var manager = workspace.Manager();
        var plan = await s_ways[way](workspace, manager, name);
        var before = Describe(workspace.Container);

        Assert.Equal(FileProblem.SteamConnection, plan.Refusal?.Problem);
        Assert.Equal(FileProblem.SteamConnection, (await manager.RunAsync(plan, FileAnswer.Replace, null, Token)).Refusal?.Problem);
        Assert.Equal(before, Describe(workspace.Container));
    }

    // One that the player had there before, or that the game brings and no manifest names.
    [Fact]
    public async Task OneThatIsThereIsNotReplacedAndTheOtherGetsANameOfItsOwn()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Game, "mods/steam_appid.txt", "old");
        Write(workspace.Imported, "steam_appid.txt", "new");
        using var manager = workspace.Manager();

        var plan = await PutAsync(manager, FileWork.Copy, Imported, "steam_appid.txt", "mods");
        Assert.Equal((null, FileProblem.SteamConnection), (plan.Refusal, plan.ReplaceRefusal?.Problem));
        Assert.Null((await manager.RunAsync(plan, FileAnswer.KeepBoth, null, Token)).Refusal);

        Assert.Equal("old", File.ReadAllText(At(workspace.Game, "mods/steam_appid.txt")));
        Assert.Equal("new", File.ReadAllText(At(workspace.Game, "mods/steam_appid 2.txt")));
    }

    [Theory]
    [InlineData(FilePlaceKind.AddedTitle)]
    [InlineData(Drive)]
    [InlineData(FilePlaceKind.Exported)]
    public async Task EveryOtherPlaceTakesThem(FilePlaceKind kind)
    {
        using var workspace = new FileWorkspace();
        workspace.AddAddedTitle();
        workspace.AddDrive();
        Array.ForEach(s_names[..3], name => Write(workspace.Imported, "pack/" + name));
        using var manager = workspace.Manager();

        var plan = await manager.PlanCopyAsync(
            [await LocationAsync(manager, Imported, "pack")], await LocationAsync(manager, kind), Token);

        Assert.Null(plan.Refusal);
        Assert.Null((await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal);
    }

    [Theory]
    [InlineData("steam_api64.dll/readme.txt")]
    [InlineData("steam_api64.dll.bak")]
    [InlineData("my_steam_appid.txt")]
    [InlineData("steam_appid.txt.old")]
    public async Task ANameThatOnlyLooksLikeOneOfThemComesIn(string file)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "pack/" + file);
        using var manager = workspace.Manager();

        var plan = await PutAsync(manager, FileWork.Copy, Imported, "pack", "mods");

        Assert.Null(plan.Refusal);
        Assert.Null((await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal);
        Assert.True(File.Exists(At(workspace.Game, "mods/pack/" + file)));
    }

    private static async Task<FilePlan> PutAsync(
        FileManager manager, FileWork work, FilePlaceKind from, string item, string folder)
    {
        FileLocation[] items = [await LocationAsync(manager, from, item)];
        var target = await LocationAsync(manager, Steam, folder);
        return work == FileWork.Move
            ? await manager.PlanMoveAsync(items, target, Token)
            : await manager.PlanCopyAsync(items, target, Token);
    }
}
