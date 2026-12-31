// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// What the record says of Wine's loader in rounds 1 and 2: the lines of each kind that is read, and that no
// folder and no other text of a line comes out. All names are made up.
public sealed class DockLoaderLinesTests
{
    private const string Heading = "What Wine's loader said:";
    private const string Nothing = "What Wine's loader said: nothing";

    // A folder as Wine writes it, with a name that stands for a person's.
    private const string Folder = @"C:\\made-up-walrus\\Program Files (x86)\\Steam\\";

    private readonly DockLoaderLines _lines = new();

    [Theory]
    [InlineData("""0024:err:module:import_dll Library x.dll (which is needed by L"C:\\Program Files (x86)\\Steam\\y.dll") not found""", "- not found: x.dll, needed by y.dll")]
    [InlineData("""0024:err:module:import_dll Loading library x.dll (which is needed by L"C:\\Program Files (x86)\\Steam\\y.dll") failed (error c0000022).""", "- not loaded: x.dll, needed by y.dll (status c0000022)")]
    [InlineData("""0024:warn:module:load_dll Failed to load module L"x.dll"; status=c0000135""", "- not loaded: x.dll (status c0000135)")]
    [InlineData("""0024:warn:module:process_attach Initialization of L"x.dll" failed""", "- its start failed: x.dll")]
    [InlineData("""0024:warn:module:import_dll No implementation for x.dll.Function imported from L"C:\\y.dll", setting to 00006FFFFFF1C2D8""", "- function not there: x.dll.Function, needed by y.dll")]
    [InlineData("""0024:warn:module:LdrGetProcedureAddress "Function" (ordinal 0) not found in L"C:\\windows\\system32\\x.dll" """, "- function not there: x.dll.Function")]
    [InlineData("""0024:warn:module:LdrGetProcedureAddress (null) (ordinal 17) not found in L"C:\\x.dll" """, "- function not there: x.dll, ordinal 17")]
    [InlineData("wine: Call from 00006FFFFFF1C2D8 to unimplemented function x.dll.Function, aborting", "- a function that is not there was called: x.dll.Function")]
    [InlineData("""0024:trace:loaddll:build_module Loaded L"C:\\windows\\system32\\x.dll" at 00006FFFFC4B0000: builtin""", "- last library loaded: x.dll")]
    [InlineData("""0024:trace:loaddll:build_module Loaded L"C:/Steam/x.dll" at 00006FFFFC4B0000: native""", "- last library loaded: x.dll")]

    // The name of the function that wrote the line can be another one, and so can the number of the thread.
    [InlineData("""01a4:err:module:fixup_imports_ilonly Library x.dll (which is needed by L"y.exe") not found""", "- not found: x.dll, needed by y.exe")]

    // A decorated name of C++.
    [InlineData("""0024:warn:module:import_dll No implementation for x.dll.?Make@Thing@@SAPEAU1$0A@XZ imported from L"y.dll", setting to 0""", "- function not there: x.dll.?Make@Thing@@SAPEAU1$0A@XZ, needed by y.dll")]
    public void EachLineOfWinesLoaderIsSaid(string line, string said)
    {
        Take(line);

        Assert.Equal([Heading, said], _lines.Describe());
    }

    // A folder stands in front of every name, and none of it comes out.
    [Fact]
    public void OfAPathOnlyTheNameOfTheFileComesOut()
    {
        Take(
            "0024:err:module:import_dll Library x.dll (which is needed by L\"" + Folder + "y.dll\") not found",
            "0024:err:module:import_dll Library " + Folder + "x.dll (which is needed by L\"" + Folder + "y.dll\") not found",
            "0024:err:module:import_dll Loading library x.dll (which is needed by L\"" + Folder + "y.dll\") failed (error c0000022).",
            "0024:warn:module:import_dll No implementation for " + Folder + "x.dll.F imported from L\"" + Folder + "y.dll\", setting to 0",
            "0024:warn:module:process_attach Initialization of L\"" + Folder + "x.dll\" failed",
            "0024:warn:module:load_dll Failed to load module L\"" + Folder + "x.dll\"; status=c0000135",
            "0024:warn:module:LdrGetProcedureAddress \"F\" (ordinal 0) not found in L\"" + Folder + "x.dll\"",
            "wine: Call from 0 to unimplemented function " + Folder + "x.dll.F, aborting",
            "0024:trace:loaddll:build_module Loaded L\"" + Folder + "x.dll\" at 0: native");

        var said = _lines.Describe().ToList();

        Assert.Equal(
            [
                Heading,
                "- not found: x.dll, needed by y.dll",
                "- not loaded: x.dll, needed by y.dll (status c0000022)",
                "- function not there: x.dll.F, needed by y.dll",
                "- its start failed: x.dll",
                "- not loaded: x.dll (status c0000135)",
                "- function not there: x.dll.F",
                "- a function that is not there was called: x.dll.F",
                "- last library loaded: x.dll",
            ],
            said);
    }

