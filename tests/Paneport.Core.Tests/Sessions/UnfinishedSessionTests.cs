// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.5 and S6.5.8: what the next start makes of the last session's record. Only a record that stops
// while the app was in front counts as a session that was cut off, because a player who closes the app
// with a swipe opens the app switcher first.
public sealed class UnfinishedSessionTests : IDisposable
{
    private const string Header = """{"type":"session","format":1,"startedUtc":"2026-12-23T10:00:00Z"}""";
    private const string Active = """{"type":"app","s":0,"state":"active"}""";
    private const string Memory = """{"type":"memory","s":1,"footprintMiB":2000,"limitMiB":6144}""";
    private const string LastMemory = """{"type":"memory","s":2,"footprintMiB":5812,"limitMiB":6144}""";
    private const string Frames = """{"type":"frames","ms":[16.6,16.7]}""";

    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task ARecordThatStopsWithTheAppInFrontIsGivenOnce()
    {
        Write("20261223T100000Z-local-orchard", Header, Active, Memory, Frames, LastMemory, Frames);
        var store = Store();

        Assert.Equal(new UnfinishedSession(5812, 6144), await store.TakeUnfinishedAsync(Token));
        Assert.Null(await store.TakeUnfinishedAsync(Token));
        Assert.Null(await Store().TakeUnfinishedAsync(Token));

        // The mark is for that record only.
        Write("20261223T110000Z-local-orchard", Header, Active);
        Assert.Equal(new UnfinishedSession(null, null), await Store().TakeUnfinishedAsync(Token));
    }

    [Fact]
    public async Task ALineThatWasCutDoesNotHideWhatStandsBeforeIt()
    {
        Write("20261223T100000Z-local-orchard", Header, Active, LastMemory, """{"type":"memory","s":3,"footpr""");

        Assert.Equal(new UnfinishedSession(5812, 6144), await Store().TakeUnfinishedAsync(Token));
    }

    [Theory]
    [InlineData("""{"type":"end","s":3,"reason":"The game was quit."}""")]
    [InlineData("""{"type":"app","s":3,"state":"inactive"}""")]
    [InlineData("""{"type":"app","s":3,"state":"background"}""")]
    public async Task AnEndOrATripOutOfTheAppAsTheLastWordSaysNothing(string last)
    {
        Write("20261223T100000Z-local-orchard", Header, Active, LastMemory, last);

        Assert.Null(await Store().TakeUnfinishedAsync(Token));
    }

    [Fact]
    public async Task ASessionThatWentOnAfterATripCounts()
    {
        Write(
            "20261223T100000Z-local-orchard",
            Header,
            Active,
            """{"type":"app","s":3,"state":"background"}""",
            """{"type":"app","s":9,"state":"active","awaySeconds":6}""",
            LastMemory);

        Assert.NotNull(await Store().TakeUnfinishedAsync(Token));
    }

    // A version that did not note where the app was cannot tell a swipe from a kill.
    [Fact]
    public async Task AnOldRecordSaysNothing()
    {
        Write("20261223T100000Z-local-orchard", Header, Memory, Frames, LastMemory);

        Assert.Null(await Store().TakeUnfinishedAsync(Token));
    }

