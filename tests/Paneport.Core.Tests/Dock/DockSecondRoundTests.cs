// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Downloads;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// The second round of the first try (docs/design/dock-host.md sections 7.6 and 10): when the page offers it,
// what it starts, and that nothing of its prefix stays.
public sealed class DockSecondRoundTests : IDisposable
{
    private const string First = "Round 1 first: round 2 is offered only after the first try has passed with exactly this candidate.";
    private const string Done = "The whole round went through: no answer ended it, and the client was shut down.";
    private const string Relaunch =
        "This launch of Paneport has used its one Windows session. For another try, close Paneport in the app switcher and open it again. The downloaded packages are kept.";

    private readonly DockRoundWorkspace _phone = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DockTry Try => _phone.Try;

    public void Dispose() => _phone.Dispose();

    [Fact]
    public async Task ItIsOfferedAfterTheFirstRoundPassedAndTheAppWasOpenedAgain()
    {
        AssertNotOffered(First);

        _phone.Session.DuringLaunch = () => _phone.End(81, DockRoundWorkspace.FirstRoundReport);
        await FinishAsync(Try.StartAsync);

        // One launch has one session, so this one offers it and cannot start it.
        Assert.True(Try.IsSecondRoundOffered);
        Assert.False(Try.CanStartSecondRound);
        Assert.Equal(
            "The first try has passed with this candidate. Each round needs a new launch: close Paneport in the app switcher, open it again and come back to this page first.",
            Try.SecondRoundNote);
        await FinishAsync(Try.StartSecondRoundAsync);
        Assert.Equal(["Start", "Launch", "Stop"], _phone.Session.Calls);

        _phone.Launch();

        Assert.True(Try.CanStartSecondRound);
        Assert.Equal("The first try has passed with this candidate.", Try.SecondRoundNote);
        Assert.Equal("Run round 2 (the packages are on this iPhone)", Try.SecondRoundLabel);

        // Nothing has started by itself.
        Assert.Empty(_phone.Calls);
        Assert.Empty(_phone.Session.Calls);
        Assert.Empty(Try.Status);
    }

