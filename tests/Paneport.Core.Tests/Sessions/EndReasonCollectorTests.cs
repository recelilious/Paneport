// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// The causes of a game's end that captured lines and an exit code agree on (session-flow.md section 3).
public sealed class EndReasonCollectorTests
{
    private const string Library =
        "0024:err:module:import_dll Library example.dll (which is needed by L\"D:\\\\Example.exe\") not found";

    // The fork's paneport_window_log writes it: a line of the runtime's own, not a captured one.
    private const string Base = "main image: the program has no relocations, and its base 0x140000000 is taken";

    private const string DotNet = "0024:err:mscoree:CLRRuntimeInfo_GetRuntimeHost Wine Mono is not installed";
    private const string Function =
        "wine: Unimplemented function example.dll.DoIt called at address 00006FFFFFF1C2D8 (thread 0024), starting debugger...";

    private const string Call =
        "wine: Call from 00006FFFFFF1C2D8 (Example.exe+00001000) to unimplemented function example.dll.DoIt, aborting";

    private const string Crash =
        "wine: Unhandled page fault on read access to 0000000000000000 at address 0000000140001000 (thread 0024), starting debugger...";

    // The same from a 32-bit program.
    private const string Crash32 =
        "wine: Unhandled page fault on read access to 00000000 at address 00401000 (thread 0024), starting debugger...";

    [Theory]
    [InlineData(Library, 0xC0000135L, EndCause.MissingLibrary, "example.dll")]
    [InlineData(Library, -1073741515L, EndCause.MissingLibrary, "example.dll")]
    [InlineData(Base, 0xC0000018L, EndCause.TakenBase, null)]
    [InlineData(DotNet, 1L, EndCause.DotNet, null)]
    [InlineData(DotNet, 0xFFFFFFFFL, EndCause.DotNet, null)]
    [InlineData(DotNet, -1L, EndCause.DotNet, null)]
    [InlineData(Function, 0x80000100L, EndCause.MissingFunction, "example.dll.DoIt")]
    [InlineData(Call, 0x80000100L, EndCause.MissingFunction, "example.dll.DoIt")]
    [InlineData(Crash, 0xC0000005L, EndCause.Crash, null)]
    [InlineData(Crash32, 0xC0000005L, EndCause.Crash, null)]
    [InlineData(Crash, 0xE0434352L, EndCause.Crash, null)]
    public void ALineAndACodeThatFitsNameACause(string line, long code, EndCause cause, string? name)
    {
        var found = Collect(line).Find(code, startFailed: false);

        Assert.Equal(new EndReason(cause, name, code), found);
        Assert.NotEmpty(found!.Describe());
    }

    [Theory]
    [InlineData(Library, 0xC0000005L)]
    [InlineData(Library, 0L)]
    [InlineData(Base, 0xC0000135L)]
    [InlineData(Base, 0L)]
    [InlineData(DotNet, 0L)]
    [InlineData(Function, 0xC0000005L)]
    [InlineData(Function, 0L)]
    [InlineData(Call, 0xC0000005L)]
    [InlineData(Call, 0L)]
    [InlineData(Crash, 1L)]
    [InlineData(Crash, 0x80000100L)]
    [InlineData(Crash, 0L)]
    [InlineData("0024:fixme:something nothing to see", 0xC0000135L)]
    public void ALineThatDidNotEndTheGameNamesNoCause(string line, long code) =>
        Assert.Null(Collect(line).Find(code, startFailed: false));

    [Theory]
    [InlineData(Library)]
    [InlineData(Base)]
    [InlineData(DotNet)]
    [InlineData(Function)]
    [InlineData(Call)]
    [InlineData(Crash)]
    public void WithoutACodeOnlyAFailedStartForDotNetHasACause(string line)
    {
        Assert.Null(Collect(line).Find(null, startFailed: false));
        Assert.Equal(line == DotNet, Collect(line).Find(null, startFailed: true) is { Cause: EndCause.DotNet });
    }

    [Fact]
    public void TheCauseWhoseCodeIsExactComesFirst()
    {
        var both = Collect(DotNet, Library, Crash);

        Assert.Equal(EndCause.MissingLibrary, both.Find(0xC0000135, startFailed: true)!.Cause);
        Assert.Equal(EndCause.DotNet, both.Find(0xC0000005, startFailed: false)!.Cause);
    }

    [Fact]
    public void TheCallThatNothingHandledNamesTheMissingFunction()
    {
        var other = Call.Replace("DoIt", "Other", StringComparison.Ordinal);

        Assert.Equal("example.dll.DoIt", Collect(other, Call).Find(0x80000100, startFailed: false)!.Name);
        Assert.Equal("example.dll.DoIt", Collect(Call, Function, other).Find(0x80000100, startFailed: false)!.Name);
    }

    [Fact]
    public void OnlyCapturedLinesAndTheRuntimesOwnCount()
    {
        var reasons = new EndReasonCollector();
        reasons.Add(
        [
            new HostLogEntry(LogLevel.Warning, 1, Library),
            new HostLogEntry(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + Library, HostLineSource.GuestErrors, 7),
            new HostLogEntry(LogLevel.Error, 1, Base),
            new HostLogEntry(LogLevel.Error, 1, Base, HostLineSource.GuestOutput, 7),
            new HostLogEntry(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + Base, HostLineSource.Runtime),
        ]);

        Assert.Null(reasons.Find(0xC0000135, startFailed: false));
        Assert.Null(reasons.Find(0xC0000018, startFailed: true));
    }

    [Theory]
    [InlineData("C:\\private folder\\sub/example.dll", "example.dll")]
    [InlineData("exa\tmple\u0007\u202E.dll", "example.dll")]
    public void ALibrarysNameKeepsNoPathAndNoControlCharacter(string given, string kept)
    {
        var found = Collect($"err: Library {given} (which is needed by \"x\") not found").Find(0xC0000135, startFailed: false);

        Assert.Equal(kept, found!.Name);
    }

    [Fact]
    public void AVeryLongNameIsCut()
    {
        var found = Collect($"err: Unimplemented function {new string('a', 5000)} called").Find(0x80000100, startFailed: false);

        Assert.Equal(EndReasonCollector.MaxNameLength, found!.Name!.Length);
    }

    [Theory]
    [InlineData("The program ended before it finished its start, with exit code 0xc0000135.", 0xC0000135L)]
    [InlineData("... with exit code 0x1.", 1L)]
    [InlineData("with exit code 0x", null)]
    [InlineData("with exit code 0x123456789.", null)]
    [InlineData("with exit code 0x12g.", null)]
    [InlineData("The program did not finish its start within 120000 ms.", null)]
    public void TheCodeOfAFailedStartIsReadFromTheHostsMessage(string message, long? code) =>
        Assert.Equal(code, EndReasonCollector.ExitCodeIn(message));

    private static EndReasonCollector Collect(params string[] lines)
    {
        var reasons = new EndReasonCollector();
        reasons.Add([.. lines.Select(line => new HostLogEntry(
            LogLevel.Warning, 1, line == Base ? line : HostLogEntry.CapturedPrefix + line, HostLineSource.Runtime))]);
        return reasons;
    }
}
