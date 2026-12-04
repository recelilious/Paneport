// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Diagnostics;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S2.4.5: the "Crash record" section shows the managed exception record and the host's record
// together, with the texts of docs/design/managed-exception-record.md sections 8 and 9.
public sealed class DiagnosticsCrashRecordTests
{
    private const string HostPath = "/caches/crash-record.bin";
    private const string ManagedPath = "/caches/managed-exception.json";
    private const string PairedLine = "The host's record of the abort that followed:";
    private const string OlderLine = "An older record from the previous run:";
    private const string UnpairedSummary =
        "The previous run recorded an unhandled managed exception. The host's crash record on this page is not of an abort that followed it.";

    // The host's records of CrashRecordBytes are written at this time.
    private static readonly DateTimeOffset s_hostTime = DateTimeOffset.FromUnixTimeSeconds(1_763_200_000).AddMilliseconds(250);

    [Fact]
    public async Task AManagedRecordAndTheAbortThatFollowedItShowAsOneEndOfARun()
    {
        var page = await ShowAsync(Managed(s_hostTime - TimeSpan.FromSeconds(2)), Host(signal: 6));

        Assert.Equal(2, page.CrashRecordParts.Count);
        var managed = page.CrashRecordParts[0];
        Assert.Null(managed.Introduction);
        Assert.Equal("The previous run ended after an unhandled managed exception.", managed.Summary);
        Assert.Equal(
            [
                new DiagnosticsRow("Time", "2025-11-15 09:46:38 UTC"),
                new DiagnosticsRow("Exception", "Example.ProbeException"),
                new DiagnosticsRow("Inner exceptions", "None"),
                new DiagnosticsRow("Where", "Avalonia's dispatcher, on the main thread"),
                new DiagnosticsRow("Thrown in", "Example.Page.Run"),
                new DiagnosticsRow("Frames", "Example.Page.Run\nExample.Shell.Show"),
                new DiagnosticsRow("Build", "53c36ae, 0.1.0 (12)"),
            ],
            managed.Rows);
        var host = page.CrashRecordParts[1];
        Assert.Equal(PairedLine, host.Introduction);
        Assert.Equal(string.Empty, host.Summary);
        Assert.False(host.HasSummary);
        Assert.Equal(new DiagnosticsRow("Signal", "SIGABRT, code 2"), host.Rows[1]);
        Assert.Equal("The previous run ended after an unhandled managed exception.", page.CrashRecordSummary);
        Assert.True(page.HasCrashRecord);
    }

    [Theory]
    [InlineData(ManagedExceptionEntry.Dispatcher, true, "Avalonia's dispatcher, on the main thread")]
    [InlineData(ManagedExceptionEntry.Dispatcher, false, "Avalonia's dispatcher, on another thread")]
    [InlineData(ManagedExceptionEntry.NativeBoundary, true, "A call from iOS into the app, on the main thread")]
    [InlineData(ManagedExceptionEntry.NativeBoundary, false, "A call from iOS into the app, on another thread")]
    [InlineData(ManagedExceptionEntry.Thread, true, "The main thread, through .NET's unhandled-exception event")]
    [InlineData(ManagedExceptionEntry.Thread, false, "A managed thread other than the main thread")]
    public async Task WhereSaysTheEntryPointAndTheThread(ManagedExceptionEntry entry, bool onMainThread, string expected)
    {
        var page = await ShowAsync(Managed(s_hostTime, entry: entry, onMainThread: onMainThread), null);

        Assert.Contains(new DiagnosticsRow("Where", expected), page.CrashRecordRows);
    }

    [Fact]
    public async Task InnerExceptionsShowTheirTypesInOrder()
    {
        var page = await ShowAsync(
            Managed(s_hostTime, exceptions: [Info("Example.OuterException"), Info("Example.MiddleException"), Info("Example.InnerException")]),
            null);

        Assert.Contains(
            new DiagnosticsRow("Inner exceptions", "Example.MiddleException, then Example.InnerException"),
            page.CrashRecordRows);
    }

    [Fact]
    public async Task AManagedRecordAloneSaysThatNoHostRecordFollowsIt()
    {
        var page = await ShowAsync(Managed(s_hostTime), null);

        var part = Assert.Single(page.CrashRecordParts);
        Assert.Equal(
            "The previous run recorded an unhandled managed exception, but no crash record of the host follows it.",
            part.Summary);
        Assert.True(page.HasCrashRecord);
    }

    [Fact]
    public async Task ARecordWrittenTenSecondsBeforeTheAbortPairsAndOneMoreMillisecondEarlierDoesNot()
    {
        var inside = await ShowAsync(Managed(s_hostTime - CrashRecordPairing.Window), Host(signal: 6));
        var outside = await ShowAsync(Managed(s_hostTime - CrashRecordPairing.Window - TimeSpan.FromMilliseconds(1)), Host(signal: 6));

        Assert.Equal(PairedLine, inside.CrashRecordParts[1].Introduction);
        Assert.Equal(
            [
                (null, "The previous run ended with an abort."),
                (OlderLine, UnpairedSummary),
            ],
            outside.CrashRecordParts.Select(part => (part.Introduction, part.Summary)));
    }

