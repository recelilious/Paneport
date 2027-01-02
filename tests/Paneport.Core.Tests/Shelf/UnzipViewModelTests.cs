// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Tests.Files;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>
/// The page that unpacks a zip of the Import folder, over the real file manager (<c>docs/design/receiving.md</c>
/// section 8).
/// </summary>
public sealed class UnzipViewModelTests : IDisposable
{
    private const string Name = "Orchard.zip";

    private static readonly byte[] s_zip = FileWorkspace.Zip(
        ("Orchard/game.exe", "a"), ("Orchard/data/a.bin", "bb"), ("Orchard/data/b.bin", "ccc"));

    private readonly FileWorkspace _workspace = new();
    private readonly FakeUiDispatcher _dispatcher = new() { KeepsAwaits = true };
    private readonly FakeUserDefaultsStore _defaults = new();
    private readonly FakeUiThread _ui;
    private int _closed;

    public UnzipViewModelTests()
    {
        _ui = new FakeUiThread(_dispatcher);
        File.WriteAllBytes(Zip, s_zip);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Zip => FileWorkspace.At(_workspace.Imported, Name);

    private string Folder => FileWorkspace.At(_workspace.Imported, "Orchard");

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public void TheButtonUnpacksAndTheZipGoesOnceItsFolderIsWhole()
    {
        using var files = _workspace.Manager();
        var page = Show(files);

        Assert.Equal((UnzipStep.Ready, "Unpacked, it takes 6 B."), (page.Step, page.Text));
        Assert.Equal((UnzipTexts.UnzipAndGoOn, UnzipTexts.ZipGoes), (page.Button!.Text, page.Note));
        Assert.True(File.Exists(Zip));

        Press(page.Button);
        _ui.RunUntil(() => page.Folder is not null, Token);

        Assert.Equal(Folder, page.Folder);
        Assert.Equal("bb", File.ReadAllText(FileWorkspace.At(Folder, "data/a.bin")));
        Assert.Equal([Folder], Directory.GetFileSystemEntries(_workspace.Imported));
        Assert.Empty(_workspace.StagingEntries());
    }

    // Names in an old zip are written in the code page of the language that the programs run in.
    [Fact]
    public void TheNamesFollowTheLanguageOfThePrograms()
    {
        var name = new string([(char)0x6E38, (char)0x620F]);
        File.WriteAllBytes(
            Zip, FileWorkspace.Zip(CodePagesEncodingProvider.Instance.GetEncoding(936), (name + "/game.exe", "a")));
        _defaults.Saved = UserDefaults.Empty with { Play = new PlaySettings { Locale = "zh-CN" } };
        using var files = _workspace.Manager();
        var page = Show(files);

        Press(page.Button!);
        _ui.RunUntil(() => page.Folder is not null, Token);

        Assert.True(File.Exists(FileWorkspace.At(_workspace.Imported, name + "/game.exe")));
    }

    [Fact]
    public void TooLittleRoomIsSaidBeforeAnythingIsWritten()
    {
        _workspace.FreeBytes = FileManager.SpaceMargin + 1;
        using var files = _workspace.Manager();
        var page = Show(files);

        Assert.Equal((UnzipStep.NoRoom, UnzipTexts.NoRoom("5 B")), (page.Step, page.Text));
        Assert.Equal((CommonTexts.TryAgain, string.Empty), (page.Button!.Text, page.Note));

        // The player made some.
        _workspace.FreeBytes = FileManager.SpaceMargin + 6;
        Press(page.Button);
        _ui.RunUntil(() => page.Step == UnzipStep.Ready, Token);

        // And it is gone again as the button is tapped.
        _workspace.FreeBytes = 0;
        Press(page.Button!);
        _ui.RunUntil(() => page.Step == UnzipStep.NoRoom, Token);
        Assert.Equal([Zip], Directory.GetFileSystemEntries(_workspace.Imported));
    }

    [Fact]
    public void WhileItUnpacksThePageStaysAndACancelLeavesTheZipAsItWas()
    {
        using var goOn = new ManualResetEventSlim();

        // The second file says that the first one is there, and the third one waits.
        var ops = new FailingOps(beforeCopy: count => Assert.True(count < 3 || goOn.Wait(TimeSpan.FromSeconds(20), Token)));
        using var files = _workspace.Manager(ops);
        var page = Show(files);
        Press(page.Button!);
        _ui.RunUntil(() => page.Progress > 0, Token);

        Assert.Equal((UnzipStep.Unpacking, true, UnzipTexts.Unpacking), (page.Step, page.IsUnpacking, page.Text));
        Assert.Equal(("1 B of 6 B", string.Empty), (page.ProgressText, page.Note));
        Press(page.LeaveCommand);
        Assert.Equal(0, _closed);

        Assert.Equal(CommonTexts.Cancel, page.Button!.Text);
        Press(page.Button);
        goOn.Set();
        _ui.RunUntil(() => page.Step == UnzipStep.Ready, Token);

        Assert.Equal([Zip], Directory.GetFileSystemEntries(_workspace.Imported));
        Assert.Empty(_workspace.StagingEntries());
        Assert.Equal((0, string.Empty, null), (page.Progress, page.ProgressText, page.Folder));
        Press(page.LeaveCommand);
        Assert.Equal(1, _closed);
    }

    // The shelf went away with its sheet.
    [Fact]
    public void AHiddenPageStopsUnpackingAndSaysNothingMore()
    {
        using var goOn = new ManualResetEventSlim();
        var ops = new FailingOps(beforeCopy: _ => Assert.True(goOn.Wait(TimeSpan.FromSeconds(20), Token)));
        using var files = _workspace.Manager(ops);
        var page = Show(files);
        Press(page.Button!);
        var running = page.UnpackCommand.ExecutionTask!;

        Press(new RelayCommand(page.NotifyHidden));
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        goOn.Set();
        _ui.RunUntil(() => running.IsCompleted && _dispatcher.Pending == 0, Token);

        Assert.Empty(changed);
        Assert.Equal([Zip], Directory.GetFileSystemEntries(_workspace.Imported));
    }

    [Fact]
    public void AZipThatCannotBeReadIsRefusedUntilAnotherOneIsThere()
    {
        File.WriteAllText(Zip, "no zip");
        using var files = _workspace.Manager();
        var page = Show(files);

        Assert.Equal(UnzipStep.Refused, page.Step);
        Assert.NotEmpty(page.Text);
        Assert.Equal((CommonTexts.TryAgain, string.Empty), (page.Button!.Text, page.Note));

        File.WriteAllBytes(Zip, s_zip);
        Press(page.Button);
        _ui.RunUntil(() => page.Step == UnzipStep.Ready, Token);
    }

    // The second rename of a run puts the folder into its place, and the fourth begins the deletion of the zip.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void TheZipIsOnlyDeletedAfterItsFolderAndMayStay(int failing)
    {
        using var files = _workspace.Manager(new FailingOps(failMoves: [failing]));
        var page = Show(files);

        Press(page.Button!);
        _ui.RunUntil(() => page.Step == UnzipStep.Refused || page.Folder is not null, Token);

        Assert.True(File.Exists(Zip));
        Assert.Equal(failing == 4, Directory.Exists(Folder));
        Assert.Equal(failing == 4 ? Folder : null, page.Folder);
    }

    private UnzipViewModel Show(FileManager files)
    {
        var page = new UnzipViewModel(
            Name, new UnzipServices(files, _defaults, _dispatcher), new RelayCommand(() => _closed++), _workspace.Log);
        Assert.Equal((UnzipStep.Reading, UnzipTexts.Reading, null), (page.Step, page.Text, page.Button));
        Press(new RelayCommand(page.NotifyShown));
        _ui.RunUntil(() => page.Step != UnzipStep.Reading, Token);
        return page;
    }

    private void Press(ShelfMenuItem button) => Press(button.Command);

    private void Press(System.Windows.Input.ICommand command) => _ = _ui.Begin(() =>
    {
        command.Execute(null);
        return Task.CompletedTask;
    });
}
