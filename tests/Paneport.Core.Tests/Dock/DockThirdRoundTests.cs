// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// The third round on the page of the first try (docs/design/dock-host.md section 10): when it is
// offered, what happens in which order, how it ends, and what of the account gets out. The phone
// and the account are made up.
public sealed class DockThirdRoundTests : IDisposable
{
    private const string Mark = "dock-try: ";

    private readonly DockRoundWorkspace _phone = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DockTry Try => _phone.Try;

    private string Tries => Path.Combine(Path.GetDirectoryName(_phone.PassFile)!, "sign-in-tries.txt");

    private string SignInNote => Path.Combine(Path.GetDirectoryName(_phone.PassFile)!, "sign-in.txt");

    private string Prefix => Path.Combine(_phone.PrefixesRoot, DockRoundPrefix.ThirdName);

    public void Dispose() => _phone.Dispose();

    [Fact]
    public async Task ASignInRoundSignsPaneportOffAndOnAroundTheSessionAndLeavesItsNote()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Assert.True(Try.IsThirdRoundOffered);
        Assert.Equal(string.Empty, Try.ThirdRoundNote);
        Assert.Equal("In round 2, U20 gave a folder, as expected. That supports the position of the call that hands the sign-in over.", Try.ThirdRoundEmptyFolderNote);
        Assert.Equal("Sign in and sign off (the packages are on this iPhone)", Try.ThirdRoundLabel);
        Assert.False(Try.CanStartThirdRound);
        Try.IsThirdRoundAgreed = true;
        Assert.True(Try.CanStartThirdRound);
        var whileRunning = new List<string>();
        _phone.Session.DuringLaunch = () =>
        {
            whileRunning.Add($"{_phone.HasLease} {_phone.HostHasToken} {_phone.Host.TakesRuntimeLines} {File.ReadAllText(Tries).Contains(" sign-in begun none ", StringComparison.Ordinal)}");
            _phone.Host.RaiseLines(DockLoaderLinesTests.Captured("""0024:warn:module:process_attach Initialization of L"x.dll" failed"""));
            _phone.End(81, DockRoundWorkspace.Report("dockhost_third_round"));
        };

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.Equal(["True True True True"], whileRunning);
        Assert.Equal(
            ["Unpack into dock-third-round", "ClearToken", "SignOff", "HandOver", "SetToken", "CleanCache", "ClearToken", "EndLease"],
            _phone.Calls);
        Assert.Equal(["Start", "Launch", "Stop"], _phone.Session.Calls);
        var config = _phone.Session.Config!;
        Assert.Equal(
            ["--third-round", "sign-in", "--client", DockLaunchRequest.ClientFolder, "--library", "1234:" + new string('a', 64), "--build", DockRoundWorkspace.Version],
            config.Arguments);
        Assert.Equal((ProgramRole.DockHost, true), (config.Role, config.CapturesOutput));