    [Theory]
    [InlineData(@"C:\\made-up-walrus\\my library.dll")]
    [InlineData(@"C:\\made-up-walrus\\r\00f6bin.dll")]
    [InlineData(@"C:\\made-up-walrus\\\4e2d.dll")]
    [InlineData(@"C:\\made-up-walrus\\a\tb.dll")]
    [InlineData(@"C:\\made-up-walrus\\")]
    [InlineData(@"C:\\made-up-walrus\\walrus's.dll")]
    public void ANameThatIsNotPlainIsUnknown(string path)
    {
        Take("0024:warn:module:process_attach Initialization of L\"" + path + "\" failed");

        Assert.Equal([Heading, "- its start failed: unknown"], _lines.Describe());
    }

    // Wine cuts a long path and puts dots behind it. What is left can end in the name of a folder.
    [Fact]
    public void APathThatWineCutNamesNoFile()
    {
        Take("""0024:trace:loaddll:build_module Loaded L"C:\\made-up-walrus"... at 00006FFFFC4B0000: native""");

        Assert.Equal([Heading, "- last library loaded: unknown"], _lines.Describe());
    }

    [Fact]
    public void AFolderWithACharacterOutsideAsciiIsLeftOutLikeAnyOther()
    {
        Take("""0024:warn:module:process_attach Initialization of L"C:\\\4e2d\6587\\x.dll" failed""");

        Assert.Equal([Heading, "- its start failed: x.dll"], _lines.Describe());
    }

    [Theory]
    [InlineData(64, 128, true)]
    [InlineData(65, 129, false)]
    public void ANameHasABoundedLength(int library, int function, bool kept)
    {
        var name = new string('n', library);
        var called = new string('f', function);

        Take($"wine: Call from 0 to unimplemented function {name}.{called}, aborting");

        var said = kept ? $"{name}.{called}" : "unknown.unknown";
        Assert.Equal([Heading, "- a function that is not there was called: " + said], _lines.Describe());
    }

    [Theory]
    [InlineData("wine: Call from 0 to unimplemented function made up.dll.a function, aborting", "- a function that is not there was called: unknown.unknown")]
    [InlineData("wine: Call from 0 to unimplemented function x, aborting", "- a function that is not there was called: unknown")]
    [InlineData("""0024:warn:module:LdrGetProcedureAddress "a\nb" (ordinal 0) not found in L"x.dll" """, "- function not there: x.dll.unknown")]
    [InlineData("""0024:err:module:import_dll Library made up.dll (which is needed by L"y.dll") not found""", "- not found: unknown, needed by y.dll")]
    public void ALibraryOrAFunctionWithAnyOtherNameIsUnknown(string line, string said)
    {
        Take(line);

        Assert.Equal([Heading, said], _lines.Describe());
    }

    [Theory]
    [InlineData("""0024:fixme:module:process_attach Initialization of L"x.dll" failed""")]
    [InlineData("""0024:warn:file:process_attach Initialization of L"x.dll" failed""")]
    [InlineData("""warn:module:process_attach Initialization of L"x.dll" failed""")]
    [InlineData("""0024:trace:loaddll:free_modref Unloaded module L"x.dll" : builtin""")]
    [InlineData("""0024:warn:module:load_dll Looking for L"x.dll" in L"y" """)]
    [InlineData("""made-up-walrus 0024:warn:module:process_attach Initialization of L"x.dll" failed""")]
    [InlineData("made-up-walrus wine: Call from 0 to unimplemented function x.dll.F, aborting")]
    [InlineData("""0024:err:module:import_dll Library x.dll (which is needed by L"y.dll...""")]
    [InlineData("")]
    public void AnyOtherLineSaysNothing(string line)
    {
        Take(line);

        Assert.Equal([Nothing], _lines.Describe());
    }

    // What a program printed can look like anything. Only what the host captured from descriptor 2 is Wine's.
    [Theory]
    [InlineData(HostLineSource.GuestOutput, HostLogEntry.CapturedPrefix)]
    [InlineData(HostLineSource.GuestErrors, HostLogEntry.CapturedPrefix)]
    [InlineData(HostLineSource.Host, HostLogEntry.CapturedPrefix)]
    [InlineData(HostLineSource.Runtime, "")]
    public void ALineThatTheHostDidNotCaptureSaysNothing(HostLineSource source, string prefix)
    {
        var text = prefix + """0024:warn:module:process_attach Initialization of L"x.dll" failed""";

        _lines.OnLines(null, [new HostLogEntry(LogLevel.Warning, 1, text, source)]);

        Assert.Equal([Nothing], _lines.Describe());
    }

