// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Nodes;
using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What an export holds besides a session's lines (docs/design/session-flow.md section 8), how the
// summary tool reads it, and the count of a shader cache folder.
public sealed class SessionExportTests : IDisposable
{
    private const string Address = "192.168." + "14.27";

    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private const string Header =
        """{"type":"session","format":1,"startedUtc":"2026-12-20T10:00:00Z","titleId":"local-orchard","commit":"0123456789abcdef0123456789abcdef01234567"}""";

    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SessionRecordStore _records;

    public SessionExportTests()
    {
        Directory.CreateDirectory(Sessions);
        _records = new SessionRecordStore(Sessions, _log);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Name => PersonalDataRedactorTests.KnownDeviceName;

    private string Sessions => _folder.FileOf("sessions");

    private string Logs => _folder.FileOf("logs");

    public void Dispose() => _folder.Dispose();

    // The expected text is what the export of a record was before anything followed it.
    [Fact]
    public async Task TheSessionsLinesComeFirstAndUnchanged()
    {
        var record = await WriteRecordAsync(
            "20261220T100000Z-local-orchard",
            Header,
            $$"""{"type":"log","s":1,"level":"warning","from":"runtime","text":"a <b> line from {{Address}}"}""",
            """{"type":"end","s":2,"reason":"The game was quit.","exitCode":0}""",
            "{\"type\":\"fra");
        var context = Context();
        await WriteLogAsync(FileLog.FileName, "a line of this run");

        var text = await ExportAsync(context, record);

        var before = string.Concat(
            new[]
            {
                Header,
                """{"type":"log","s":1,"level":"warning","from":"runtime","text":"a <b> line from <ip>"}""",
                """{"type":"end","s":2,"reason":"The game was quit.","exitCode":0}""",
            }.Select(line => line + Environment.NewLine));
        Assert.StartsWith(before, text, StringComparison.Ordinal);
        Assert.StartsWith("{\"type\":\"export\",", text[before.Length..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFullExportHoldsWhatTheAppKnows()
    {
        await WriteRecordAsync(
            "20261218T100000Z-local-secretgame",
            """{"type":"session","format":1,"startedUtc":"2026-12-18T10:00:00Z","titleId":"local-secretgame"}""",
            """{"type":"memory","s":41.5}""",
            """{"type":"frames","s":42,"ms":[16]}""");
        await WriteRecordAsync(
            "20261219T100000Z-local-secretgame",
            """{"type":"session","format":1,"startedUtc":"2026-12-19T10:00:00Z","titleId":"local-secretgame"}""",
            """{"type":"end","s":605.25,"reason":"The game stopped with exit code 0xC0000005.","exitCode":3221225477}""");
        var record = await WriteRecordAsync("20261220T100000Z-local-orchard", Header);
        var context = Context(crash: CrashRecordBytes.Build(signal: 6, message: "failed to load ntdll.dll"), managed: Managed("Example.BrokenException"));
        await WriteLogAsync(FileLog.FileName, [.. Enumerable.Range(1, 345).Select(number => $"now {number}")]);
        await WriteLogAsync(FileLog.FileNames[1], new string('y', 5000));
        await WriteLogAsync(FileLog.FileNames[3], [.. Enumerable.Range(1, 101).Select(number => $"long ago {number}")]);

        var text = await ExportAsync(context, record);
        var lines = Lines(text);

        Assert.Equal("session", (string?)lines[0]["type"]);
        Assert.Equal(
            ["session", "export", "earlierSession", "earlierSession", "crash", "managedException", "jit"],
            lines.Select(line => (string?)line["type"]).Take(7));
        Assert.Equal(
            """{"type":"export","exportedUtc":"2026-11-15T12:00:00Z","paneportVersion":"0.1.0","commit":"0123456789abcdef0123456789abcdef01234567","configuration":"Release","device":"iPhone18,1","iosVersion":"26.1","iosBuild":"23B85","session":true}""",
            lines[1].ToJsonString());
        Assert.Equal(
            """{"type":"earlierSession","startedUtc":"2026-12-19T10:00:00Z","seconds":605.25,"reason":"The game stopped with exit code 0xC0000005.","exitCode":3221225477}""",
            lines[2].ToJsonString());
        Assert.Equal(
            """{"type":"earlierSession","startedUtc":"2026-12-18T10:00:00Z","seconds":41.5,"ended":false}""",
            lines[3].ToJsonString());
        Assert.DoesNotContain("secretgame", text, StringComparison.Ordinal);
        Assert.Equal("The previous run ended with an abort.", (string?)lines[4]["summary"]);
        Assert.Equal("SIGABRT, code 2", (string?)lines[4]["rows"]!["Signal"]);
        Assert.Equal("failed to load ntdll.dll", (string?)lines[4]["rows"]!["Message"]);
        Assert.Equal(Commit, (string?)lines[5]["commit"]);
        Assert.Equal("0.1.0", (string?)lines[5]["version"]);
        Assert.Equal("Example.BrokenException", (string?)lines[5]["rows"]!["Exception"]);
        Assert.Equal(12, ((string)lines[5]["rows"]!["Frames"]!).Split('\n').Length);
        Assert.Null(lines[5]["rows"]!["Build"]);
        Assert.Equal("""{"type":"jit","state":"Ready","poolMiB":512,"requestedMiB":512}""", lines[6].ToJsonString());

        var log = lines.Skip(7).ToList();
        Assert.Equal(300 + 1 + 1 + 100 + 1, log.Count);
        Assert.Equal("""{"type":"appLog","run":0,"text":"now 46"}""", log[0].ToJsonString());
        Assert.Equal("""{"type":"appLog","run":0,"text":"now 345"}""", log[299].ToJsonString());
        Assert.Equal("""{"type":"appLogEnd","run":0,"leftOut":45}""", log[300].ToJsonString());
        Assert.Equal(2000, ((string)log[301]["text"]!).Length);
        Assert.Equal(1, (int)log[301]["run"]!);
        Assert.Equal("""{"type":"appLog","run":3,"text":"long ago 2"}""", log[302].ToJsonString());
        Assert.Equal("""{"type":"appLogEnd","run":3,"leftOut":1}""", log[^1].ToJsonString());

        var report = SessionReport.Read(text.ReplaceLineEndings("\n").Split('\n'));
        var besides = report.Besides();
        Assert.Contains("Exported: 2026-11-15T12:00:00Z by Paneport 0.1.0", besides, StringComparison.Ordinal);
        Assert.Contains("  2026-12-19T10:00:00Z, 0:10:05, The game stopped with exit code 0xC0000005. (exit code 3221225477)\n", besides, StringComparison.Ordinal);
        Assert.Contains("  2026-12-18T10:00:00Z, 0:00:42, the record ends without an end\n", besides, StringComparison.Ordinal);
        Assert.Contains("\nCrash record:\n  summary: The previous run ended with an abort.\n", besides, StringComparison.Ordinal);
        Assert.Contains("\nManaged exception:\n", besides, StringComparison.Ordinal);
        Assert.Contains("JIT: Ready, pool 512 MiB of 512 MiB asked for\n", besides, StringComparison.Ordinal);
        Assert.Contains("App log: 401 lines, and 46 older ones left out\n", besides, StringComparison.Ordinal);
        Assert.Contains("The last lines of this run:\n  now 326\n", besides, StringComparison.Ordinal);
        Assert.EndsWith("  now 345\n", besides, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoPlantedValueLeavesTheDevice()
    {
        var planted = PersonalDataRedactorTests.s_planted;
        var email = planted[2];
        var address = planted.Single(value => value.StartsWith("192.", StringComparison.Ordinal));
        var account = "account name: quillon42";
        await WriteRecordAsync(
            "20261219T100000Z-local-orchard",
            Header,
            new JsonObject { ["type"] = "end", ["s"] = 1, ["reason"] = $"{Name} saw {email} at {address}, {account}" }.ToJsonString());
        var record = await WriteRecordAsync("20261220T100000Z-local-orchard", Header);
        var context = Context(
            crash: CrashRecordBytes.Build(message: $"{Name} {email} {address}"),
            managed: Managed($"Example.{Name}.BrokenException"));
        await WriteLogAsync(FileLog.FileName, [.. planted.Select(value => "saw " + value), account]);
        await WriteLogAsync(FileLog.FileNames[1], [.. planted.Select(value => "before " + value)]);

        var text = await ExportAsync(context, record);

        foreach (var value in planted.Append("quillon42"))
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(value.Replace(@"\", @"\\", StringComparison.Ordinal), text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("<email>", text, StringComparison.Ordinal);
        Assert.All(
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            line => Assert.All(PersonalData.Rules, rule => Assert.False(rule.FiresOn(line, "export.txt"), rule.Id + ": " + line)));
    }

    [Fact]
    public async Task WithoutASessionTheExportHoldsTheAppsPart()
    {
        var context = Context();
        await WriteLogAsync(FileLog.FileName, "Paneport is starting.");

        var export = await ExportToFileAsync(context, record: null);
        var text = await File.ReadAllTextAsync(export, Token);

        Assert.Equal("paneport-app-20261115T120000Z.txt", Path.GetFileName(export));
        Assert.Equal("export", Path.GetFileName(Path.GetDirectoryName(export)));
        var lines = Lines(text);
        Assert.Equal(["export", "jit", "appLog"], lines.Select(line => (string?)line["type"]));
        Assert.False((bool)lines[0]["session"]!);
        var report = SessionReport.Read(text.ReplaceLineEndings("\n").Split('\n'));
        Assert.False(report.HasSession);
        var besides = report.Besides();
        Assert.Contains("Earlier sessions:\n  none\n", besides, StringComparison.Ordinal);
        Assert.Contains("Crash record: none\n", besides, StringComparison.Ordinal);
        Assert.Contains("  Paneport is starting.\n", besides, StringComparison.Ordinal);
    }

    // The user saves both reports in one folder, where the second would else take the place of the first.
    [Fact]
    public async Task TwoExportsOfOneSessionHaveTwoNames()
    {
        var record = await WriteRecordAsync("20261220T100000Z-local-orchard", Header);
        var first = await ExportToFileAsync(Context(), record);
        _time.Advance(TimeSpan.FromMinutes(3));

        var second = await ExportToFileAsync(Context(), record);

        Assert.Equal(
            [
                "paneport-session-20261220T100000Z-local-orchard-20261115T120000Z.txt",
                "paneport-session-20261220T100000Z-local-orchard-20261115T120300Z.txt",
            ],
            new[] { first, second }.Select(Path.GetFileName));
        Assert.True(File.Exists(first));
    }

    // An export of an older version ended in .jsonl and goes away too. A file that is no export stays.
    [Fact]
    public async Task OnlyTheNewestExportsStay()
    {
        var folder = Path.Combine(Sessions, "export");
        Directory.CreateDirectory(folder);
        string[] others = ["paneport-session-old.jsonl", "notes.txt"];
        foreach (var other in others)
        {
            var path = Path.Combine(folder, other);
            await File.WriteAllTextAsync(path, "{}", Token);
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        var written = new List<string>();
        for (var number = 0; number <= SessionRecordStore.KeptExports; number++)
        {
            var export = await ExportToFileAsync(Context(), record: null);
            File.SetLastWriteTimeUtc(export, _time.GetUtcNow().UtcDateTime);
            written.Add(Path.GetFileName(export));
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(
            ["notes.txt", .. written.Skip(1)],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // The clock of the phone was put back after the earlier exports.
    [Fact]
    public async Task ANewExportStaysWhateverTheClockSaysOfTheOthers()
    {
        for (var number = 0; number < SessionRecordStore.KeptExports; number++)
        {
            File.SetLastWriteTimeUtc(
                await ExportToFileAsync(Context(), record: null), new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.True(File.Exists(await ExportToFileAsync(Context(), record: null)));
    }

    [Fact]
    public async Task WithoutAnySourceTheExportHoldsWhatItHas()
    {
        var text = await ExportAsync(new ExportContext { Time = _time }, record: null);

        Assert.Equal(
            """{"type":"export","exportedUtc":"2026-11-15T12:00:00Z","session":false}""" + Environment.NewLine, text);
    }

    // The export is about one game: neither the log nor an earlier session may say what else is played.
    [Fact]
    public async Task NoOtherGameIsNamed()
    {
        const string At = "2026-12-20T10:00:00.000Z ";
        await WriteRecordAsync(
            "20261219T100000Z-local-secretgame",
            """{"type":"session","format":1,"startedUtc":"2026-12-19T10:00:00Z","titleId":"local-secretgame"}""",
            """{"type":"cause","s":3,"kind":"missingLibrary","name":"SecretGame_Core.dll","exitCode":3221225781}""",
            """{"type":"end","s":3,"reason":"The game needs a file that was not found: SecretGame_Core.dll.","exitCode":3221225781}""");
        var record = await WriteRecordAsync("20261220T100000Z-local-orchard", Header);
        await WriteLogAsync(
            FileLog.FileName,
            At + "Information Host: JIT: ready",
            At + "Information Program: SecretGame 1.0",
            "SecretGame goes on after a carriage return",
            At + "Warning DownloadQueue: The download of app 4711001 was cancelled by nobody.",
            At + "Information DepotContentSource: Read a manifest of depot 4711002: 12 entries.");
        await WriteLogAsync(
            FileLog.FileNames[1],
            At + @"Information NativeHost: D:\SecretGame\data.pak",
            At + "Information InstalledTitles: App 4711001 has 3 links, which are not created.");

        var text = await ExportAsync(new ExportContext { Time = _time, LogFiles = LogFiles }, record);

        Assert.DoesNotContain("SecretGame", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("4711", text, StringComparison.Ordinal);
        Assert.Contains(
            """{"type":"earlierSession","startedUtc":"2026-12-19T10:00:00Z","seconds":3,"cause":"missingLibrary","exitCode":3221225781}""",
            text, StringComparison.Ordinal);
        Assert.Equal(
            [
                At + "Information Host: JIT: ready",
                At + "Warning DownloadQueue: The download of app <id> was cancelled by nobody.",
                At + "Information DepotContentSource: Read a manifest of depot <id>: 12 entries.",
                At + "Information InstalledTitles: App <id> has 3 links, which are not created.",
            ],
            Lines(text).Where(line => (string?)line["type"] == "appLog").Select(line => (string?)line["text"]));
        Assert.Equal(
            [2, 1], Lines(text).Where(line => (string?)line["type"] == "appLogEnd").Select(line => (int)line["withheld"]!));

        var besides = SessionReport.Read(text.ReplaceLineEndings("\n").Split('\n')).Besides();
        Assert.Contains("0:00:03, a file that the game needs was not found (exit code 3221225781)\n", besides, StringComparison.Ordinal);
        Assert.Contains("App log: 4 lines; 3 lines withheld, which a program can have made\n", besides, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALogThatCannotBeReadLeavesALineThatSaysSo()
    {
        await WriteLogAsync(FileLog.FileName, "a line");
        await WriteLogAsync(FileLog.FileNames[1], "an earlier line");
        var context = new ExportContext { Time = _time, LogFiles = LogFiles };
        string text;
        using (new FileStream(LogFiles[0], FileMode.Open, FileAccess.Read, FileShare.None))
        {
            text = await ExportAsync(context, record: null);
        }

        // Other systems than Windows let a file that is held this way be read.
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains("""{"type":"appLog","problem":"Could not be read (IOException).","run":0}""", text, StringComparison.Ordinal);
        }

        Assert.Contains("""{"type":"appLog","run":1,"text":"an earlier line"}""", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLogIsFlushedAndReadWhileItsWriterHoldsIt()
    {
        using var log = new FileLog(Logs, _time);
        log.Write(LogLevel.Information, "Run", "written a moment ago");

        // On a busy machine the log's writer can wait for a thread for longer than the app's bound.
        var context = new ExportContext { Time = _time, Log = log, LogFiles = LogFiles, LogFlushBound = TimeSpan.FromSeconds(30) };
        var text = await ExportAsync(context, record: null);

        Assert.Contains("written a moment ago", text, StringComparison.Ordinal);
        Assert.DoesNotContain("problem", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnExportSaysWhenTheNewestLinesOfTheLogMayBeMissing(bool flushed)
    {
        await WriteLogAsync(FileLog.FileName, "an older line");
        var log = new RecordingLog { FlushResult = flushed };

        var text = await ExportAsync(new ExportContext { Time = _time, Log = log, LogFiles = LogFiles }, record: null);

        Assert.Equal([TimeSpan.FromSeconds(1)], log.FlushBounds);
        Assert.Contains("""{"type":"appLog","run":0,"text":"an older line"}""", text, StringComparison.Ordinal);
        Assert.Equal(!flushed, text.Contains("""{"type":"appLog","run":0,"problem":"The newest lines may be missing: """, StringComparison.Ordinal));
    }

    // A record of an older build, and its export, which ends with the session's lines.
    [Fact]
    public void AnOldRecordSaysWhatIsNotRecorded()
    {
        var report = SessionReport.Read(
        [
            """{"type":"session","format":1,"startedUtc":"2026-12-20T10:00:00Z"}""",
            """{"type":"frames","ms":[20,20]}""",
            """{"type":"end","s":2,"reason":"The game was quit."}""",
        ]);

        var table = report.MetricsTable();

        foreach (var name in new[]
        {
            "Play to the program running", "Play to the first picture", "Shader cache before the session", "Controller",
            "Input events", "On-screen gamepad",
        })
        {
            Assert.Contains($"| {name} | not recorded |", table, StringComparison.Ordinal);
        }

        Assert.Equal("Not recorded: the export is of an older build.\n", report.Besides());
    }

    // The line types of a later change, and members that the tool does not know, change nothing.
    [Fact]
    public void WhatTheToolDoesNotKnowIsLeftAside()
    {
        var report = SessionReport.Read(
        [
            """{"type":"session","format":1,"startedUtc":"2026-12-20T10:00:00Z","shaderCache":{"files":0,"bytes":0}}""",
            """{"type":"cause","s":1,"text":"x"}""",
            """{"type":"picture","s":1}""",
            """{"type":"end","s":2,"reason":"The game was quit.","quit":true}""",
        ]);

        Assert.Equal("The game was quit.", report.EndReason);
        Assert.Contains("| Shader cache before the session | cold: no files |", report.MetricsTable(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheShaderCacheCountsItsFilesAndFollowsNoLink()
    {
        var cache = _folder.FileOf("cache");
        Assert.Equal(new ShaderCacheSize(0, 0), ShaderCacheSize.Of(cache));

        Directory.CreateDirectory(Path.Combine(cache, "a", "b"));
        File.WriteAllBytes(Path.Combine(cache, "one"), new byte[3]);
        File.WriteAllBytes(Path.Combine(cache, "a", "b", "two"), new byte[4]);
        var outside = _folder.FileOf("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "three"), new byte[100]);

        Assert.Equal(new ShaderCacheSize(2, 7), ShaderCacheSize.Of(cache));

        Assert.SkipUnless(LinkSupport.TryCreateFolderLink(Path.Combine(cache, "link"), outside), "No link can be made here.");
        Assert.Equal(new ShaderCacheSize(2, 7), ShaderCacheSize.Of(cache));
    }

    private static List<JsonObject> Lines(string text) =>
        [.. text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => (JsonObject)JsonNode.Parse(line)!)];

    private static byte[] Managed(string type) => ManagedExceptionRecordFile.Serialize(new ManagedExceptionRecord(
        new DateTimeOffset(2026, 11, 14, 9, 0, 0, TimeSpan.Zero),
        $"{Commit}, 0.1.0",
        ManagedExceptionEntry.Dispatcher,
        true,
        [new ManagedExceptionInfo(type, [.. Enumerable.Range(1, 12).Select(number => $"Example.Type.Method{number}")], 0)]));

    private string[] LogFiles => [.. FileLog.FileNames.Select(name => Path.Combine(Logs, name))];

    private ExportContext Context(byte[]? crash = null, byte[]? managed = null)
    {
        var crashFolder = _folder.FileOf("crash");
        Directory.CreateDirectory(crashFolder);
        if (crash is not null)
        {
            File.WriteAllBytes(Path.Combine(crashFolder, CrashRecordStore.FileName), crash);
        }

        if (managed is not null)
        {
            File.WriteAllBytes(Path.Combine(crashFolder, ManagedExceptionRecordFile.FileName), managed);
        }

        var store = new CrashRecordStore(crashFolder, new PhysicalFileSystem(), _log);
        store.ReadAtLaunchAsync(Token).GetAwaiter().GetResult();
        var host = new FakeRuntimeHost { JitStatus = new JitStatus { State = JitState.Ready, PoolMiB = 512, RequestedMiB = 512 } };
        return new ExportContext
        {
            Build = new BuildStamp(Commit, "0.1.0", "Release", "Mono", "AOT", "off", "framework"),
            Device = new FakeDeviceInfo(),
            CrashRecords = store,
            Jit = new JitFlow(host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, _time, _log),
            Log = _log,
            LogFiles = LogFiles,
            Time = _time,
        };
    }

    private async Task<string> WriteRecordAsync(string name, params string[] lines)
    {
        var path = Path.Combine(Sessions, name + SessionRecordStore.Extension);
        await File.WriteAllTextAsync(path, string.Join('\n', lines), Token);
        return path;
    }

    private async Task WriteLogAsync(string name, params string[] lines)
    {
        Directory.CreateDirectory(Logs);
        await File.WriteAllLinesAsync(Path.Combine(Logs, name), lines, Token);
    }

    private async Task<string> ExportToFileAsync(ExportContext context, string? record)
    {
        var redactor = new PersonalDataRedactor([Name]);
        var now = context.Time.GetUtcNow();
        var added = await context.LinesAsync(_records, record, now, redactor, Token);
        return await _records.ExportAsync(record, now, redactor, added, Token);
    }

    private async Task<string> ExportAsync(ExportContext context, string? record) =>
        await File.ReadAllTextAsync(await ExportToFileAsync(context, record), Token);
}