        // Nothing of Wine's loader is asked for or shown with an account in the process.
        Assert.Equal(["LANG", "LC_ALL"], config.Environment.Select(pair => pair.Key));
        Assert.DoesNotContain("Wine's loader", Try.Record, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Prefix));
        Assert.StartsWith(DockThirdRoundTexts.SignedInAndOff + " Paneport is signed on to Steam again.", Try.Status, StringComparison.Ordinal);
        Assert.StartsWith("Round 3: signing in with your account (sign in and off)\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains("- token: taken\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains("Paneport's own sign-in afterwards: Paneport is signed on to Steam again.\n", Try.Record, StringComparison.Ordinal);
        Assert.DoesNotContain("<redacted>", Try.Record, StringComparison.Ordinal);
        Assert.Contains("Nothing of the account is in this record", Try.Record, StringComparison.Ordinal);
        Assert.Contains("library " + new string('a', 64), File.ReadAllText(SignInNote), StringComparison.Ordinal);
        Assert.EndsWith(" sign-in 81 none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
        Assert.Equal((false, false, false), (Try.IsThirdRoundAgreed, Try.CanStartThirdRound, Try.IsRunning));
        Assert.Equal(string.Empty, Try.Progress);
        Assert.Contains(_phone.Log.Lines, line => line.Message == $"Round 3 of {DockRoundWorkspace.Version} ended (exit code 81).");
    }

    [Fact]
    public async Task ALicensesRoundAsksTheServiceFirstComparesAndLeavesNoNote()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(81, "dockhost_third_round");
        _phone.Step = DockThirdRoundStep.Licenses;
        NextTry(TimeSpan.FromHours(1));
        Assert.Equal("Sign in and ask about licenses (the packages are on this iPhone)", Try.ThirdRoundLabel);
        var note = File.ReadAllText(SignInNote);

        await RunAsync(81, "dockhost_third_round_licenses");

        Assert.Equal(
            ["Unpack into dock-third-round", "LookAtTheKnownApp", "ClearToken", "SignOff"],
            _phone.Calls.Take(4));
        Assert.Contains("--wipe after-u1", string.Join(' ', _phone.Session.Config!.Arguments), StringComparison.Ordinal);
        Assert.StartsWith(DockThirdRoundTexts.LicensesRight, Try.Status, StringComparison.Ordinal);
        Assert.Contains("The app that every account is expected to hold, its license: fits\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains("The same app, its name: fits\n", Try.Record, StringComparison.Ordinal);
        Assert.Equal(note, File.ReadAllText(SignInNote));
        Assert.EndsWith(" licenses-u1 81 none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
    }

    // "differs" is only said where Paneport's own service confirmed it.
    [Theory]
    [InlineData(true, "unexpected", "differs")]
    [InlineData(null, "unexpected", "not compared")]
    [InlineData(false, "unexpected", "not compared")]
    [InlineData(true, "open", "not compared")]
    [InlineData(true, "expected", "fits")]
    [InlineData(null, "expected", "not compared")]
    public async Task TheComparisonNeedsBothSides(bool? own, string program, string said)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(81, "dockhost_third_round");
        _phone.Step = DockThirdRoundStep.Licenses;
        _phone.Known = new(own, own);
        NextTry(TimeSpan.FromHours(1));

        await RunAsync(81, "dockhost_third_round_licenses", ("answer-u10-known", program == "open" ? "unknown" : program), ("answer-i2", program));

        Assert.Contains($"its license: {said}\n", Try.Record, StringComparison.Ordinal);
        Assert.Contains($"its name: {said}\n", Try.Record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAStepInThePackageThereIsNoThirdRound()
    {
        await ReadyAsync(DockThirdRoundStep.None);

        Assert.Equal((false, false), (Try.IsThirdRoundOffered, Try.CanStartThirdRound));
        Assert.Equal((string.Empty, string.Empty, string.Empty), (Try.ThirdRoundNote, Try.ThirdRoundLabel, Try.ThirdRoundEmptyFolderNote));
        Try.IsThirdRoundAgreed = true;
        Assert.False(Try.CanStartThirdRound);
        await FinishAsync(Try.StartThirdRoundAsync);
        Assert.Empty(_phone.Calls);
        Assert.False(File.Exists(Tries));
    }

    [Fact]
    public void TheStepOfAPackageIsOneOfThreeWords()
    {
        Assert.Equal(DockThirdRoundStep.None, DockTryBuild.StepOf("none"));
        Assert.Equal(DockThirdRoundStep.SignIn, DockTryBuild.StepOf("sign-in"));
        Assert.Equal(DockThirdRoundStep.Licenses, DockTryBuild.StepOf("licenses"));
        Assert.Throws<ArgumentException>(() => DockTryBuild.StepOf("Sign-in"));

        // A branch that sets a candidate may name a step; the repository names neither.
        if (DockTryBuild.Candidate(new Uri("https://updates.example.com/")) is null)
        {
            Assert.Equal(DockThirdRoundStep.None, DockTryBuild.ThirdRoundStep);
        }
    }

    [Fact]
    public async Task RoundsOneAndTwoComeFirst()
    {
        await _phone.SignInAsync(Token);
        _phone.Step = DockThirdRoundStep.SignIn;
        _phone.Launch();

        AssertBlocked(DockThirdRoundTexts.SecondRoundFirst, offered: false);
    }

    [Fact]
    public async Task ARoundTwoNoteOfAnotherCandidateIsNone()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.SetCandidate(DockRoundWorkspace.Version, withOtherPackages: true);
        _phone.Launch();

        AssertBlocked(DockThirdRoundTexts.SecondRoundFirst, offered: false);
    }

    // Each note is asked for on its own: round 1 may have run again and failed since round 2
    // passed.
    [Theory]
    [InlineData("first-round.txt")]
    [InlineData("second-round.txt")]
    public async Task ANoteThatIsMissingTakesRoundThreeAway(string note)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);

        File.Delete(Path.Combine(Path.GetDirectoryName(_phone.PassFile)!, note));
        Try.Refresh();

        AssertBlocked(DockThirdRoundTexts.SecondRoundFirst, offered: false);
    }

    [Fact]
    public async Task LicensesWaitsForSignInToHavePassed()
    {
        await ReadyAsync(DockThirdRoundStep.Licenses);

        AssertBlocked(DockThirdRoundTexts.SignInRoundFirst, offered: false);
    }

    [Theory]
    [InlineData(SteamSessionState.SignedOut, false, DockThirdRoundTexts.SignInFirst)]
    [InlineData(SteamSessionState.LoggedOn, null, DockThirdRoundTexts.SignInFirst)]
    [InlineData(SteamSessionState.Connecting, true, DockThirdRoundTexts.NotSignedOn)]
    public async Task PaneportHasToBeSignedOn(SteamSessionState state, bool? saved, string said)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);

        _phone.Steam.Status = SteamSessionStatus.Initial with { State = state, SignInSaved = saved };
        _phone.Dispatcher.RunPending();

        AssertBlocked(said, offered: true);
    }

    // The status can be behind the store, which is asked again at the tap.
    [Fact]
    public async Task ASignInThatIsGoneAtTheTapStartsNothing()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await _phone.Items.DeleteAsync(_phone.Items.Items.Keys.Single(), Token);
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.StartsWith(DockThirdRoundTexts.SignInFirst, Try.Status, StringComparison.Ordinal);
        AssertNothingSignedIn();
    }

    [Fact]
    public async Task ANoteThatIsGoneAtTheTapStartsNothing()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Try.IsThirdRoundAgreed = true;
        File.Delete(_phone.SecondPassFile);

        await FinishAsync(Try.StartThirdRoundAsync);

        AssertNothingSignedIn();
        Assert.False(Try.IsRunning);
    }

    [Fact]
    public async Task WhatChangesWhileTheFilesAreUnpackedIsSeenBeforeTheSignOff()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Try.IsThirdRoundAgreed = true;
        _phone.DuringUnpacking = () =>
        {
            _phone.Steam.Status = _phone.Steam.Status with { State = SteamSessionState.Connecting };
            return Task.CompletedTask;
        };

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.StartsWith(DockThirdRoundTexts.NotSignedOn, Try.Status, StringComparison.Ordinal);
        AssertNothingSignedIn();
        Assert.False(Directory.Exists(Prefix));
    }

    [Fact]
    public async Task WithoutJitNothingIsSignedOff()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        AssertNothingSignedIn();
    }

    [Fact]
    public async Task FilesThatAreNotThoseOfTheRoundsBeforeForgetTheirNotes()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Unpacking = new(new DockTryClient("two.zip", 1234, new string('e', 64), new string('b', 64), ["steamclient64.dll"]));
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        AssertNothingSignedIn();
        Assert.False(File.Exists(_phone.PassFile));
        Assert.False(File.Exists(_phone.SecondPassFile));
    }

    [Theory]
    [InlineData(DockTokenHandover.NothingSaved, "No sign-in is saved any more, so nothing was started.")]
    [InlineData(DockTokenHandover.NoChannel, "This build of the host takes no sign-in, so nothing was started.")]
    [InlineData(DockTokenHandover.Failed, "The saved sign-in could not be handed over, so nothing was started.")]
    public async Task WithoutATokenNoSessionStarts(DockTokenHandover handover, string said)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Handover = handover;
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.StartsWith(said + " Paneport is signed on to Steam again.", Try.Status, StringComparison.Ordinal);
        Assert.Empty(_phone.Session.Calls);
        Assert.Equal("EndLease", _phone.Calls[^1]);
        Assert.EndsWith(" sign-in none none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
    }

    // The files of an earlier round can hold what Valve's client keeps of a sign-in, so none stay beside a new
    // one.
    [Fact]
    public async Task AnEarlierPrefixThatCannotBeDeletedStartsNothing()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Directory.CreateDirectory(Prefix);
        var file = Path.Combine(Prefix, "left.txt");
        await File.WriteAllTextAsync(file, "made up", Token);
        using var held = OperatingSystem.IsWindows() ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Prefix, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        Try.IsThirdRoundAgreed = true;
        try
        {
            await FinishAsync(Try.StartThirdRoundAsync);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(Prefix, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Assert.StartsWith("The files that an earlier round 3 left could not be deleted (", Try.Status, StringComparison.Ordinal);
        AssertNothingSignedIn();
    }

    // Without the name nothing could take it out of the record.
    [Fact]
    public async Task AnUnreadableAccountNameStartsNothing()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Try.IsThirdRoundAgreed = true;
        var reads = 0;
        _phone.Items.OnRead = () =>
        {
            if (++reads == 2)
            {
                throw new IOException("made up");
            }
        };

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.StartsWith("The account name of the saved sign-in cannot be read, so nothing was started.", Try.Status, StringComparison.Ordinal);
        AssertNothingSignedIn();
    }

    // A Stop that comes while Paneport signs off ends the try, and the page still says whether Paneport is
    // signed on.
    [Fact]
    public async Task AStopDuringTheSignOffSaysWhetherPaneportIsSignedOn()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.DuringSignOff = Try.Stop;
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.Empty(_phone.Session.Calls);
        Assert.StartsWith(DockThirdRoundTexts.Stopped + " Paneport is signed on to Steam again.", Try.Status, StringComparison.Ordinal);
        Assert.EndsWith(" sign-in none none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStopThatComesWithTheHandOverStartsNoSession()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.DuringHandover = Try.Stop;
        Try.IsThirdRoundAgreed = true;

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.Empty(_phone.Session.Calls);
        Assert.False(_phone.HostHasToken);
        Assert.Equal(["ClearToken", "EndLease"], _phone.Calls.TakeLast(2));
        Assert.EndsWith(" sign-in none none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
    }

    // The note of "sign-in" goes when it runs again, and comes back only with a round of its own that
    // passed.
    [Theory]
    [InlineData(83, "dockhost_third_round_e5_short")]
    [InlineData(81, "dockhost_third_round_licenses")]
    [InlineData(82, "dockhost_third_round")]
    public async Task ASignInThatDoesNotPassAgainTakesItsNoteAway(int code, string report)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(81, "dockhost_third_round");
        Assert.True(File.Exists(SignInNote));
        NextTry(TimeSpan.FromHours(1));

        await RunAsync(code, report);

        Assert.False(File.Exists(SignInNote));
    }

    // Each note is compared with the unpacked files on its own, and all of them go.
    [Theory]
    [InlineData("first-round.txt")]
    [InlineData("second-round.txt")]
    [InlineData("sign-in.txt")]
    public async Task ANoteOfOtherFilesForgetsAllOfThem(string note)
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(81, "dockhost_third_round");
        _phone.Step = DockThirdRoundStep.Licenses;
        NextTry(TimeSpan.FromHours(1));
        var folder = Path.GetDirectoryName(_phone.PassFile)!;
        var file = Path.Combine(folder, note);
        File.WriteAllText(file, File.ReadAllText(file).Replace(new string('a', 64), new string('e', 64), StringComparison.Ordinal));
        Try.Refresh();
        Try.IsThirdRoundAgreed = true;
        Assert.True(Try.CanStartThirdRound, Try.ThirdRoundNote);

        await FinishAsync(Try.StartThirdRoundAsync);

        Assert.StartsWith(DockTryTexts.FilesDiffer, Try.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("SignOff", _phone.Calls);
        Assert.Empty(Directory.EnumerateFiles(folder, "*-round.txt").Concat(Directory.EnumerateFiles(folder, "sign-in.txt")));
    }

    // Two days later the page says what the last try was, and it offers the next one by itself once a pause is
    // over.
    [Fact]
    public async Task ATryThatHungIsNamedAndThePauseEndsByItself()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(-1073741819, "dockhost_third_round_e5_short");
        NextTry(TimeSpan.FromMinutes(59));
        Try.IsThirdRoundAgreed = true;
        Assert.False(Try.CanStartThirdRound);
        Assert.EndsWith(DockThirdRoundTexts.LookFirst, Try.ThirdRoundNote, StringComparison.Ordinal);

        _phone.Time.Advance(TimeSpan.FromMinutes(1));
        _phone.Dispatcher.RunPending();

        Assert.True(Try.CanStartThirdRound, Try.ThirdRoundNote);
        Assert.Equal(DockThirdRoundTexts.LookFirst, Try.ThirdRoundNote);
    }

    // A clock that was turned back leaves a try far in the future, and the page still opens.
    [Fact]
    public async Task ATryFarInTheFutureLeavesThePageUsable()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await File.WriteAllTextAsync(Tries, $"2030-01-01T00:00:00Z sign-in 81 none {DockRoundWorkspace.Version}\n", Token);

        _phone.Launch();

        Assert.True(Try.IsThirdRoundOffered);
        Assert.StartsWith("The next try is possible from 2030-", Try.ThirdRoundNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionThatDidNotStopKeepsThePrefixAndPaneportSignedOff()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Session.StopFailure = "Failed";

        await RunAsync(81, "dockhost_third_round");

        Assert.Contains(DockTexts.CloseNow, Try.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("EndLease", _phone.Calls);
        Assert.Equal("ClearToken", _phone.Calls[^1]);
        Assert.True(Directory.Exists(Prefix));
        Assert.False(_phone.SignIns.TryBeginSignIn());
        Assert.False(File.Exists(SignInNote));
    }

    [Fact]
    public async Task StopTellsTheSessionFirstAndWaitsForTheProgramToEnd()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        var report = DockRoundWorkspace.Report("dockhost_third_round_end_in_wait");
        var run = Start();
        _phone.Ui.RunUntil(() => _phone.Session.Calls.Contains("Launch"), Token);

        Try.Stop();

        Assert.Equal(["Start", "Launch", "BeginStop"], _phone.Session.Calls);
        Assert.False(run.IsCompleted);
        _phone.End(0, report);
        _phone.Ui.RunUntil(() => run.IsCompleted, Token);
        Assert.Equal(["Start", "Launch", "BeginStop", "Stop"], _phone.Session.Calls);
        Assert.StartsWith(DockThirdRoundTexts.SessionEnded, Try.Status, StringComparison.Ordinal);
        Assert.EndsWith(" sign-in 0 none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
        await run;
    }

    [Fact]
    public async Task AProgramThatDoesNotEndAfterStopIsStoppedAfterTenSeconds()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        var run = Start();
        _phone.Ui.RunUntil(() => _phone.Session.Calls.Contains("Launch"), Token);
        Try.Stop();

        _phone.Time.Advance(TimeSpan.FromSeconds(9));
        _phone.Dispatcher.RunPending();
        Assert.DoesNotContain("Stop", _phone.Session.Calls);
        _phone.Time.Advance(TimeSpan.FromSeconds(1));
        _phone.Ui.RunUntil(() => run.IsCompleted, Token);

        Assert.Contains("Stop", _phone.Session.Calls);
        Assert.Contains(DockThirdRoundTexts.Stopped, Try.Status, StringComparison.Ordinal);

        // A program that ran and gave no code counts as one that hung.
        Assert.EndsWith(" sign-in begun none " + DockRoundWorkspace.Version + "\n", File.ReadAllText(Tries), StringComparison.Ordinal);
        await run;
    }

    [Fact]
    public async Task APageWhoseStopIsNotTakenStopsTheSessionAtOnce()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Session.BeginStopFailure = "Failed";
        var run = Start();
        _phone.Ui.RunUntil(() => _phone.Session.Calls.Contains("Launch"), Token);

        Try.Stop();
        _phone.Ui.RunUntil(() => run.IsCompleted, Token);

        Assert.Equal(["Start", "Launch", "BeginStop", "Stop"], _phone.Session.Calls);
        await run;
    }

    [Fact]
    public async Task ASignInThatPaneportRemovesAfterwardsIsSaid()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.StatusAfterTheLease = SteamSessionStatus.Initial with
        {
            State = SteamSessionState.SignedOut,
            SignInSaved = false,
            Problem = "Steam refused the saved sign-in (InvalidPassword (5)).",
        };

        await RunAsync(70, "dockhost_third_round_e2_retries", ("refusal-result", "5"));

        Assert.Contains("Paneport then removed the saved sign-in, because Steam no longer takes it.", Try.Status, StringComparison.Ordinal);
        Assert.Contains("(InvalidPassword (5))", Try.Record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaneportThatDoesNotSignOnAgainIsSaidAfterAMinute()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.StatusAfterTheLease = SteamSessionStatus.Initial with { State = SteamSessionState.Reconnecting, SignInSaved = true };
        _phone.Session.DuringLaunch = () => _phone.End(81, DockRoundWorkspace.Report("dockhost_third_round"));
        var run = Start();
        _phone.Ui.RunUntil(() => _phone.Calls.Contains("EndLease"), Token);
        _phone.Dispatcher.RunPending();

        _phone.Time.Advance(TimeSpan.FromSeconds(59));
        _phone.Dispatcher.RunPending();
        Assert.False(run.IsCompleted);
        Assert.StartsWith("Now: ", Try.Progress, StringComparison.Ordinal);
        _phone.Time.Advance(TimeSpan.FromSeconds(1));
        _phone.Ui.RunUntil(() => run.IsCompleted, Token);

        Assert.Contains("Paneport is not signed on to Steam again after 60 seconds.", Try.Status, StringComparison.Ordinal);
        await run;
    }

    // A try that signed Paneport off is the launch's one, also where no session came of it.
    [Fact]
    public async Task OneTryInALaunchAlsoWithoutASession()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.Handover = DockTokenHandover.Failed;
        Try.IsThirdRoundAgreed = true;
        await FinishAsync(Try.StartThirdRoundAsync);

        _phone.Time.Advance(TimeSpan.FromHours(1));
        Try.Refresh();

        AssertBlocked(DockThirdRoundTexts.OnePerLaunch, offered: true);
    }

    [Fact]
    public async Task ATryThatCannotBeNotedSignsNothingOff()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Try.IsThirdRoundAgreed = true;
        var folder = Path.GetDirectoryName(Tries)!;
        using var held = OperatingSystem.IsWindows() ? new FileStream(Tries + ".new", FileMode.Create, FileAccess.Write, FileShare.None) : null;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            await FinishAsync(Try.StartThirdRoundAsync);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Assert.StartsWith("The try could not be noted, so nothing was signed in.", Try.Status, StringComparison.Ordinal);
        AssertNothingSignedIn();
    }

    // A library that only keeps the texts' addresses fails when the token is overwritten right
    // after U1.
    [Fact]
    public async Task LicensesOverwritesTheTokenLaterAfterAFailedSignIn()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        await RunAsync(81, "dockhost_third_round");
        _phone.Step = DockThirdRoundStep.Licenses;
        NextTry(TimeSpan.FromHours(1));
        await RunAsync(70, "dockhost_third_round_e2_retries", ("refusal-result", "5"));
        NextTry(TimeSpan.FromHours(2));

        await RunAsync(81, "dockhost_third_round_licenses");

        Assert.Contains("--wipe after-answer", string.Join(' ', _phone.Session.Config!.Arguments), StringComparison.Ordinal);
        Assert.Contains("licenses, the token overwritten after the answer", Try.Record, StringComparison.Ordinal);
        Assert.Contains(" licenses-answer 81 none ", File.ReadAllText(Tries), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkOrAFolderInThePlaceOfTheTriesCountsAsATryJustNow()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        Directory.CreateDirectory(Tries);

        Try.Refresh();

        Assert.StartsWith("The next try is possible from ", Try.ThirdRoundNote, StringComparison.Ordinal);
    }

    // Nothing of the account gets out, however the round ends: the program, the library, the
    // service and a failure each write its values, and files that the client left are named after
    // them.
    [Theory]
    [InlineData("whole")]
    [InlineData("refused")]
    [InlineData("crash")]
    [InlineData("launch-fails")]
    [InlineData("stop-fails")]
    public async Task NothingOfTheAccountIsInTheRecordTheStatusTheLogOrAFile(string ending)
    {
        // Made up and put together here, so that the scan for personal data does not take it for one.
        const string Id = "76561" + "197960279999";
        const string Number = "22202";
        const string App = "4817230";
        const string Title = "Made Up Lantern Quest";
        const string Count = "913";
        await ReadyAsync(DockThirdRoundStep.SignIn);
        _phone.StatusAfterTheLease = DockRoundWorkspace.SignedOn with
        {
            State = SteamSessionState.SignedOut,
            SignInSaved = false,
            Problem = $"Steam refused {DockRoundWorkspace.AccountName} ({Id}).",
        };
        _phone.Session.DuringLaunch = () =>
        {
            Leave($"userdata/{Number}/{App}/remote/save.bin");
            Leave($"userdata/{Number}/config/{DockRoundWorkspace.AccountName}.vdf");
            Leave($"steamapps/appmanifest_{App}.acf");
            Leave($"steamapps/common/{Title}/game.exe");
            Leave($"logs/{DockRoundWorkspace.AccountName} {Count} apps.txt");
            Leave($"{DockRoundWorkspace.AccountName}.txt");
            foreach (var line in new[]
            {
                $"logging on {DockRoundWorkspace.AccountName} {Id} {DockRoundWorkspace.SignInSecret}",
                $"{Count} apps, {App} {Title}",
            })
            {
                _phone.Host.ProgramLines!(new HostLogEntry(LogLevel.Information, 1, line, HostLineSource.GuestOutput, DockRoundWorkspace.Program));
                _phone.Host.ProgramLines!(new HostLogEntry(LogLevel.Error, 1, "wine: " + line, HostLineSource.Runtime, DockRoundWorkspace.Program));
            }

            if (ending == "launch-fails")
            {
                _phone.Session.LaunchFailure = "Failed";
                _phone.Session.LaunchFailureMessage = $"{DockRoundWorkspace.AccountName} {DockRoundWorkspace.SignInSecret} {Id}";
                return;
            }

            _phone.End(
                ending == "refused" ? 70 : ending == "crash" ? -1073741819 : 81,
                DockRoundWorkspace.Report(ending == "refused" ? "dockhost_third_round_e2_retries" : "dockhost_third_round"));
        };
        _phone.Session.StopFailure = ending == "stop-fails" ? "Failed" : null;
        Try.IsThirdRoundAgreed = true;
        var progress = new List<string>();
        Try.PropertyChanged += (_, _) => progress.Add(Try.Progress + Try.Status + Try.Record + Try.ThirdRoundNote);

        await FinishAsync(Try.StartThirdRoundAsync);

        var written = new StringBuilder(string.Join('\n', progress));
        written.AppendJoin('\n', _phone.Log.Lines.Select(line => line.Message));
        written.AppendJoin(' ', _phone.Session.Config!.Arguments);

        // The files in the client folder are the client's own. They are deleted with it, now or at
        // the next launch.
        foreach (var file in Directory.EnumerateFiles(_phone.Root, "*", SearchOption.AllDirectories).Where(file => !file.StartsWith(Prefix, StringComparison.Ordinal)))
        {
            written.Append(file[_phone.Root.Length..]).Append('\n').Append(File.ReadAllText(file));
        }

        var all = written.ToString();
        foreach (var value in new[] { DockRoundWorkspace.AccountName, DockRoundWorkspace.SignInSecret, Id, Number, App, Title, Count + " apps" })
        {
            Assert.DoesNotContain(value, all, StringComparison.OrdinalIgnoreCase);
        }

        // The folders that the packages did not bring are named and nothing of what is in them. A
        // session that did not stop keeps the prefix, and nothing of it is read.
        Assert.Equal(ending == "stop-fails", Directory.Exists(Prefix));
        if (ending != "stop-fails")
        {
            Assert.Contains("- logs/: present\n- steamapps/: present\n- userdata/: present\n", Try.Record, StringComparison.Ordinal);
        }
    }

    // The client leaves a file in the client folder of the third round.
    private void Leave(string file)
    {
        var path = Path.Combine(Prefix, "drive_c", "Program Files (x86)", "Steam", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "made up");
    }

    // The lines that hold no free text are not cleaned one by one, so an account whose name is a
    // word of them is taken out of the record as a whole.
    [Fact]
    public async Task AnAccountNameThatIsAWordOfTheRecordIsTakenOutOfTheWholeRecord()
    {
        await ReadyAsync(DockThirdRoundStep.SignIn);
        var store = new SecureTokenStore(_phone.Items, _phone.Log);
        await store.WriteAsync(new SavedSignIn("Candidate", new Secret(DockRoundWorkspace.SignInSecret)), Token);

        await RunAsync(81, "dockhost_third_round");

        Assert.DoesNotContain("candidate", Try.Record, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<redacted>: 1700000000\n", Try.Record, StringComparison.Ordinal);
    }

    private Task FinishAsync(Func<Task> start) => _phone.FinishAsync(start, Token);

    private Task ReadyAsync(DockThirdRoundStep step) => _phone.ReadyForTheThirdRoundAsync(step, Token);

    private Task Start()
    {
        Try.IsThirdRoundAgreed = true;
        var run = _phone.Ui.Begin(Try.StartThirdRoundAsync);
        return run;
    }

    // The app is opened again a while later.
    private void NextTry(TimeSpan later)
    {
        var now = _phone.Time.GetUtcNow();
        _phone.Launch();
        _phone.Time.Advance(now + later - _phone.Time.GetUtcNow());
        Try.Refresh();
    }

    private async Task RunAsync(long code, string name, params (string Fact, string Value)[] changes)
    {
        var lines = DockRoundWorkspace.Report(name).ToList();
        foreach (var (fact, value) in changes)
        {
            var at = lines.FindIndex(line => line.StartsWith($"{Mark}{fact} ", StringComparison.Ordinal));
            lines[at] = $"{Mark}{fact} {value}";
        }

        _phone.Session.DuringLaunch = () => _phone.End(code, lines);
        Try.IsThirdRoundAgreed = true;
        Assert.True(Try.CanStartThirdRound, Try.ThirdRoundNote);
        await FinishAsync(Try.StartThirdRoundAsync);
    }

    private void AssertBlocked(string note, bool offered)
    {
        Try.IsThirdRoundAgreed = true;
        Assert.Equal((offered, false, note), (Try.IsThirdRoundOffered, Try.CanStartThirdRound, Try.ThirdRoundNote));
    }

    private void AssertNothingSignedIn()
    {
        Assert.DoesNotContain("SignOff", _phone.Calls);
        Assert.DoesNotContain("HandOver", _phone.Calls);
        Assert.Empty(_phone.Session.Calls);
        Assert.False(File.Exists(Tries));
    }
}
