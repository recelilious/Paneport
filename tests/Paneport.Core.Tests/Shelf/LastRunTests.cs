// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The shelf's line about a last run that did not end well.</summary>
public sealed class LastRunTests : IDisposable
{
    private const string Header = """{"type":"session","format":1,"startedUtc":"2026-12-23T10:00:00Z"}""";
    private const string Active = """{"type":"app","s":0,"state":"active"}""";

    private readonly SteamGameFixture _games = new();
    private readonly ShelfFixture _fixture = new();

    public LastRunTests()
    {
        _fixture.Fakes.Games = _games.Games;
        _fixture.Added.Add(ShelfFixture.Program("orchard", "Orchard"));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Fact]
    public async Task AnOrdinaryLastRunHasNoLine()
    {
        await _fixture.ShowAsync();

        Assert.Null(_fixture.Shelf.LastRun);
    }

    [Theory]
    [InlineData(5529, "The last game did not end properly.")]
    [InlineData(5530, "The last game did not end properly. Most likely the memory ran out.")]
    public async Task ACutSessionNamesTheMemoryOnlyNearTheLimit(int footprint, string text)
    {
        // 90 % of 6144 MiB is 5529.6.
        Cut($$"""{"type":"memory","s":2,"footprintMiB":{{footprint}},"limitMiB":6144}""");

        await _fixture.ShowAsync();

        Assert.Equal(text, _fixture.Shelf.LastRun!.Text);
    }

    [Fact]
    public async Task ACrashOfPaneportComesFirstAndIsToldOnce()
    {
        Cut();
        var files = new FakeFileSystem();
        files.SetContent("/caches/crash-record.bin", CrashRecordBytes.Build(signal: 11, test: false));
        _fixture.Fakes.CrashRecords = new CrashRecordStore("/caches", files, _fixture.Fakes.Log);
        await _fixture.Fakes.CrashRecords.ReadAtLaunchAsync(Token);

        await _fixture.ShowAsync();

        Assert.Equal("Paneport crashed the last time.", _fixture.Shelf.LastRun!.Text);
        Assert.False(_fixture.Fakes.CrashRecords.NoticeDue);

        // The cut session counts as told by the same look.
        Assert.Null(await new SessionRecordStore(Folder, _fixture.Fakes.Log).TakeUnfinishedAsync(Token));
    }

    [Fact]
    public async Task AnEmptyShelfTellsNothingAndTheLineComesWithTheFirstRow()
    {
        _fixture.Added.Clear();
        _fixture.SignedIn();
        Cut();

        await _fixture.ShowAsync();
        Assert.Empty(_fixture.Shelf.Groups);
        Assert.Null(_fixture.Shelf.LastRun);

        _fixture.Publish([SteamSamples.Installed(4_100_000_300, "Orchard")]);
        await UntilTheLineShowsAsync();
        Assert.StartsWith("The last game did not end properly.", _fixture.Shelf.LastRun!.Text, StringComparison.Ordinal);

        // Once closed, it stays away also when the shelf changes.
        _fixture.Shelf.LastRun.Dismiss.Command.Execute(null);
        _fixture.Publish([]);
        _fixture.Publish([SteamSamples.Installed(4_100_000_300, "Orchard")]);
        Assert.Null(_fixture.Shelf.LastRun);
    }

    [Fact]
    public async Task ARecordThatCannotBeReadIsLoggedAndShowsNoLine()
    {
        var path = Cut();
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await _fixture.ShowAsync();

        Assert.Null(_fixture.Shelf.LastRun);
        Assert.Null(_fixture.Shelf.LoadError);
        Assert.Contains(_games.Fakes.Log.Lines, line => line.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task TheCrossTakesTheLineAway()
    {
        Cut();
        await _fixture.ShowAsync();
        var dismiss = _fixture.Shelf.LastRun!.Dismiss;
        Assert.Equal("Close this note", dismiss.Text);

        dismiss.Command.Execute(null);

        Assert.Null(_fixture.Shelf.LastRun);
    }

    [Fact]
    public async Task TheReportRunsOnceAtATimeAndTheLineSaysWhatBecameOfIt()
    {
        Cut();
        var share = new HeldShare();
        _fixture.Fakes.Games = With(share);
        await _fixture.ShowAsync();
        var line = _fixture.Shelf.LastRun!;
        Assert.Equal("Send a problem report", line.Report.Text);

        line.Report.Command.Execute(null);
        await share.Asked.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.False(line.Report.Command.CanExecute(null));
        share.Closed.SetResult();
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)line.Report.Command).ExecutionTask!;

        Assert.Equal(LaunchTexts.ExportReady, line.Text);
    }

