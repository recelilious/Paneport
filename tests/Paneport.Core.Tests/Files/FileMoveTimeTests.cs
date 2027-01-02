// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.30: a file that the file manager moves into an added title's folder from elsewhere gets the time of the
// move, because an export of the saves tells what was written there from what the title came with by that time.
public sealed class FileMoveTimeTests : IDisposable
{
    private const FilePlaceKind Added = FilePlaceKind.AddedTitle;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    // The title came at a time long before any run of the tests, and what lies there is older still.
    private static readonly DateTimeOffset s_came = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_old = s_came.AddYears(-1);

    private readonly FileWorkspace _workspace = new();
    private readonly string _title;

    public FileMoveTimeTests()
    {
        _title = _workspace.AddAddedTitle();
        _workspace.Uses.Keep(TitleId.Local("lantern"), s_came);
        Old(_title, "lantern.exe");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task AMoveIntoAnAddedTitleFromElsewhereGetsTheTimeOfTheMove()
    {
        Old(_workspace.Imported, "slot.sav");
        Old(_workspace.Imported, "pack/deep/other.sav");
        Old(_workspace.Imported, "mod/new.sav");
        Old(_workspace.Imported, "config.ini");
        Old(_title, "mod/kept.dat");
        Old(_title, "config.ini");
        var manager = _workspace.Manager();

        await MoveAsync(manager, Imported, Added, ["slot.sav", "pack", "mod", "config.ini"]);

        foreach (var moved in (string[])["slot.sav", "pack/deep/other.sav", "mod/new.sav", "config.ini"])
        {
            Assert.True(File.GetLastWriteTimeUtc(At(_title, moved)) > s_came.UtcDateTime, moved);
        }

        Assert.Equal(s_old.UtcDateTime, File.GetLastWriteTimeUtc(At(_title, "mod/kept.dat")));
        var written = Assert.Single(await manager.ListWrittenAsync(null, Token));
        Assert.Equal(
            ["config.ini", "mod/new.sav", "pack/deep/other.sav", "slot.sav"],
            written.Entries.Where(entry => entry.Kind == PrefixEntryKind.File).Select(entry => entry.Path));
    }

    [Fact]
    public async Task AMoveWithinAnAddedTitleKeepsTheTime()
    {
        Old(_title, "data/slot.sav");
        Old(_title, "saves/other.sav");
        var manager = _workspace.Manager();

        await MoveAsync(manager, Added, Added, ["data/slot.sav"], into: "saves");

        Assert.Equal(s_old.UtcDateTime, File.GetLastWriteTimeUtc(At(_title, "saves/slot.sav")));
    }

    [Fact]
    public async Task AMoveOutOfItKeepsTheTime()
    {
        Old(_title, "saves/slot.sav");
        var manager = _workspace.Manager();

        await MoveAsync(manager, Added, Imported, ["saves"]);

        Assert.Equal(s_old.UtcDateTime, File.GetLastWriteTimeUtc(At(_workspace.Imported, "saves/slot.sav")));
    }

    [Fact]
    public async Task AMoveWhoseTimeCannotBeSetIsDoneAllTheSame()
    {
        Old(_workspace.Imported, "pack/one.sav");
        Old(_workspace.Imported, "pack/two.sav");
        var asked = 0;
        var manager = _workspace.Manager(new FailingOps(beforeDate: () =>
        {
            if (++asked == 1)
            {
                throw new UnauthorizedAccessException("The time could not be set.");
            }
        }));

        await MoveAsync(manager, Imported, Added, ["pack"]);

        Assert.Equal(s_old.UtcDateTime, File.GetLastWriteTimeUtc(At(_title, "pack/one.sav")));
        Assert.True(File.GetLastWriteTimeUtc(At(_title, "pack/two.sav")) > s_came.UtcDateTime);
        Assert.Contains(_workspace.Log.Lines, line => line.Message == "A moved file keeps its old time: UnauthorizedAccessException.");
    }

    private static void Old(string root, string relative) => Date(Write(root, relative), s_old);

    // Moves entries of one folder of a place into a folder of another, as the file manager's page does.
    private async Task MoveAsync(
        FileManager manager, FilePlaceKind from, FilePlaceKind to, string[] items, string into = "")
    {
        var locations = new List<FileLocation>();
        foreach (var item in items)
        {
            locations.Add(await LocationAsync(manager, from, item));
        }

        var plan = await manager.PlanMoveAsync(locations, await LocationAsync(manager, to, into), Token);
        Assert.Null(plan.Refusal);
        var result = await manager.RunAsync(plan, FileAnswer.Replace, null, Token);
        Assert.Null(result.Refusal);
        Assert.False(File.Exists(At(from == Added ? _title : _workspace.Imported, items[0])));
    }
}
