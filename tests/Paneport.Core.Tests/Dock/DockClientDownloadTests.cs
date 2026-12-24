// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: the app's one download of the client packages, over made-up bytes and no network.
public sealed class DockClientDownloadTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly RecordingLog _log = new();
    private readonly FakeDock _dock;

    public DockClientDownloadTests() => _dock = new FakeDock(_folder.Path, _dispatcher, _log);

    private DockClientDownload Download => _dock.Services.Download;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task ItFetchesWhatIsMissingAndShowsHowFarItIs()
    {
        List<(bool Running, long Received, long Total)> seen = [];
        Download.Changed += (_, _) => seen.Add((Download.IsRunning, Download.ReceivedBytes, Download.TotalBytes));

        await FinishAsync(Download.StartAsync());

        Assert.True(File.Exists(_dock.PackagePath));
        Assert.Single(_dock.Requests);
        Assert.Empty(Download.Note);
        Assert.False(Download.IsRunning);
        Assert.Equal((true, 0, FakeDock.PackageSize), seen[0]);
        Assert.False(seen[^1].Running);

        // Nothing is left to fetch.
        await FinishAsync(Download.StartAsync());
        Assert.Single(_dock.Requests);
    }

    [Fact]
    public async Task ASecondTapWhileItRunsStartsNothing()
    {
        Hold();
        var first = Download.StartAsync();

        await FinishAsync(Download.StartAsync());
        Assert.True(Download.IsRunning);
        _dock.PackageGate!.SetResult();
        await FinishAsync(first);

        Assert.Single(_dock.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData(nameof(DockTexts.DownloadStoppedForGame))]
    public async Task ACancelStopsItAndLeavesNoFile(string note)
    {
        note = note.Length == 0 ? note : EnglishTexts.Text(typeof(DockTexts), note);
        Hold();
        var running = Download.StartAsync();

        Download.Cancel(note);
        await FinishAsync(running);

        Assert.False(Download.IsRunning);
        Assert.Equal(note, Download.Note);
        Assert.False(File.Exists(_dock.PackagePath));
        Assert.False(File.Exists(_dock.PackagePath + ".partial"));

        // The next tap starts from the beginning.
        _dock.PackageGate = null;
        await FinishAsync(Download.StartAsync());
        Assert.True(File.Exists(_dock.PackagePath));
        Assert.Empty(Download.Note);
    }

    [Fact]
    public async Task AFailureSaysWhy()
    {
        _dock.Failures["Package"] = new IOException("C:/private/path");
        await FinishAsync(Download.StartAsync());
        Assert.Equal(DockTexts.DownloadFailed, Download.Note);

        _dock.Failures["Package"] = new ClientPackageNotServedException();
        await FinishAsync(Download.StartAsync());
        Assert.Equal(DockTexts.NoLongerServed, Download.Note);
        Assert.All(_log.Lines, line => Assert.DoesNotContain("private", line.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutAPinnedBuildNothingStarts()
    {
        var dock = new FakeDock(_folder.Path, _dispatcher, _log, pinned: false);

        await FinishAsync(dock.Services.Download.StartAsync());

        Assert.Empty(dock.Requests);
        Assert.False(dock.Services.Download.IsRunning);
    }

    [Fact]
    public void ACancelWithoutADownloadDoesNothing()
    {
        Download.Cancel(DockTexts.DownloadStoppedForGame);

        Assert.Empty(Download.Note);
    }

    // The progress posts to the UI thread, which the test runs once the transfer has ended; a late post
    // changes nothing.
    private async Task FinishAsync(Task download)
    {
        await download.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var received = Download.ReceivedBytes;
        _dispatcher.RunPending();
        if (!Download.IsRunning)
        {
            Assert.Equal(received, Download.ReceivedBytes);
        }
    }

    private void Hold() =>
        _dock.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
}