    [Fact]
    public void EachThingIsKeptOnceAndTheRestOnlyCounted()
    {
        var missing = Enumerable.Range(0, 45)
            .Select(index => string.Create(CultureInfo.InvariantCulture, $"0024:warn:module:process_attach Initialization of L\"l{index}.dll\" failed"))
            .ToArray();
        Take(missing);
        Take(missing);
        Take("""0024:trace:loaddll:build_module Loaded L"first.dll" at 0: builtin""", """0024:trace:loaddll:build_module Loaded L"last.dll" at 0: builtin""");

        var said = _lines.Describe().ToList();

        Assert.Equal(DockLoaderLines.MostKept + 3, said.Count);
        Assert.Equal((Heading, "- its start failed: l0.dll", "- its start failed: l39.dll"), (said[0], said[1], said[40]));
        Assert.Equal(["- more of these: 5", "- last library loaded: last.dll"], said[^2..]);
    }

    [Fact]
    public void AQuestionForAFunctionGivesWayToWhatCanSayWhyALoadFailed()
    {
        Take([.. Enumerable.Range(0, 45).Select(index => string.Create(
            CultureInfo.InvariantCulture, $"0024:warn:module:LdrGetProcedureAddress \"F{index}\" (ordinal 0) not found in L\"x.dll\""))]);
        Take("""0024:err:module:import_dll Library y.dll (which is needed by L"x.dll") not found""");

        var said = _lines.Describe().ToList();

        Assert.Equal(DockLoaderLines.MostKept + 2, said.Count);
        Assert.Equal(("- function not there: x.dll.F1", "- not found: y.dll, needed by x.dll", "- more of these: 6"), (said[1], said[^2], said[^1]));
    }

    // The record of a try: the report says what a refused load and a fault left, and Wine's lines follow it.
    [Fact]
    public async Task TheRecordHasWhatWinesLoaderSaidBehindTheReport()
    {
        using var phone = new DockRoundWorkspace();
        phone.DuringUnpacking = () =>
        {
            // Before the program there is nothing that is its own.
            phone.Host.RaiseLines(Captured("""0024:warn:module:process_attach Initialization of L"early.dll" failed"""));
            return Task.CompletedTask;
        };
        phone.Session.DuringLaunch = () =>
        {
            phone.Host.RaiseLines(
                Captured("""0024:trace:loaddll:build_module Loaded L"C:\\Steam\\steamclient64.dll" at 00006FFFFC4B0000: native"""),
                Captured("""0024:warn:module:process_attach Initialization of L"steamclient64.dll" failed"""));
            phone.End(68, [
                "dock-try: version 1", "dock-try: step arguments", "dock-try: step library",
                "dock-try: fault 3221225477 write-low steamclient64.dll 6699", "dock-try: loader-error 998", "dock-try: exit 68",
            ]);
        };

        // What was captured by the stop reaches the UI thread after it.
        phone.Session.DuringStop = () => phone.Dispatcher.PostBackground(() => phone.Host.RaiseLines(
            Captured("""0024:warn:module:load_dll Failed to load module L"C:\\Steam\\steamclient64.dll"; status=c0000005""")));

        await phone.FinishAsync(phone.Try.StartAsync, TestContext.Current.CancellationToken);

        var record = phone.Try.Record;
        Assert.Contains(
            "- steps: arguments, library\n- error of Windows' loader: 998\n- fault: 0xC0000005, write near address 0, in steamclient64.dll at 0x1A2B\n- library-size: not reported\n",
            record,
            StringComparison.Ordinal);
        Assert.Contains(
            "Other lines that the program wrote: 0 (counted only, kept nowhere)\nWhat Wine's loader said:\n- its start failed: steamclient64.dll\n- not loaded: steamclient64.dll (status c0000005)\n- last library loaded: steamclient64.dll\nFiles in the client folder",
            record,
            StringComparison.Ordinal);
        Assert.DoesNotContain("early", record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAStartedProgramTheRecordSaysNothingOfWinesLoader()
    {
        using var phone = new DockRoundWorkspace();
        phone.Session.LaunchFailure = "SystemFailure";
        phone.Session.DuringLaunch = () => phone.Host.RaiseLines(Captured("""0024:warn:module:process_attach Initialization of L"x.dll" failed"""));

        await phone.FinishAsync(phone.Try.StartAsync, TestContext.Current.CancellationToken);

        Assert.Contains("Result: The program could not start (SystemFailure).\n", phone.Try.Record, StringComparison.Ordinal);
        Assert.DoesNotContain("Wine's loader", phone.Try.Record, StringComparison.Ordinal);
    }

    private void Take(params string[] lines) => _lines.OnLines(null, [.. lines.Select(Captured)]);

    internal static HostLogEntry Captured(string line) =>
        new(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + line, HostLineSource.Runtime);
}