    [Fact]
    public async Task NoRecordAndAnEmptyOneSayNothing()
    {
        Assert.Null(await Store().TakeUnfinishedAsync(Token));

        Write("20261223T100000Z-local-orchard");
        Assert.Null(await Store().TakeUnfinishedAsync(Token));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task ARecordThatCannotBeReadIsLoggedAndSaysNothing()
    {
        var path = Write("20261223T100000Z-local-orchard", Header, Active);
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Null(await Store().TakeUnfinishedAsync(Token));
        Assert.Contains(_log.Lines, line => line.Level == LogLevel.Warning && line.Message.Contains("IOException", StringComparison.Ordinal));
    }

    // Only the newest record counts, and one that this run began is no session of an earlier run.
    [Fact]
    public async Task ASessionOfThisRunIsNeverGiven()
    {
        Write("20261223T100000Z-local-orchard", Header, Active);
        var store = Store();
        using var recorder = store.Create(SessionOfThisRun);
        recorder!.App(0, AppPresence.Active, null);
        recorder.Flush();

        Assert.Null(await store.TakeUnfinishedAsync(Token));
    }

    [Fact]
    public void TheRecordMadeLastIsTheNewestWhateverTheNamesSay()
    {
        var ahead = Write("20270123T110000Z-local-orchard", Header);
        using var recorder = Store().Create(SessionOfThisRun);

        Assert.Equal([recorder!.Path, ahead], Store().List());
    }

    // A calendar of the region must not give the name another year, and a clock that was ahead must not
    // have the new record deleted as the oldest.
    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    public void TheNewRecordStaysAndBearsTheYearOfTheSessionInAnyRegion(string region)
    {
        for (var number = 0; number < SessionRecordStore.Kept; number++)
        {
            Write($"25690101T0000{number:00}Z-local-orchard", Header);
        }

        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(region);
            using var recorder = Store().Create(SessionOfThisRun);

            Assert.StartsWith("20261223T110000Z", Path.GetFileName(recorder!.Path), StringComparison.Ordinal);
            Assert.Equal(SessionRecordStore.Kept, Store().List().Count);
            Assert.Equal(recorder.Path, Store().List()[0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AFailedNoteOfTheNewestRecordLeavesTheRecording()
    {
        // No file can be written where a folder stands.
        Directory.CreateDirectory(_folder.FileOf(SessionRecordStore.NewestFileName));

        using var recorder = Store().Create(SessionOfThisRun);

        Assert.Equal([recorder!.Path], Store().List());
        Assert.Contains(_log.Lines, line => line.Message.StartsWith("Noting the newest session record failed", StringComparison.Ordinal));
    }

    // The record stops at a write that fails, and what the session does later is missing in it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARecordThatAFailedWriteStoppedSaysNothing(bool ends)
    {
        using var file = new FailingFile(RecordPath);
        using var recorder = Recorder(file);
        file.Fails = true;
        recorder.Measurement(1, started: true);
        recorder.Flush();
        file.Fails = false;
        if (ends)
        {
            recorder.End(2, "The game was quit.", 0);
        }

        // Without the note the record would be one of a session that was cut off.
        Assert.EndsWith("\"state\":\"active\"}\n", await File.ReadAllTextAsync(RecordPath, Token), StringComparison.Ordinal);
        Assert.Null(await Store().TakeUnfinishedAsync(Token));
        File.Delete(NoticedPath);
        Assert.NotNull(await Store().TakeUnfinishedAsync(Token));
    }

    // Full storage can keep the note from being written as well, so it is tried again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheNoteOnAStoppedRecordIsTriedAgain(bool ends)
    {
        using var file = new FailingFile(RecordPath);
        using var recorder = Recorder(file);

        // No file can be written where a folder stands.
        Directory.CreateDirectory(NoticedPath);
        file.Fails = true;
        recorder.Measurement(1, started: true);
        recorder.Flush();
        Assert.Contains(_log.Lines, line => line.Message.StartsWith("Noting the unfinished session failed", StringComparison.Ordinal));

        Directory.Delete(NoticedPath);
        if (ends)
        {
            recorder.End(2, "The game was quit.", 0);
        }
        else
        {
            recorder.App(2, AppPresence.Inactive, null);
        }

        Assert.Equal(Path.GetFileName(RecordPath), await File.ReadAllTextAsync(NoticedPath, Token));
        Assert.Null(await Store().TakeUnfinishedAsync(Token));
    }

    private static SessionHeader SessionOfThisRun { get; } = new(
        new DateTimeOffset(2026, 12, 23, 11, 0, 0, TimeSpan.Zero), "local-orchard", null, "0.1.0", "c", "Release", "iPhone18,1",
        "26.1", "23B85", [], null, null, null, null, GameGraphics.Default, MouseMovement.Direct, null, null);

    private string RecordPath => _folder.FileOf("20261223T110000Z-local-orchard" + SessionRecordStore.Extension);

    private string NoticedPath => _folder.FileOf(SessionRecordStore.NoticedFileName);

    // A session that runs with the app in front.
    private SessionRecorder Recorder(FailingFile file)
    {
        var recorder = new SessionRecorder(RecordPath, SessionOfThisRun, _log, file);
        recorder.App(0, AppPresence.Active, null);
        recorder.Flush();
        return recorder;
    }

    private SessionRecordStore Store() => new(_folder.Path, _log);

    private string Write(string name, params string[] lines)
    {
        var path = _folder.FileOf(name + SessionRecordStore.Extension);
        File.WriteAllText(path, string.Join('\n', lines));
        return path;
    }

    // A file on a storage that can be full.
    private sealed class FailingFile(string path) : FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read)
    {
        public bool Fails { get; set; }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Fails)
            {
                throw new IOException("The storage is full.");
            }

            base.Write(buffer);
        }
    }
}
