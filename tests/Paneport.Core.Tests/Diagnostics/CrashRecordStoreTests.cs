// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S1.3.8: the previous run's record at launch. It shows until dismissed and is then deleted; a
// malformed record is reported and dismissed the same way; a record that this run wrote waits
// for the next launch.
public sealed class CrashRecordStoreTests
{
    private const string Folder = "/container/Library/Caches/Paneport";
    private const string RecordPath = Folder + "/crash-record.bin";
    private const string ManagedPath = Folder + "/managed-exception.json";

    // The time of CrashRecordBytes' default record, 250 ms after the whole second.
    private static readonly DateTimeOffset s_hostTime = DateTimeOffset.FromUnixTimeSeconds(1_763_200_000).AddMilliseconds(250);

    private static byte[] ManagedBytes(DateTimeOffset time, string type = "System.NullReferenceException") =>
        ManagedExceptionRecordFile.Serialize(new ManagedExceptionRecord(
            time,
            "53c36ae, 0.1.0 (12)",
            ManagedExceptionEntry.Dispatcher,
            OnMainThread: true,
            [new ManagedExceptionInfo(type, ["A.B.C"], 0)]));

    [Fact]
    public async Task NoFileMeansNoRecord()
    {
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, new FakeFileSystem(), log);

        var reading = await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CrashRecordStatus.None, reading.Status);
        Assert.Same(reading, store.Current);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task ARecordShowsUntilItIsDismissedAndIsThenDeleted()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(test: true));
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        var reading = await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);
        Assert.True(reading.Record?.IsTest);
        Assert.Contains(log.Lines, line => line.Level == LogLevel.Warning && line.Message.Contains("a test record", StringComparison.Ordinal));

        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CrashRecordStatus.None, store.Current.Status);
        Assert.Null(files.Content(RecordPath));
    }

    [Fact]
    public async Task AMalformedRecordIsReportedAndNeverStopsTheApp()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build().AsSpan(0, 40).ToArray());
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        var reading = await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CrashRecordStatus.Malformed, reading.Status);
        Assert.Contains(log.Lines, line => line.Message.StartsWith("The crash record is malformed", StringComparison.Ordinal));
        await store.DismissAsync(TestContext.Current.CancellationToken);
        Assert.Null(files.Content(RecordPath));
    }

    [Fact]
    public async Task ARecordWrittenDuringThisRunWaitsForTheNextLaunch()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build());
        var store = new CrashRecordStore(Folder, files, new RecordingLog());
        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        // The developer menu writes a test record, which replaces the file.
        var newer = CrashRecordBytes.Build(test: true, message: "written in this run");
        files.SetContent(RecordPath, newer);
        Assert.False(store.Current.Record?.IsTest);

        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Equal(newer, files.Content(RecordPath));
        var next = new CrashRecordStore(Folder, files, new RecordingLog());
        Assert.True((await next.ReadAtLaunchAsync(TestContext.Current.CancellationToken)).Record?.IsTest);
    }

    [Fact]
    public async Task BothFilesAreReadAtLaunchAndEachIsLogged()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(signal: 6));
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        var reading = await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, reading.Record?.Signal);
        Assert.Same(reading, store.Current);
        Assert.Equal(CrashRecordStatus.Valid, store.ManagedException.Status);
        Assert.Equal("System.NullReferenceException", store.ManagedException.Record?.Exceptions[0].Type);
        Assert.Contains(log.Lines, line => line.Level == LogLevel.Warning && line.Message.StartsWith("The previous run left a crash record: SIGABRT", StringComparison.Ordinal));
        Assert.Contains(
            log.Lines,
            line => line.Level == LogLevel.Warning
                && line.Message == "The previous run left a managed exception record: System.NullReferenceException.");
        Assert.Equal(2, log.Lines.Count);
    }

    [Fact]
    public async Task AManagedRecordAloneIsReadAndDoesNotPair()
    {
        var files = new FakeFileSystem();
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var store = new CrashRecordStore(Folder, files, new RecordingLog());

        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CrashRecordStatus.None, store.Current.Status);
        Assert.Equal(CrashRecordStatus.Valid, store.ManagedException.Status);
        Assert.False(store.RecordsPair);
    }

    [Fact]
    public async Task TheNoticeIsDueOnceForARecordOfEitherKind()
    {
        var files = new FakeFileSystem();
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));

        async Task<CrashRecordStore> launchAsync()
        {
            var store = new CrashRecordStore(Folder, files, new RecordingLog());
            await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);
            return store;
        }

        var first = await launchAsync();
        Assert.True(first.NoticeDue);
        await first.MarkNoticedAsync(TestContext.Current.CancellationToken);
        Assert.False(first.NoticeDue);
        Assert.False((await launchAsync()).NoticeDue);

        // A newer record of either kind is said again.
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime.AddMinutes(5)));
        var second = await launchAsync();
        Assert.True(second.NoticeDue);
        await second.MarkNoticedAsync(TestContext.Current.CancellationToken);

        files.SetContent(RecordPath, CrashRecordBytes.Build());
        Assert.True((await launchAsync()).NoticeDue);
    }

    [Fact]
    public async Task NoFilesMeanNoManagedRecord()
    {
        var store = new CrashRecordStore(Folder, new FakeFileSystem(), new RecordingLog());

        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Same(ManagedExceptionReading.None, store.ManagedException);
        Assert.False(store.RecordsPair);
    }

    // The host's record comes at the managed record's time or up to 10 seconds after it, and
    // not before it, and is of a SIGABRT that no test wrote.
    [Theory]
    [InlineData(0, 250_000_000, 6, false, true)]
    [InlineData(0, 900_000_000, 6, false, true)]
    [InlineData(10, 250_000_000, 6, false, true)]
    [InlineData(10, 251_000_000, 6, false, false)]
    [InlineData(11, 0, 6, false, false)]
    [InlineData(0, 249_000_000, 6, false, false)]
    [InlineData(-3, 250_000_000, 6, false, false)]
    [InlineData(2, 250_000_000, 11, false, false)]
    [InlineData(2, 250_000_000, 0, true, false)]
    [InlineData(2, 250_000_000, 6, true, false)]
    public async Task TheRecordsPairInsideTheTenSecondWindowOnBothSides(int seconds, int nanoseconds, int signal, bool test, bool pairs)
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(seconds: 1_763_200_000 + seconds, nanoseconds: nanoseconds, signal: signal, test: test));
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var store = new CrashRecordStore(Folder, files, new RecordingLog());

        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(pairs, store.RecordsPair);
        Assert.Equal(pairs, CrashRecordPairing.Pairs(store.ManagedException.Record!, store.Current.Record!));
    }

    [Fact]
    public void TheWindowIsTenSeconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), CrashRecordPairing.Window);
    }

    [Fact]
    public async Task DismissalDeletesBothFilesEachOnlyWhileItIsUnchanged()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(signal: 6));
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var store = new CrashRecordStore(Folder, files, new RecordingLog());
        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Null(files.Content(RecordPath));
        Assert.Null(files.Content(ManagedPath));
        Assert.Equal(CrashRecordStatus.None, store.Current.Status);
        Assert.Same(ManagedExceptionReading.None, store.ManagedException);
        Assert.False(store.RecordsPair);
    }

    [Fact]
    public async Task AManagedRecordWrittenDuringThisRunSurvivesTheDismissal()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(signal: 6));
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var store = new CrashRecordStore(Folder, files, new RecordingLog());
        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        var newer = ManagedBytes(s_hostTime.AddMinutes(5), "System.InvalidOperationException");
        files.SetContent(ManagedPath, newer);
        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Null(files.Content(RecordPath));
        Assert.Equal(newer, files.Content(ManagedPath));
        Assert.Same(ManagedExceptionReading.None, store.ManagedException);
        var next = new CrashRecordStore(Folder, files, new RecordingLog());
        await next.ReadAtLaunchAsync(TestContext.Current.CancellationToken);
        Assert.Equal("System.InvalidOperationException", next.ManagedException.Record?.Exceptions[0].Type);
    }

    [Fact]
    public async Task AHostRecordWrittenDuringThisRunSurvivesTheDismissalOfAManagedRecordAlone()
    {
        var files = new FakeFileSystem();
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var store = new CrashRecordStore(Folder, files, new RecordingLog());
        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        var newer = CrashRecordBytes.Build(test: true, message: "written in this run");
        files.SetContent(RecordPath, newer);
        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Null(files.Content(ManagedPath));
        Assert.Equal(newer, files.Content(RecordPath));
    }

    [Fact]
    public async Task AMalformedManagedRecordIsReportedAndDismissed()
    {
        var files = new FakeFileSystem();
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime)[..20]);
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CrashRecordStatus.Malformed, store.ManagedException.Status);
        Assert.Equal(LogLevel.Warning, Assert.Single(log.Lines).Level);
        Assert.StartsWith("The managed exception record is malformed: ", Assert.Single(log.Lines).Message, StringComparison.Ordinal);
        await store.DismissAsync(TestContext.Current.CancellationToken);
        Assert.Null(files.Content(ManagedPath));
        Assert.Equal(CrashRecordStatus.None, store.ManagedException.Status);
    }

    [Fact]
    public async Task AnUnreadableManagedFileIsReportedAndDismissed()
    {
        var files = new FakeFileSystem();
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        files.FailReads = true;
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal("The managed exception record file could not be read.", store.ManagedException.Problem);
        Assert.Equal("Reading the managed exception record failed with IOException.", Assert.Single(log.Lines).Message);
        await store.DismissAsync(TestContext.Current.CancellationToken);
        Assert.Null(files.Content(ManagedPath));
    }

    [Fact]
    public async Task AFailedDeletionOfOneFileDoesNotStopTheOther()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build(signal: 6));
        files.SetContent(ManagedPath, ManagedBytes(s_hostTime));
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);
        await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        files.FailDeletes = true;
        await store.DismissAsync(TestContext.Current.CancellationToken);

        Assert.Contains(log.Lines, line => line.Message == "Deleting the crash record failed with IOException.");
        Assert.Contains(log.Lines, line => line.Message == "Deleting the managed exception record failed with IOException.");
        Assert.Equal(CrashRecordStatus.None, store.Current.Status);
        Assert.Equal(CrashRecordStatus.None, store.ManagedException.Status);
    }

    [Fact]
    public async Task AnUnreadableFileIsReportedAndDismissed()
    {
        var files = new FakeFileSystem();
        files.SetContent(RecordPath, CrashRecordBytes.Build());
        files.FailReads = true;
        var log = new RecordingLog();
        var store = new CrashRecordStore(Folder, files, log);

        var reading = await store.ReadAtLaunchAsync(TestContext.Current.CancellationToken);

        Assert.Equal("The crash record file could not be read.", reading.Problem);
        Assert.Equal("Reading the crash record failed with IOException.", Assert.Single(log.Lines).Message);
        await store.DismissAsync(TestContext.Current.CancellationToken);
        Assert.Null(files.Content(RecordPath));
    }
}