    [Fact]
    public async Task WhenTheRecordsDoNotPairTheNewerComesFirstAndTheOtherFollowsAsOlder()
    {
        // The host's record is newer: it was written 30 seconds after the managed exception.
        var hostNewer = await ShowAsync(Managed(s_hostTime - TimeSpan.FromSeconds(30)), Host(signal: 11));
        // The managed record is newer: the host's record is from before it.
        var managedNewer = await ShowAsync(Managed(s_hostTime + TimeSpan.FromSeconds(5)), Host(signal: 6));

        Assert.Equal(
            [
                (null, "The previous run ended with a fatal fault."),
                (OlderLine, UnpairedSummary),
            ],
            hostNewer.CrashRecordParts.Select(part => (part.Introduction, part.Summary)));
        Assert.Equal("Signal", hostNewer.CrashRecordParts[0].Rows[1].Label);
        Assert.Equal("Exception", hostNewer.CrashRecordParts[1].Rows[1].Label);
        Assert.Equal(
            [
                (null, UnpairedSummary),
                (OlderLine, "The previous run ended with an abort."),
            ],
            managedNewer.CrashRecordParts.Select(part => (part.Introduction, part.Summary)));
    }

    [Fact]
    public async Task ATestRecordOfSigabrtDoesNotPair()
    {
        var page = await ShowAsync(Managed(s_hostTime - TimeSpan.FromSeconds(1)), Host(signal: 6, test: true));

        Assert.Equal("A test record from the previous run.", page.CrashRecordParts[0].Summary);
        Assert.Equal(OlderLine, page.CrashRecordParts[1].Introduction);
        Assert.Equal(UnpairedSummary, page.CrashRecordParts[1].Summary);
    }

    [Fact]
    public async Task AHostRecordOfSigabrtAloneSaysTheRunEndedWithAnAbort()
    {
        var page = await ShowAsync(null, Host(signal: 6));

        Assert.Equal("The previous run ended with an abort.", page.CrashRecordSummary);
        Assert.Single(page.CrashRecordParts);
    }

    [Fact]
    public async Task AMalformedManagedRecordShowsItsProblem()
    {
        var alone = await ShowAsync(Encoding.UTF8.GetBytes("not json"), null);
        var withHost = await ShowAsync(Encoding.UTF8.GetBytes("not json"), Host(signal: 11));

        const string Start = "A managed exception record was found, but it is malformed: ";
        var part = Assert.Single(alone.CrashRecordParts);
        Assert.StartsWith(Start, part.Summary, StringComparison.Ordinal);
        Assert.True(part.Summary.Length > Start.Length);
        Assert.Empty(part.Rows);
        Assert.True(alone.HasCrashRecord);
        Assert.Equal(2, withHost.CrashRecordParts.Count);
        Assert.StartsWith(Start, withHost.CrashRecordParts[0].Summary, StringComparison.Ordinal);
        Assert.Equal(OlderLine, withHost.CrashRecordParts[1].Introduction);
        Assert.Equal("The previous run ended with a fatal fault.", withHost.CrashRecordParts[1].Summary);
    }

    [Fact]
    public async Task AMalformedHostRecordNextToAManagedOneShowsItsProblem()
    {
        var page = await ShowAsync(Managed(s_hostTime), [1, 2, 3]);

        Assert.StartsWith("A crash record was found, but it is malformed: ", page.CrashRecordParts[1].Summary, StringComparison.Ordinal);
        Assert.Equal(OlderLine, page.CrashRecordParts[1].Introduction);
    }

    [Fact]
    public async Task OneDismissDeletesBothRecordsAndLogsOnce()
    {
        var (page, files, fakes) = await ShowWithFilesAsync(Managed(s_hostTime - TimeSpan.FromSeconds(1)), Host(signal: 6));

        await page.DismissCrashRecordCommand.ExecuteAsync(null);

        Assert.Null(files.Content(HostPath));
        Assert.Null(files.Content(ManagedPath));
        Assert.False(page.HasCrashRecord);
        Assert.False(page.DismissCrashRecordCommand.CanExecute(null));
        var part = Assert.Single(page.CrashRecordParts);
        Assert.Equal("No crash record from a previous run.", part.Summary);
        Assert.Single(fakes.Log.Lines, line => line.Message == "The crash record was dismissed.");
    }

    [Fact]
    public async Task AManagedRecordAloneIsDismissedToo()
    {
        var (page, files, _) = await ShowWithFilesAsync(Managed(s_hostTime), null);

        await page.DismissCrashRecordCommand.ExecuteAsync(null);

        Assert.Null(files.Content(ManagedPath));
        Assert.False(page.HasCrashRecord);
    }