    [Theory]
    [InlineData("quietfox_31", "Paneport asks for <redacted>")]
    [InlineData(null, "Paneport asks for quietfox_31")]
    public async Task TheReportLeavesOutTheNameOfTheSavedAccount(string? account, string line)
    {
        Cut("""{"type":"note","s":1,"text":"Paneport asks for QuietFox_31"}""");
        var share = new HeldShare();
        share.Closed.SetResult();
        _fixture.Fakes.Games = With(share, account is null ? SavedAccountName.NothingSaved : SavedAccountName.Of(account));
        await _fixture.ShowAsync();

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)_fixture.Shelf.LastRun!.Report.Command).ExecuteAsync(null);

        Assert.Contains(line, share.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NoReportIsMadeWhileTheNameOfTheSavedAccountCannotBeRead()
    {
        Cut("""{"type":"note","s":1,"text":"Paneport asks for QuietFox_31"}""");
        var share = new HeldShare();
        share.Closed.SetResult();
        _fixture.Fakes.Games = With(share, SavedAccountName.Unreadable);
        await _fixture.ShowAsync();
        var line = _fixture.Shelf.LastRun!;

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)line.Report.Command).ExecuteAsync(null);

        Assert.Null(share.Text);
        var exports = Path.Combine(Folder, "export");
        Assert.True(!Directory.Exists(exports) || Directory.GetFiles(exports).Length == 0);
        Assert.Equal(
            "The report could not be made. Paneport cannot read the account name that it takes out first. "
                + "Try again later.",
            line.Text);
    }

    [Fact]
    public async Task TheLineAndTheReportAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();
        Cut("""{"type":"memory","s":2,"footprintMiB":6000,"limitMiB":6144}""");

        await _fixture.ShowAsync();

        var line = _fixture.Shelf.LastRun!;
        Assert.Equal(
            ("上次的游戏没有正常结束。多半是内存不够。", "发一份问题报告", "关掉这条提示"),
            (line.Text, line.Report.Text, line.Dismiss.Text));
    }

    private string Folder => Path.Combine(_games.Workspace.Root, "sessions");

    // The record is read on another thread.
    private async Task UntilTheLineShowsAsync()
    {
        for (var tries = 0; _fixture.Shelf.LastRun is null; tries++)
        {
            Assert.True(tries < 1000, "The line never came.");
            await Task.Delay(10, Token);
        }
    }

    // The record of an earlier run that stops while the app was in front.
    private string Cut(params string[] more)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "20261223T100000Z-local-orchard" + SessionRecordStore.Extension);
        File.WriteAllText(path, string.Join('\n', [Header, Active, .. more]));
        return path;
    }

    private GameServices With(IFileShare share, SavedAccountName? account = null) => new()
    {
        Compat = _games.Games.Compat,
        Importer = _games.Games.Importer,
        Controller = _games.Games.Controller,
        Monitor = _games.Games.Monitor,
        Records = _games.Games.Records,
        Input = _games.Games.Input,
        Exit = _games.Games.Exit,
        CreateRedactor = _games.Games.CreateRedactor,
        ReadAccountName = account is null ? null : _ => Task.FromResult(account),
        Share = share,
    };

    private sealed class HeldShare : IFileShare
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Closed { get; } = new();

        public string? Text { get; private set; }

        public Task ShareAsync(string path)
        {
            Text = File.ReadAllText(path);
            Asked.SetResult();
            return Closed.Task;
        }
    }
}