    [Fact]
    public async Task ThePageShowsTheRoundAndNamesEveryFactOfIt()
    {
        await _phone.PassFirstRoundAsync(Token);
        var report = Report("dockhost_second_round");
        Footprint(1_024);
        List<string> said = [];
        Try.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DockTry.Status))
            {
                said.Add(Try.Status);
            }
        };
        _phone.Session.DuringLaunch = () =>
        {
            _phone.Write("ssfn1234567890");
            _phone.Write("config/config.vdf");
            Footprint(2_000);
            _phone.Time.Advance(TimeSpan.FromSeconds(2));
            Footprint(1_100);
            File.WriteAllText(
                Path.Combine(_phone.Prefix, "system.reg"),
                "WINE REGISTRY Version 2\n\n[Software\\\\Wow6432Node\\\\Valve\\\\Steam] 1734900000\n\"SteamPID\"=dword:00000020\n");
            _phone.End(81, report);
        };

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal(["Unpack into dock-second-round", "ClearToken", "CleanCache"], _phone.Calls);
        Assert.Equal(["Start", "Launch", "Stop"], _phone.Session.Calls);
        Assert.Equal(
            [
                "Checking the downloaded packages.", "Unpacking and checking the files.", "Starting the Windows session.", "Running round 2, a session without an account.",
                "Stopping the Windows session.", "Listing and deleting the files of round 2.", Done + Environment.NewLine + Relaunch,
            ],
            said);
        var lines = Try.Record.Split('\n');
        Assert.Equal(
            [
                "Round 2: a session without an account",
                "Candidate: 1700000000",
                "Package one.zip: matches",
                "Package two.zip: matches",
                "Library: from two.zip, 1234 bytes",
                "Library SHA-256: " + new string('a', 64),
                "SHA-256 of the list of unpacked files: " + new string('b', 64),
                "Result: " + Done,
                "Where the round ended: nothing ended it early",
                "Last call: C1",
                "Connected to Steam, as the client says (value-u5): yes. Events: connected (events-e1) 1, connecting failed (events-e2) 1, connection ended (events-e3) 1.",
                "Exit code: 81",
                "Exit code in the report: 81, the same as that of the process.",
                "Times: download 0.0 s, unpacking 0.0 s, session start 0.0 s, program 2.0 s",
                "Footprint: 1024 MiB before, 2000 MiB at the peak of four readings a second, 1100 MiB after",
                "Memory limit: 6144 MiB",
                "JIT pool: 512 MiB granted; the host does not report how much of it is used",
                $"Report of the program: {report.Count(line => line.StartsWith("dock-try: ", StringComparison.Ordinal))} lines",
                "- steps: arguments, library, exports, object, session, interfaces, events, answers, shutdown",
                "- ended-at: none",
                "- shutdown: whole",
                "- value-u5: yes",
            ],
            lines[..22]);
        Assert.Contains("- answer-u4: passed", lines);
        Assert.Contains("- guard-c7: passed", lines);
        Assert.Contains("- time-answers: 0", lines);
        Assert.Equal(
            [
                "Nothing of this report is an address, a path or a text of the library.",
                @"Registry, SteamPID under HKLM\SOFTWARE\WOW6432Node\Valve\Steam: absent before the session, present after it. The value is not read.",
                "What Wine's loader said: nothing",
                "Files in the client folder that were not unpacked, before the cleanup:",
                "- config/config.vdf",
                "- ssfn<digits 1>",
                "Windows files of the round: deleted.",
                string.Empty,
            ],
            lines[^8..]);
        AssertNothingIsLeft();

        // It is still offered, and the next one needs a launch of its own.
        Assert.True(Try.IsSecondRoundOffered);
        Assert.False(Try.CanStartSecondRound);
        Assert.True(_phone.Launch().CanStartSecondRound);
    }

    [Fact]
    public async Task TheProgramGetsTheArgumentsOfTheRoundAndAPrefixOfItsOwn()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));

        await FinishAsync(Try.StartSecondRoundAsync);

        var config = _phone.Session.Config!;
        Assert.Equal("dockhost.exe", config.Program);
        Assert.Equal(
            ["--second-round", "--client", @"C:\Program Files (x86)\Steam", "--library", "1234:" + new string('a', 64), "--build", "1700000000"],
            config.Arguments);
        Assert.True(config.CapturesOutput);
        Assert.Equal(["LANG", "LC_ALL", "WINEDEBUG"], config.Environment.Select(pair => pair.Key));
        Assert.Equal("warn+module,trace+loaddll", config.Environment.Single(pair => pair.Key == "WINEDEBUG").Value);
        Assert.Equal((DockRoundPrefix.Name, _phone.Prefix), (Path.GetFileName(config.ShaderCacheFolder), _phone.Session.PrefixFolder));
        Assert.Equal(["dock-try", "dock-second-round"], _phone.Prefixes);
        Assert.False(TitleId.TryParse(DockRoundPrefix.Name, out _));
        Assert.DoesNotContain(DockRoundPrefix.Name, new[] { PrefixNames.Shared, DockTry.PrefixName });
    }

    // A candidate is set and no first round has passed: no way starts the second one, also not one that leaves
    // the button out and calls its command or the round itself.
    [Fact]
    public async Task WithoutAPassedFirstRoundNothingStartsTheSecond()
    {
        var page = new DockTryViewModel(Try, _phone.Log);
        Assert.True(page.StartCommand.CanExecute(null));
        Assert.False(page.StartSecondRoundCommand.CanExecute(null));

        await FinishAsync(Try.StartSecondRoundAsync);
        await FinishAsync(() => page.StartSecondRoundCommand.ExecuteAsync(null));

        AssertNotOffered(First);
        AssertNothingStarted();
        Assert.Empty(Try.Record);
    }

    // A first round that ended in any other way than whole, with 81 and the known report, gives no pass.
    [Theory]
    [InlineData(81, 0, 25, "- exit 81")]
    [InlineData(81, 1, 26, "- version 1")]
    [InlineData(81, 0, 0, "- no report")]
    [InlineData(82, 0, 26, "- another code of the process")]
    [InlineData(0, 0, 26, "- a code that is none of the program's")]
    public async Task OnlyAWholeFirstRoundCounts(long code, int from, int to, string what)
    {
        Assert.NotEmpty(what);
        _phone.Session.DuringLaunch = () => _phone.End(code, DockRoundWorkspace.FirstRoundReport.Take(to).Skip(from));

        await FinishAsync(Try.StartAsync);

        AssertNotOffered(First);
        _phone.Launch();
        AssertNotOffered(First);
    }

    [Fact]
    public async Task AFirstRoundWithoutOneFactOrWithTheSecondOnesReportDoesNotCount()
    {
        _phone.Session.DuringLaunch = () => _phone.End(81, DockRoundWorkspace.FirstRoundReport.Where(line => !line.Contains("close-byte", StringComparison.Ordinal)));
        await FinishAsync(Try.StartAsync);
        AssertNotOffered(First);

        _phone.Launch();
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartAsync);
        AssertNotOffered(First);
    }

    [Fact]
    public async Task AFirstRoundWhoseSessionDidNotStopDoesNotCount()
    {
        _phone.Session.StopFailure = "System";
        _phone.Session.DuringLaunch = () => _phone.End(81, DockRoundWorkspace.FirstRoundReport);

        await FinishAsync(Try.StartAsync);

        AssertNotOffered(First);
    }

    // The code and a whole report are not enough: what the round looked for has to be in it.
    [Theory]
    [InlineData("library-size 1234", "library-size unknown")]
    [InlineData("export-x2 found", "export-x2 unknown")]
    [InlineData("export-x3 found", "export-x3 missing")]
    [InlineData("object given", "object unknown")]
    [InlineData("failure-code 0", "failure-code unknown")]
    [InlineData("guard passed", "guard unknown")]
    [InlineData("guard passed", "guard entry-3")]
    [InlineData("close-byte 1", "close-byte unknown")]
    [InlineData("threads-after 4", "threads-after unknown", true)]
    public async Task AFirstRoundWithAnUnknownFactDoesNotCount(string line, string other, bool counts = false)
    {
        _phone.Session.DuringLaunch = () => _phone.End(
            81, DockRoundWorkspace.FirstRoundReport.Select(own => own == "dock-try: " + line ? "dock-try: " + other : own));

        await FinishAsync(Try.StartAsync);

        Assert.Equal(counts, Try.IsSecondRoundOffered);
    }

    // A later first round that does not pass takes the pass back.
    [Fact]
    public async Task AFirstRoundThatRunsAgainHasToPassAgain()
    {
        await _phone.PassFirstRoundAsync(Token);
        Assert.True(Try.CanStartSecondRound);
        _phone.Session.DuringLaunch = () => _phone.End(-1073741819, DockRoundWorkspace.FirstRoundReport.Take(9));

        await FinishAsync(Try.StartAsync);

        AssertNotOffered(First);
        Assert.False(File.Exists(_phone.PassFile));
    }

    [Theory]
    [InlineData("1700000001", false)]
    [InlineData("1700000000", true)]
    public async Task AnotherCandidateNeedsAFirstRoundOfItsOwn(string version, bool otherPackages)
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.SetCandidate(version, otherPackages);

        _phone.Launch();

        AssertNotOffered(First + " The note that it passed belongs to another candidate.");
        await FinishAsync(Try.StartSecondRoundAsync);
        AssertNothingStarted();
    }

    [Theory]
    [InlineData("")]
    [InlineData("robin")]
    [InlineData("paneport-dock-first-round 2\n")]
    [InlineData(null)]
    public async Task ADamagedNoteIsNone(string? content)
    {
        await _phone.PassFirstRoundAsync(Token);
        var whole = await File.ReadAllTextAsync(_phone.PassFile, Token);
        var texts = content is not null
            ? [content]
            : Enumerable.Range(0, whole.Length).Select(length => whole[..length])
                .Concat([whole + "\n", " " + whole, whole + whole, whole.Replace("\n", "\r\n", StringComparison.Ordinal), whole.Replace("81", "82", StringComparison.Ordinal), whole + new string('x', 2000)]);
        foreach (var text in texts)
        {
            await File.WriteAllTextAsync(_phone.PassFile, text, Token);

            _phone.Launch();

            AssertNotOffered(First + " The note that it passed cannot be read.");
        }

        await FinishAsync(Try.StartSecondRoundAsync);
        AssertNothingStarted();
    }

    [Fact]
    public async Task AFolderInThePlaceOfTheNoteIsNoneAndTheNextPassReplacesIt()
    {
        Directory.CreateDirectory(Path.Combine(_phone.PassFile, "robin"));
        _phone.Launch();
        AssertNotOffered(First + " The note that it passed cannot be read.");

        await _phone.PassFirstRoundAsync(Token);

        Assert.True(Try.CanStartSecondRound);
    }

    [Fact]
    public async Task ALinkInThePlaceOfTheNoteIsNoneAndTheNextPassReplacesItAlone()
    {
        var elsewhere = Path.Combine(_phone.Root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        await File.WriteAllTextAsync(Path.Combine(elsewhere, "game.sav"), "a player's own", Token);
        Directory.CreateDirectory(Path.GetDirectoryName(_phone.PassFile)!);
        Assert.True(LinkSupport.TryCreateFolderLink(_phone.PassFile, elsewhere));
        _phone.Launch();
        AssertNotOffered(First + " The note that it passed cannot be read.");

        await _phone.PassFirstRoundAsync(Token);

        Assert.True(Try.CanStartSecondRound);
        Assert.True(File.Exists(Path.Combine(elsewhere, "game.sav")));
    }

    // The file behind the link is the right note, so only the look at the link itself refuses it.
    [Fact]
    public async Task ALinkToARightNoteIsNone()
    {
        await _phone.PassFirstRoundAsync(Token);
        var elsewhere = Path.Combine(_phone.Root, "elsewhere.txt");
        File.Move(_phone.PassFile, elsewhere);
        if (!LinkSupport.TryCreateFileLink(_phone.PassFile, elsewhere))
        {
            Assert.Skip("This machine does not let a test create a symbolic link to a file.");
        }

        _phone.Launch();

        AssertNotOffered(First + " The note that it passed cannot be read.");
        await FinishAsync(Try.StartSecondRoundAsync);
        AssertNothingStarted();
    }

    // The note holds what the round needs to know, and nothing else.
    [Fact]
    public async Task TheNoteHoldsTheValuesOfTheCandidateAlone()
    {
        await _phone.PassFirstRoundAsync(Token);

        Assert.Equal(
            $"""
            paneport-dock-first-round 1
            version 1700000000
            packages {DockRoundPass.PackagesOf(_phone.Candidate!.Build)}
            library {new string('a', 64)}
            unpacked-files {new string('b', 64)}
            exit 81
            report 1

            """.ReplaceLineEndings("\n"),
            await File.ReadAllTextAsync(_phone.PassFile, Token));
        Assert.Equal([_phone.PassFile], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(_phone.PassFile)!));
    }

    // A later round asks for the pass of round 2, so that round 2 need not run again for it. A first round
    // that runs again leaves it alone.
    [Fact]
    public async Task ASecondRoundThatPassedIsNotedAndTheNoteOfTheFirstStaysAsItWas()
    {
        await _phone.PassFirstRoundAsync(Token);
        var first = await File.ReadAllTextAsync(_phone.PassFile, Token);
        var written = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(_phone.PassFile, written);

        await PassSecondRoundAsync();

        Assert.Equal(
            $"""
            paneport-dock-second-round 1
            version 1700000000
            packages {DockRoundPass.PackagesOf(_phone.Candidate!.Build)}
            library {new string('a', 64)}
            unpacked-files {new string('b', 64)}
            exit 81
            report 2

            """.ReplaceLineEndings("\n"),
            await File.ReadAllTextAsync(_phone.SecondPassFile, Token));
        Assert.Equal((first, written), (await File.ReadAllTextAsync(_phone.PassFile, Token), File.GetLastWriteTimeUtc(_phone.PassFile)));
        // Beside the note of round 2 stands what U20 gave, which the page of round 3 says before
        // its tap.
        var emptyFolder = Path.Combine(Path.GetDirectoryName(_phone.PassFile)!, "second-round-u20.txt");
        Assert.Equal("expected\n", await File.ReadAllTextAsync(emptyFolder, Token));
        Assert.Equal(
            [_phone.PassFile, emptyFolder, _phone.SecondPassFile],
            Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(_phone.PassFile)!).Order(StringComparer.Ordinal));
        Assert.Equal(DockRoundPassState.Passed, SecondPass().Read(_phone.Candidate.Build));
        Assert.True(SecondPass().IsFor(_phone.Candidate.Build, _phone.Unpacking.Client!));

        await _phone.PassFirstRoundAsync(Token);
        Assert.Equal(DockRoundPassState.Passed, SecondPass().Read(_phone.Candidate.Build));
    }

    // The note of an earlier pass goes as soon as the round runs again, and only a new pass brings one back.
    // Each row changes one line of a whole report, or takes it out.
    [Theory]
    [InlineData(81, "version", "1")]
    [InlineData(81, "exit", null)]
    [InlineData(-1073741819, "exit", null)]
    [InlineData(82, "exit", "81")]
    [InlineData(81, "value-u5", null)]
    [InlineData(81, "ended-at", "c2")]
    [InlineData(81, "answer-u20", "unknown")]
    [InlineData(81, "guard-c7", "unknown")]
    [InlineData(81, "export-x2", "missing")]
    [InlineData(81, "object", "unknown")]
    [InlineData(81, "library-size", "unknown")]
    [InlineData(81, "library-sha256", "unknown")]
    [InlineData(81, "failure-code", "unknown")]
    public async Task ASecondRoundThatDidNotPassLeavesNoNoteOfItsOwn(long code, string name, string? value)
    {
        await _phone.PassFirstRoundAsync(Token);
        await PassSecondRoundAsync();
        Assert.True(File.Exists(_phone.SecondPassFile));
        var whole = Report("dockhost_second_round");
        var start = $"dock-try: {name} ";
        Assert.Single(whole, line => line.StartsWith(start, StringComparison.Ordinal));
        _phone.Session.DuringLaunch = () => _phone.End(
            code,
            whole.Select(line => !line.StartsWith(start, StringComparison.Ordinal) ? line : value is null ? null : start + value).OfType<string>());

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.False(File.Exists(_phone.SecondPassFile));
        Assert.True(File.Exists(_phone.PassFile));
    }

    [Fact]
    public async Task ASecondRoundWhoseSessionDidNotStopLeavesNoNote()
    {
        await _phone.PassFirstRoundAsync(Token);
        await PassSecondRoundAsync();
        Assert.True(File.Exists(_phone.SecondPassFile));
        _phone.Session.StopFailure = "System";
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.False(File.Exists(_phone.SecondPassFile));
        Assert.True(File.Exists(_phone.PassFile));
    }

    [Theory]
    [InlineData("1700000001", false)]
    [InlineData("1700000000", true)]
    public async Task ThePassOfTheSecondRoundIsNotThatOfAnotherCandidate(string version, bool otherPackages)
    {
        await _phone.PassFirstRoundAsync(Token);
        await PassSecondRoundAsync();

        _phone.SetCandidate(version, otherPackages);

        Assert.Equal(DockRoundPassState.Other, SecondPass().Read(_phone.Candidate!.Build));
        Assert.False(SecondPass().IsFor(_phone.Candidate.Build, _phone.Unpacking.Client!));
    }

    // Neither round takes the other's note, nor one that differs from its own form.
    [Fact]
    public async Task ANoteOfTheOtherRoundOrADamagedOneIsNone()
    {
        await _phone.PassFirstRoundAsync(Token);
        await PassSecondRoundAsync();
        var first = await File.ReadAllTextAsync(_phone.PassFile, Token);
        var second = await File.ReadAllTextAsync(_phone.SecondPassFile, Token);

        foreach (var text in new[]
        {
            first,
            second.Replace("report 2", "report 1", StringComparison.Ordinal),
            second.Replace("second-round", "first-round", StringComparison.Ordinal),
            second[..^1],
            string.Empty,
        })
        {
            await File.WriteAllTextAsync(_phone.SecondPassFile, text, Token);
            Assert.Equal(DockRoundPassState.Damaged, SecondPass().Read(_phone.Candidate!.Build));
        }

        await File.WriteAllTextAsync(_phone.PassFile, second, Token);
        _phone.Launch();

        AssertNotOffered(First + " The note that it passed cannot be read.");
    }

    // The page can stay open while a program changes the note, so the tap reads it again.
    [Fact]
    public async Task TheTapReadsTheNoteAgain()
    {
        await _phone.PassFirstRoundAsync(Token);
        File.Delete(_phone.PassFile);
        Assert.True(Try.CanStartSecondRound);

        await FinishAsync(Try.StartSecondRoundAsync);

        AssertNotOffered(First);
        AssertNothingStarted();
    }

    [Theory]
    [InlineData('c', 'b')]
    [InlineData('a', 'c')]
    public async Task OtherUnpackedFilesThanThoseOfTheFirstRoundStartNothing(char library, char list)
    {
        await _phone.PassFirstRoundAsync(Token);
        await PassSecondRoundAsync();
        _phone.Unpacking = new(new DockTryClient("two.zip", 1234, new string(library, 64), new string(list, 64), ["steamclient64.dll"]));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal("Round 1 first: the unpacked files are not those with which the first try passed. Run the first try again.", Try.Status);
        Assert.Empty(_phone.Session.Calls);
        AssertNotOffered(First);
        Assert.False(File.Exists(_phone.SecondPassFile));
        AssertNothingIsLeft();
        Assert.True(Try.CanStart);
    }

    [Fact]
    public async Task ASavedOrAnEarlierSignInStartsNothing()
    {
        await _phone.PassFirstRoundAsync(Token);
        await SaveSignInAsync();

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal("This test runs without a Steam sign-in. Sign out of Steam in Settings, close Paneport and open it again.", Try.Status);
        AssertNothingStarted();

        await _phone.SignIns.DeleteAsync(Token);
        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal("Close Paneport and open it again, then start this test first.", Try.Status);
        AssertNothingStarted();
    }

    [Fact]
    public async Task ATokenThatAppearsDuringTheUnpackingStopsTheRoundBeforeItsSession()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.DuringUnpacking = SaveSignInAsync;

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.StartsWith("This test runs without a Steam sign-in.", Try.Status, StringComparison.Ordinal);
        Assert.Empty(_phone.Session.Calls);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task WithoutJitOrWithTheSessionTakenNothingStarts()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Host.JitStatus = new JitStatus { State = JitState.DebuggerAttached };
        await FinishAsync(Try.StartSecondRoundAsync);
        Assert.Equal("Enable JIT first, then start the try again.", Try.Status);

        Assert.True(_phone.LaunchSession.TryHold(SessionUser.Game));
        Assert.False(Try.CanStartSecondRound);
        Assert.True(Try.IsSecondRoundOffered);
        await FinishAsync(Try.StartSecondRoundAsync);

        AssertNothingStarted();
        _phone.LaunchSession.Release(SessionUser.Game);
        Assert.True(Try.CanStartSecondRound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("System")]
    public async Task NoSignInCanBeginUntilTheSessionHasStopped(string? stopFailure)
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.StopFailure = stopFailure;
        _phone.Session.DuringLaunch = () =>
        {
            Assert.False(_phone.SignIns.TryBeginSignIn());
            _phone.End(81, Report("dockhost_second_round"));
        };

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal(stopFailure is null, _phone.SignIns.TryBeginSignIn());
    }

    [Fact]
    public async Task TheKeptPackagesAreUsedAgainAndOnlyOneThatIsNoLongerWholeIsFetched()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartSecondRoundAsync);
        Assert.DoesNotContain(_phone.Calls, call => call.StartsWith("get ", StringComparison.Ordinal));
        Assert.True(File.Exists(_phone.PackageFile("one.zip")));

        await File.WriteAllTextAsync(_phone.PackageFile("two.zip"), "damaged", Token);
        _phone.Launch();
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartSecondRoundAsync);
        Assert.Equal(["get two.zip"], _phone.Calls.Where(call => call.StartsWith("get ", StringComparison.Ordinal)));

        File.Delete(_phone.PackageFile("one.zip"));
        Assert.Equal("Download 3.0 KB and run round 2", _phone.Launch().SecondRoundLabel);
    }

    // What a crash of the app left: the prefix, one that was never finished and the shader cache.
    [Fact]
    public async Task WhatACrashLeftIsDeletedBeforeTheNextRoundMakesItsPrefix()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Write("old/left.txt");
        Directory.CreateDirectory(Path.Combine(_phone.PrefixesRoot, ".staging-dock-second-round", "drive_c"));
        Directory.CreateDirectory(Path.Combine(_phone.Root, "shaders", "dock-second-round"));
        _phone.DuringUnpacking = () =>
        {
            Assert.False(File.Exists(Path.Combine(_phone.ClientFolder, "old", "left.txt")));
            Assert.Equal(["dock-second-round"], Names(_phone.PrefixesRoot).Where(name => name != "dock-try"));
            Assert.Empty(Names(Path.Combine(_phone.Root, "shaders")).Where(name => name != "dock-try").ToList());
            return Task.CompletedTask;
        };
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.StartsWith(Done, Try.Status, StringComparison.Ordinal);
        AssertNothingIsLeft();
    }

    // The other prefixes and what a link in this one leads to stay.
    [Fact]
    public async Task TheDeletionFollowsNoLinkAndTouchesNoOtherPrefix()
    {
        await _phone.PassFirstRoundAsync(Token);
        var saves = Path.Combine(_phone.Root, "saves");
        Directory.CreateDirectory(saves);
        await File.WriteAllTextAsync(Path.Combine(saves, "game.sav"), "a player's own", Token);
        var other = Path.Combine(_phone.PrefixesRoot, "shared");
        Directory.CreateDirectory(other);
        _phone.Session.DuringLaunch = () =>
        {
            Assert.True(LinkSupport.TryCreateFolderLink(Path.Combine(_phone.ClientFolder, "userdata"), saves));
            _phone.End(81, Report("dockhost_second_round"));
        };

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal("a player's own", await File.ReadAllTextAsync(Path.Combine(saves, "game.sav"), Token));
        Assert.True(Directory.Exists(other));
        Assert.True(Directory.Exists(Path.Combine(_phone.PrefixesRoot, "dock-try")));
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task ASessionThatDoesNotStopKeepsItsFilesForTheNextLaunch()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.StopFailure = "System";
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.StartsWith(Done, Try.Status, StringComparison.Ordinal);
        Assert.Contains("Close Paneport now.", Try.Status, StringComparison.Ordinal);
        Assert.Contains("Windows files of the round: not listed and not deleted, because the session did not stop. The next launch of Paneport deletes them.\n", Try.Record, StringComparison.Ordinal);
        Assert.DoesNotContain("Files in the client folder", Try.Record, StringComparison.Ordinal);
        Assert.Contains("absent before the session, not known after it.", Try.Record, StringComparison.Ordinal);
        Assert.DoesNotContain("CleanCache", _phone.Calls);
        Assert.True(Directory.Exists(_phone.ClientFolder));

        // As the developer menu does at launch.
        Assert.Null(await new DockRoundPrefix(new FakePrefixInstaller { Root = _phone.PrefixesRoot }, Path.Combine(_phone.Root, "shaders"), _phone.Log).DeleteAsync());
        AssertNothingIsLeft();
    }

    // The record says so, and no round begins over what is left.
    [Fact]
    public async Task ADeletionThatFailsIsSaidAndHoldsTheNextRoundBack()
    {
        await _phone.PassFirstRoundAsync(Token);
        IDisposable? hold = null;
        _phone.Session.DuringLaunch = () =>
        {
            _phone.Write("held/file.txt");
            hold = Hold(Path.Combine(_phone.ClientFolder, "held"));
            _phone.End(81, Report("dockhost_second_round"));
        };
        try
        {
            await FinishAsync(Try.StartSecondRoundAsync);

            Assert.StartsWith(Done, Try.Status, StringComparison.Ordinal);
            Assert.Matches(@"\nWindows files of the round: not all deleted \([A-Za-z]+\)\. The next launch of Paneport tries again\.\n\z", Try.Record);

            _phone.Launch();
            await FinishAsync(Try.StartSecondRoundAsync);

            Assert.Matches(@"\AThe files that an earlier round 2 left could not be deleted \([A-Za-z]+\)\.\z", Try.Status);
            Assert.Empty(_phone.Session.Calls);
        }
        finally
        {
            hold?.Dispose();
        }

        _phone.Launch();
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartSecondRoundAsync);
        Assert.StartsWith(Done, Try.Status, StringComparison.Ordinal);
        AssertNothingIsLeft();
    }

    [Theory]
    [InlineData("unpacking")]
    [InlineData("fault")]
    [InlineData("start")]
    [InlineData("launch")]
    [InlineData("page")]
    public async Task NothingOfThePrefixStaysAfterAFailure(string where)
    {
        await _phone.PassFirstRoundAsync(Token);
        switch (where)
        {
            case "unpacking":
                _phone.Unpacking = new DockTryUnpacking(null, "The packages do not hold what they should.");
                break;
            case "fault":
                _phone.DuringUnpacking = () => throw new IOException("The test fails the unpacking.");
                break;
            case "start":
                _phone.Session.StartFailure = "System";
                break;
            case "launch":
                _phone.Session.LaunchFailure = "System";
                break;
            default:
                Try.PropertyChanged += (_, change) =>
                {
                    if (change.PropertyName == nameof(DockTry.Status) && Try.Status is "Running round 2, a session without an account." or "Listing and deleting the files of round 2.")
                    {
                        throw new InvalidOperationException("The test fails the page.");
                    }
                };
                break;
        }

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Equal(
            where switch
            {
                "unpacking" => "The packages do not hold what they should.",
                "fault" => "The try failed (IOException).",
                "start" => "The Windows session could not start (System).",
                "launch" => "No result: the program gave no report. The program could not start (System).",
                _ => "No result: the program gave no report. The try failed (InvalidOperationException).",
            },
            Try.Status.ReplaceLineEndings("\n").Split('\n')[0]);
        Assert.Contains("Windows files of the round: deleted.\n", Try.Record, StringComparison.Ordinal);
        AssertNothingIsLeft();
        Assert.False(Try.IsRunning);
        Assert.True(_phone.SignIns.TryBeginSignIn());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopEndsTheRoundAndDeletesItsFiles(bool duringTheUnpacking)
    {
        await _phone.PassFirstRoundAsync(Token);
        if (duringTheUnpacking)
        {
            _phone.DuringUnpacking = () =>
            {
                Try.Stop();
                return Task.CompletedTask;
            };
            await FinishAsync(Try.StartSecondRoundAsync);
            Assert.Equal("The round was stopped.", Try.Status);
            Assert.Empty(_phone.Session.Calls);
        }
        else
        {
            _phone.Session.DuringLaunch = () => _phone.Print(Report("dockhost_second_round").TakeWhile(line => !line.Contains("answer-u20", StringComparison.Ordinal)));
            var run = _phone.Ui.Begin(Try.StartSecondRoundAsync);
            _phone.Ui.RunUntil(() => Try.Status == "Running round 2, a session without an account.", Token);
            Assert.True(Try.IsRunning);
            Assert.False(Try.CanStartSecondRound);
            Try.Stop();
            await FinishAsync(() => run);
            Assert.StartsWith(
                "The round was stopped. The report has no last line. The last step was answers, and the last call was U20, which may not have come back.", Try.Status, StringComparison.Ordinal);
            Assert.Contains("Last call: U20 (it may not have come back)\n", Try.Record, StringComparison.Ordinal);
        }

        AssertNothingIsLeft();
    }

    // Every way that the cases of tests/runtime let the round end, with the code of the process.
    [Theory]
    [MemberData(nameof(DockSecondRoundGrammarTests.Cases), MemberType = typeof(DockSecondRoundGrammarTests))]
    public async Task EachEndOfTheProgramGivesItsResult(string name)
    {
        await _phone.PassFirstRoundAsync(Token);
        var (_, code, program, _) = DockGrammar.ReadCase(name);
        var report = Report(name);
        _phone.Session.DuringLaunch = () => _phone.End(code, report);

        await FinishAsync(Try.StartSecondRoundAsync);

        // The program that ships knows no such mode and says nothing.
        Assert.Equal(program == "dockhost.exe", Try.Status.StartsWith("No result: the program gave no report.", StringComparison.Ordinal));
        Assert.Equal(program == "dockhost.exe", Try.Status.StartsWith("No result", StringComparison.Ordinal));
        Assert.Contains($"Exit code: {code}\n", Try.Record, StringComparison.Ordinal);
        Assert.Equal(code == 81, Try.Status.StartsWith(Done, StringComparison.Ordinal));
        Assert.Equal(code == 81 ? DockRoundPassState.Passed : DockRoundPassState.Missing, SecondPass().Read(_phone.Candidate!.Build));
        AssertNothingIsLeft();

        // The page's sentence comes from the report, so the log only has the code.
        Assert.Equal($"Round 2 of 1700000000 ended (exit code {code}).", _phone.Log.Lines[^1].Message);
    }

    // The client may connect by itself. The round goes on, and its sentence says so.
    [Fact]
    public async Task AClientThatConnectedByItselfIsSaidAndTheRoundCounts()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round_u4_connected"));

        await FinishAsync(Try.StartSecondRoundAsync);

        const string Connected = " The client was connected to Steam without a sign-in (U4 gave 2), which the record does not expect.";
        Assert.Equal(Done + Connected + Environment.NewLine + Relaunch, Try.Status);
        Assert.Contains($"\nResult: {Done}{Connected}\nWhere the round ended: nothing ended it early\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains("\n- answer-u4: unexpected\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains("\n- value-u4: 2\n", Try.Record, StringComparison.Ordinal);
    }

    // The tap on the first button says yes to exactly these packages, so all of it comes from the candidate.
    [Fact]
    public void ThePageNamesThePackagesOfTheCandidateWithTheirSizes()
    {
        _phone.SetCandidate(("bins_win64", 70_000_000), ("steam_win64", 3_400_000), ("bins_hardware_all", 900));
        Assert.Equal(
            """
            Packages of the candidate:
            bins_win64: 70.0 MB
            steam_win64: 3.4 MB
            bins_hardware_all: 900 B
            Total: 73.4 MB
            steam_win64 is in the set for the libraries that it may hold. Its steam.exe is left out when the packages are unpacked, and nothing ever starts it.
            """.ReplaceLineEndings("\n"),
            _phone.Launch().PackagesText);
        Assert.Equal("Download 73.4 MB and run the first try", Try.StartLabel);

        _phone.SetCandidate(("bins_win64", 70_000_000), ("not_steam_win64", 1_000));
        Assert.Equal("Packages of the candidate:\nbins_win64: 70.0 MB\nnot_steam_win64: 1.0 KB\nTotal: 70.0 MB", _phone.Launch().PackagesText);

        _phone.SetCandidate(version: null);
        Assert.Empty(_phone.Launch().PackagesText);
    }

    // Nothing may wait between the last check and the start, so the registry is read before it. Here the value
    // comes with the check's own read, which is the second one of the round.
    [Fact]
    public async Task TheRegistryIsReadBeforeTheLastCheck()
    {
        await _phone.PassFirstRoundAsync(Token);
        var reads = 0;
        _phone.Items.OnRead = () =>
        {
            if (++reads == 2)
            {
                File.WriteAllText(
                    Path.Combine(_phone.Prefix, "system.reg"),
                    "WINE REGISTRY Version 2\n\n[Software\\\\Wow6432Node\\\\Valve\\\\Steam] 1\n\"SteamPID\"=dword:20\n");
            }
        };
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.Contains("absent before the session, present after it.", Try.Record, StringComparison.Ordinal);
    }

    // What the page "Prefix files" masks, these lists mask too: the device's name and the redactor's values.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheNamesThatOnlyTheAppKnowsAreMaskedInBothRounds(bool second)
    {
        if (second)
        {
            await _phone.PassFirstRoundAsync(Token);
        }

        var folder = second ? _phone.ClientFolder : Path.Combine(_phone.PrefixesRoot, DockTry.PrefixName, "drive_c", "Program Files (x86)", "Steam");
        _phone.Session.DuringLaunch = () =>
        {
            File.WriteAllText(Path.Combine(folder, "log-nimbus-seven.txt"), "x");
            File.WriteAllText(Path.Combine(folder, "a nimbus.bundle b.txt"), "x");
            _phone.End(81, second ? Report("dockhost_second_round") : DockRoundWorkspace.FirstRoundReport);
        };

        await FinishAsync(second ? Try.StartSecondRoundAsync : Try.StartAsync);

        Assert.DoesNotContain("nimbus", Try.Record, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("before the cleanup:\n- ", Try.Record, StringComparison.Ordinal);
    }

    // The program takes a number above 0 of at most 64 bits alone, so any other version is refused before round 1.
    [Theory]
    [InlineData("1", true)]
    [InlineData("1700000000", true)]
    [InlineData("18446744073709551615", true)]
    [InlineData("18446744073709551616", false)]
    [InlineData("0", false)]
    [InlineData("01700000000", false)]
    [InlineData("1700000000a", false)]
    [InlineData("1.7", false)]
    [InlineData("-1", false)]
    [InlineData(" 1", false)]
    [InlineData("", false)]
    public void ACandidateNeedsAVersionThatTheProgramTakes(string version, bool taken)
    {
        var server = new Uri("https://updates.example.com/");
        ClientPackagePin[] packages = [new("one.zip", 1, new string('a', 64))];

        if (taken)
        {
            Assert.Equal(version, DockTryBuild.Candidate(server, version, packages)!.Build.Id);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => DockTryBuild.Candidate(server, version, packages));
        }

        Assert.Null(DockTryBuild.Candidate(server, string.Empty, []));
    }

    [Fact]
    public async Task ACrashNamesTheCallThatDidNotComeBack()
    {
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.DuringLaunch = () => _phone.End(-1073741819, Report("dockhost_second_round").TakeWhile(line => !line.Contains("answer-u3", StringComparison.Ordinal)));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.StartsWith(
            "The program stopped unexpectedly (exit code 0xC0000005). The report has no last line. The last step was answers, and the last call was U3, which may not have come back.",
            Try.Status,
            StringComparison.Ordinal);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task NothingThatTheProgramWritesReachesTheLogOrAFile()
    {
        const string Private = "robin-was-here";
        await _phone.PassFirstRoundAsync(Token);
        _phone.Session.DuringLaunch = () => _phone.End(
            81, Report("dockhost_second_round").SelectMany(line => new[] { Private, "dock-try: account " + Private, line }));

        await FinishAsync(Try.StartSecondRoundAsync);

        Assert.StartsWith("No result: the report of the program is not valid, because a line with the report's mark has none of its forms.", Try.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(Private, Try.Record + Try.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(_phone.Log.Lines, line => line.Message.Contains(Private, StringComparison.Ordinal) || line.Message.Contains("dock-try: ", StringComparison.Ordinal));
        Assert.DoesNotContain(
            Directory.EnumerateFiles(_phone.Root, "*", SearchOption.AllDirectories),
            file => File.ReadAllText(file).Contains(Private, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ThePagesCommandFollowsTheRound()
    {
        var closed = new DockTryViewModel(Try, _phone.Log);
        Assert.False(closed.StartSecondRoundCommand.CanExecute(null));
        await _phone.PassFirstRoundAsync(Token);
        var page = new DockTryViewModel(Try, _phone.Log);
        Assert.True(page.StartSecondRoundCommand.CanExecute(null));

        var run = _phone.Ui.Begin(() => page.StartSecondRoundCommand.ExecuteAsync(null));
        _phone.Ui.RunUntil(() => Try.Status == "Running round 2, a session without an account.", Token);
        Assert.False(page.StartSecondRoundCommand.CanExecute(null));
        Assert.False(page.StartCommand.CanExecute(null));
        Assert.True(page.StopCommand.CanExecute(null));
        page.StopCommand.Execute(null);
        await FinishAsync(() => run);

        Assert.False(page.StartSecondRoundCommand.CanExecute(null));
    }

    private static IReadOnlyList<string> Report(string name) => DockGrammar.Outputs(DockGrammar.ReadCase(name).Expected).First();

    // Runs a second round that passes, and opens the app again.
    private async Task PassSecondRoundAsync()
    {
        _phone.Session.DuringLaunch = () => _phone.End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartSecondRoundAsync);
        _phone.Launch();
    }

    private DockRoundPass SecondPass() => new(_phone.Root, DockTryRound.Second);

    private static IEnumerable<string> Names(string folder) =>
        Directory.EnumerateFileSystemEntries(folder).Select(path => Path.GetFileName(path)!);

    // Keeps what lies in a folder from being deleted: Windows by an open file, the others by the folder's mode.
    private static IDisposable Hold(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(Directory.EnumerateFiles(folder).First(), FileMode.Open, FileAccess.Read, FileShare.None);
        }

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Release(folder);
    }

    private Task FinishAsync(Func<Task> start) => _phone.FinishAsync(start, Token);

    private Task SaveSignInAsync() => _phone.SignIns.WriteAsync(new SavedSignIn("made-up", new Secret("made-up-token")), Token);

    private void Footprint(ulong mebibytes) => _phone.Host.Budget = new MemoryBudget(
        _phone.Host.Budget.LimitBytes, _phone.Host.Budget.AvailableBytes, mebibytes * FakeRuntimeHost.BytesPerMegabyte, gameModeLevelReached: false);

    private void AssertNotOffered(string note)
    {
        Assert.False(Try.IsSecondRoundOffered);
        Assert.False(Try.CanStartSecondRound);
        Assert.Empty(Try.SecondRoundLabel);
        Assert.Equal(note, Try.SecondRoundNote);
    }

    private void AssertNothingStarted()
    {
        Assert.Empty(_phone.Calls);
        Assert.Empty(_phone.Session.Calls);
        Assert.False(Directory.Exists(_phone.Prefix));
        Assert.False(Try.SessionUsed);
    }

    private void AssertNothingIsLeft() => Assert.DoesNotContain(
        Directory.EnumerateFileSystemEntries(_phone.Root, "*", SearchOption.AllDirectories),
        path => path.Contains(DockRoundPrefix.Name, StringComparison.Ordinal));

    private sealed class Release(string folder) : IDisposable
    {
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }
}