    [Fact]
    public async Task FramesShowTheFirstEightThenHowManyMoreAndWhatTheRecordLeftOut()
    {
        var frames = Enumerable.Range(1, 12).Select(number => $"Example.Frame{number}").ToList();
        var page = await ShowAsync(Managed(s_hostTime, exceptions: [new ManagedExceptionInfo("Example.ProbeException", frames, 5)]), null);

        var part = Assert.Single(page.CrashRecordParts);
        Assert.Equal(
            string.Join('\n', [.. frames.Take(8), "and 4 more", "and 5 more frames, which the record left out"]),
            Frames(part));
        Assert.Contains(new DiagnosticsRow("Thrown in", "Example.Frame1"), part.Rows);
        Assert.True(part.CanShowAllFrames);
    }

    [Fact]
    public async Task ShowAllFramesShowsTheOuterExceptionsFramesThenEachInnerExceptionsUnderItsType()
    {
        var outer = new ManagedExceptionInfo("Example.WrapperException", Enumerable.Range(1, 10).Select(number => $"Example.Outer{number}").ToList(), 0);
        var inner = new ManagedExceptionInfo("Example.CauseException", ["Example.Cause1", "Example.Cause2"], 3);
        var page = await ShowAsync(Managed(s_hostTime, exceptions: [outer, inner]), null);
        var part = page.CrashRecordParts[0];
        var changed = new List<string?>();
        part.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal(string.Join('\n', [.. outer.Frames.Take(8), "and 2 more"]), Frames(part));

        Assert.True(part.ShowAllFramesCommand.CanExecute(null));
        part.ShowAllFramesCommand.Execute(null);

        Assert.Equal(
            string.Join('\n', [.. outer.Frames, "Example.CauseException", "Example.Cause1", "Example.Cause2", "and 3 more frames, which the record left out"]),
            Frames(part));
        Assert.Contains(nameof(CrashRecordPart.Rows), changed);
        Assert.False(part.CanShowAllFrames);
        Assert.False(part.ShowAllFramesCommand.CanExecute(null));
        Assert.Equal("Example.Outer1", Assert.Single(part.Rows, row => row.Label == "Thrown in").Value);
    }

    [Fact]
    public async Task AnInnerExceptionsFramesAreOnlyInTheFullList()
    {
        var page = await ShowAsync(
            Managed(s_hostTime, exceptions: [new("Example.WrapperException", [], 0), new("Example.CauseException", ["Example.Cause1"], 0)]),
            null);
        var part = page.CrashRecordParts[0];

        Assert.Equal("None", Frames(part));
        Assert.Contains(new DiagnosticsRow("Thrown in", "None"), part.Rows);
        Assert.True(part.CanShowAllFrames);
    }

    [Fact]
    public async Task ThereIsNothingMoreToShowWhenEightFramesFitAndNoneAreLeftOut()
    {
        var page = await ShowAsync(Managed(s_hostTime), null);

        Assert.False(page.CrashRecordParts[0].CanShowAllFrames);
    }

    private static string Frames(CrashRecordPart part) => Assert.Single(part.Rows, row => row.Label == "Frames").Value;

    private static ManagedExceptionInfo Info(string type) => new(type, ["Example.Page.Run", "Example.Shell.Show"], 0);

    private static byte[] Managed(
        DateTimeOffset time,
        ManagedExceptionEntry entry = ManagedExceptionEntry.Dispatcher,
        bool onMainThread = true,
        IReadOnlyList<ManagedExceptionInfo>? exceptions = null) =>
        ManagedExceptionRecordFile.Serialize(new ManagedExceptionRecord(
            time, "53c36ae, 0.1.0 (12)", entry, onMainThread, exceptions ?? [Info("Example.ProbeException")]));

    private static byte[] Host(int signal, bool test = false) => CrashRecordBytes.Build(signal: signal, test: test);

    private static async Task<DiagnosticsViewModel> ShowAsync(byte[]? managed, byte[]? host) =>
        (await ShowWithFilesAsync(managed, host)).Page;

    private static async Task<(DiagnosticsViewModel Page, FakeFileSystem Files, FakeServices Fakes)> ShowWithFilesAsync(byte[]? managed, byte[]? host)
    {
        var files = new FakeFileSystem();
        if (managed is not null)
        {
            files.SetContent(ManagedPath, managed);
        }

        if (host is not null)
        {
            files.SetContent(HostPath, host);
        }

        var fakes = new FakeServices { CrashRecords = new CrashRecordStore("/caches", files, new RecordingLog()) };
        await fakes.CrashRecords.ReadAtLaunchAsync(TestContext.Current.CancellationToken);
        return (new DiagnosticsViewModel(fakes.Host, fakes.ToDiagnosticsSources(), fakes.Log), files, fakes);
    }
}
