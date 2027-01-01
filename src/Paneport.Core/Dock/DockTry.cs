// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Dock;

/// <summary>
/// The first try of Valve's client library on the iPhone (<c>docs/design/dock-host.md</c> section
/// 10): it downloads a candidate build, unpacks it into a prefix of its own and runs the test build
/// of the Dock host once, which loads the library, gets a client object and makes the one call that
/// should end the client. After that round has passed, and in another launch of the app, it can run
/// the second one: a session of Valve's client without an account. After that one, a package that
/// was built for it can run the third, in which the person's own account signs in. Only the device
/// test flavor makes one, for the life of the app.
/// </summary>
/// <remarks>
/// In the first two rounds no token is in the process (C-0007 section 6): neither starts in a run
/// of the app that ever had one, and no sign-in can begin until the try has ended. Their token
/// channel is only cleared. In the third the token goes to the program as in a launch of the Dock
/// path, after Paneport has signed off. No prefix gets a library drive. Everything runs on the UI
/// thread, where the host's events arrive.
/// </remarks>
public sealed partial class DockTry : ObservableObject
{
    /// <summary>The prefix of the try. No title's prefix has this name.</summary>
    public const string PrefixName = "dock-try";

    private const string LogSource = nameof(DockTry);

    private const string Stopping = "Stopping the Windows session.";

    // Wine's loader then says which library is missing or did not start, for the record. Its errors stay on.
    private const string LoaderChannels = "warn+module,trace+loaddll";

    private static readonly TimeSpan s_memoryInterval = TimeSpan.FromMilliseconds(250);

    private readonly DockTryParts _parts;
    private readonly ClientPackageDownloader? _packages;
    private readonly DockClientDownload? _download;
    private readonly DockRoundPass _firstPass;
    private readonly DockRoundPass _secondPass;
    private DockTryRound _round;
    private CancellationTokenSource? _stop;
    private bool _sessionLeft;

    /// <summary>Creates the try. Nothing is fetched and nothing runs.</summary>
    /// <param name="candidate">The candidate build, or null while none is set, which offers nothing.</param>
    /// <param name="parts">What the try works with.</param>
    public DockTry(DockTryCandidate? candidate, DockTryParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        Candidate = candidate;
        _parts = parts;
        _firstPass = new DockRoundPass(parts.ContainerRoot, DockTryRound.First);
        _secondPass = new DockRoundPass(parts.ContainerRoot, DockTryRound.Second);
        FollowTheThirdRound();
        if (candidate is null)
        {
            Status = DockTryTexts.NoCandidate;
            return;
        }

        _packages = new ClientPackageDownloader(
            candidate.Table, parts.PackageSource, parts.PackageFiles, parts.ContainerRoot, parts.Log);
        _download = new DockClientDownload(candidate.Table, _packages, parts.Dispatcher, parts.Time, parts.Log);
        _download.Changed += (_, _) => ShowDownload();
        Status = UiLanguage.InEnglish(() => parts.Session.Unavailable ?? string.Empty);
        PackagesText = DockTryTexts.DescribePackages(candidate.Build);
        StartLabel = Label();
        parts.LaunchSession.Changed += (_, _) => ShowWhetherTheSessionIsFree();
        ShowWhetherTheSessionIsFree();
        ShowSecondRound();
        ShowThirdRound();
    }

    /// <summary>Gets the candidate's packages with their sizes and the total; an empty text without a candidate.</summary>
    public string PackagesText { get; } = string.Empty;

    /// <summary>Gets the candidate, or null while none is set.</summary>
    public DockTryCandidate? Candidate { get; }

    /// <summary>Gets what happens now, or how the last try ended.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Gets what a tap does, with the size of the download; an empty text without a candidate.</summary>
    [ObservableProperty]
    public partial string StartLabel { get; private set; } = string.Empty;

    /// <summary>Gets the lines of the last try for the evidence record, or an empty text.</summary>
    [ObservableProperty]
    public partial string Record { get; private set; } = string.Empty;

    /// <summary>Gets whether a try is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(CanStartSecondRound))]
    [NotifyPropertyChangedFor(nameof(CanStartThirdRound))]
    public partial bool IsRunning { get; private set; }

    /// <summary>Gets whether this launch's one session is used, so that another try needs a relaunch.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(CanStartSecondRound))]
    [NotifyPropertyChangedFor(nameof(CanStartThirdRound))]
    public partial bool SessionUsed { get; private set; }

    /// <summary>Gets whether a try may start.</summary>
    public bool CanStart => Candidate is not null && _parts.Session.Unavailable is null && !IsRunning && !SessionUsed && !IsSessionTaken;

    private bool IsSessionTaken => _parts.LaunchSession.IsTakenFor(SessionUser.FirstTry);

    /// <summary>Runs the whole try: download, check, unpacking and the one session.</summary>
    /// <returns>A task that completes when the try has ended, in whatever way. It never fails.</returns>
    public Task StartAsync() => StartRoundAsync(DockTryRound.First);

    private async Task StartRoundAsync(DockTryRound round)
    {
        if (!CanStart || Candidate is not { } candidate || !_parts.LaunchSession.TryHold(SessionUser.FirstTry))
        {
            return;
        }

        _round = round;
        IsRunning = true;
        var record = new DockTryRecord(candidate.Build, round);
        using var stop = new CancellationTokenSource();
        _stop = stop;
        string result;
        _parts.SignIns.HoldSignInsBack();
        ITimer? progress = null;
        if (record.IsThird)
        {
            var began = _parts.Time.GetTimestamp();
            progress = _parts.Time.CreateTimer(
                _ => _parts.Dispatcher.Post(() => ShowProgress(began, record)), null, s_progressInterval, s_progressInterval);
        }

        try
        {
            result = await RunAsync(candidate.Build, record, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            result = record.Stopped;
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Error, LogSource, $"The try failed with {exception.GetType().Name}.");
            result = $"The try failed ({exception.GetType().Name}).";
        }
        finally
        {
            _stop = null;
            progress?.Dispose();
            Progress = string.Empty;
        }

        // A session that did not stop may still run Valve's library, so sign-ins stay held back.
        if (!_sessionLeft)
        {
            _parts.SignIns.AllowSignIns();
        }

        // What the later rounds came to is said out of their reports, and nothing of a report
        // enters the log.
        _parts.Log.Write(LogLevel.Information, LogSource, round == DockTryRound.First
            ? $"The try of {candidate.Build.Id} ended: {result.ReplaceLineEndings(" ")}"
            : $"Round {(record.IsThird ? 3 : 2)} of {candidate.Build.Id} ended (exit code {(record.ExitCode is { } code ? DockTexts.CodeOf(code) : "none")}).");
        Record = record.Write(result);
        result = record.Clean(result);
        Status = SessionUsed ? result + Environment.NewLine + DockTryTexts.Relaunch : result;
        StartLabel = Label();
        ShowSecondRound();
        if (record.IsThird)
        {
            IsThirdRoundAgreed = false;
        }

        IsRunning = false;
        ShowThirdRound();

        // Nothing happens here once the session was used.
        _parts.LaunchSession.Release(SessionUser.FirstTry);
    }

    /// <summary>Stops the try at the next point where it can stop. Whole packages stay.</summary>
    public void Stop()
    {
        _download?.Cancel();
        _stop?.Cancel();
    }

    private async Task<string> RunAsync(ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        if (record.IsThird)
        {
            return await RunThirdRoundAsync(build, record, cancellationToken);
        }

        // Before the download, so that the tap does not end in a request for something that was missing all along.
        if (await BlockedAsync(record, cancellationToken) is { } blocked)
        {
            return blocked;
        }

        if (await DownloadAsync(build, record, cancellationToken) is { } failed)
        {
            return failed;
        }

        return record.Round == DockTryRound.First
            ? await RunInPrefixAsync(PrefixName, build, record, cancellationToken)
            : await RunInNewPrefixAsync(build, record, cancellationToken);
    }

    // Null when every package of the candidate is there and matches.
    private async Task<string?> DownloadAsync(ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        var began = _parts.Time.GetTimestamp();
        await _download!.StartAsync();
        record.Download = _parts.Time.GetElapsedTime(began);
        record.Packages = _download.Results;
        cancellationToken.ThrowIfCancellationRequested();
        if (record.Packages.Count != build.Packages.Count || !record.Packages.All(package => package.IsAccepted))
        {
            return record.Packages is [.., { IsAccepted: false } refused] ? refused.Reason : _download.EnglishNote;
        }

        return null;
    }

    // Installs the prefix and unpacks the client into it. A null client comes with what went wrong.
    private async Task<(DockTryClient? Client, string PrefixFolder, string Problem)> UnpackAsync(
        string prefixName, ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        Status = "Unpacking and checking the files.";
        var began = _parts.Time.GetTimestamp();
        var prefix = await _parts.Prefixes.InstallAsync(prefixName, cancellationToken);
        if (!prefix.PrefixExists)
        {
            return (null, string.Empty, $"The Windows files of the try could not be prepared ({prefix.Outcome}).");
        }

        var prefixFolder = _parts.Prefixes.PathOf(prefixName);
        var unpacking = await _parts.Unpacker.UnpackAsync(build, prefixFolder, cancellationToken);
        record.Unpacking = _parts.Time.GetElapsedTime(began);
        record.Entries = unpacking.Details;
        if (unpacking.Client is not { } client)
        {
            return (null, prefixFolder, unpacking.Problem);
        }

        record.Client = client;
        cancellationToken.ThrowIfCancellationRequested();
        return (client, prefixFolder, string.Empty);
    }

    // Unpacks the client into the prefix and runs the session of round 1 or 2 there.
    private async Task<string> RunInPrefixAsync(
        string prefixName, ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        var (client, prefixFolder, problem) = await UnpackAsync(prefixName, build, record, cancellationToken);
        if (client is null)
        {
            return problem;
        }

        if (record.Round == DockTryRound.Second && !_firstPass.IsFor(build, client))
        {
            // A pass of a later round says as little about these files.
            _firstPass.Forget();
            _secondPass.Forget();
            _signInPass.Forget();
            return DockTryTexts.FilesDiffer;
        }

        if (record.Round == DockTryRound.Second)
        {
            // Before the check, because it reads a file on a worker thread.
            record.SteamPidBefore = await Task.Run(() => DockRegistryLook.HoldsSteamPid(prefixFolder), CancellationToken.None);
        }

        // Again right before the session: nothing between this check and its start waits for anything.
        return await BlockedAsync(record, cancellationToken) ?? await RunSessionAsync(client, prefixFolder, record, cancellationToken);
    }

    private async Task<string?> BlockedAsync(DockTryRecord record, CancellationToken cancellationToken)
    {
        // The app reads the saved sign-in in the background after its start, so the flag alone could come too
        // late. Sign-ins are held back, so none can be saved after this read.
        if (await _parts.SignIns.ReadAsync(cancellationToken) is not null)
        {
            return DockTryTexts.SignedIn;
        }

        if (_parts.SignIns.HadSecret)
        {
            return DockTryTexts.HadSignIn;
        }

        _parts.Jit.Refresh();
        if (_parts.Jit.Status is not { State: JitState.Ready } jit)
        {
            return DockTryTexts.NeedsJit;
        }

        record.PoolMiB = jit.PoolMiB;
        return null;
    }

    private async Task<string> RunSessionAsync(
        DockTryClient client, string prefixFolder, DockTryRecord record, CancellationToken cancellationToken)
    {
        var config = Configure(client, record);
        Directory.CreateDirectory(config.ShaderCacheFolder);

        // Whatever a launch may have left there, a session without an account gets no token.
        if (!record.IsThird)
        {
            _parts.Tokens.Clear();
        }

        var tracker = new DockSessionTracker(static _ => false);
        var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void observe(object? sender, HostEventInfo hostEvent)
        {
            tracker.Observe(hostEvent);
            if (IsOver(tracker))
            {
                over.TrySetResult();
            }
        }

        var peak = new Peak();
        record.Before = ReadMemory(peak);
        string result;
        var stopped = false;
        _parts.Host.EventReceived += observe;
        try
        {
            Status = "Starting the Windows session.";
            var began = _parts.Time.GetTimestamp();
            try
            {
                _parts.Session.Start(config, prefixFolder);
            }
            catch (NativeHostException exception)
            {
                _parts.Log.Write(LogLevel.Warning, LogSource, $"Starting the session failed ({exception.Status}).");
                if (GameSessionController.StatusUsesSession(exception.Status))
                {
                    UseSession();
                }

                return $"The Windows session could not start ({exception.Status}).";
            }

            // From here on a session runs, and only a stop that worked says otherwise: whatever fails in
            // between, it is stopped, and sign-ins stay held back until it is.
            _sessionLeft = true;
            try
            {
                UseSession();

                // A round that runs again has to pass again. The other rounds' notes stay.
                PassOf(record.Round)?.Forget();

                // Before the program starts, and for the rest of this launch of the app: a program
                // that could not be stopped can still write. With an account signed in, the
                // runtime's lines go there too.
                DockReportReader output = record.Round switch
                {
                    DockTryRound.First => new DockTryReportReader(),
                    DockTryRound.Second => new DockSecondRoundReportReader(),
                    _ => new DockThirdRoundReportReader(),
                };
                _parts.Host.TakeProgramLines(output.Add, withRuntime: record.IsThird);
                record.Output = output;

                // Not in the third round, where the runtime's lines go to the report's reader and are only counted.
                if (!record.IsThird)
                {
                    record.Loader = new DockLoaderLines();
                    _parts.Host.LinesReceived += record.Loader.OnLines;
                }

                record.SessionStart = _parts.Time.GetElapsedTime(began);
                Status = record.Round switch
                {
                    DockTryRound.First => "Trying the library.",
                    DockTryRound.Second => "Running round 2, a session without an account.",
                    _ => "Running round 3 with your account. Stay in Paneport and do not lock the iPhone.",
                };
                began = _parts.Time.GetTimestamp();
                await using (_parts.Time.CreateTimer(_ => ReadMemory(peak), null, s_memoryInterval, s_memoryInterval))
                {
                    result = await RunProgramAsync(config, tracker, over, record, cancellationToken);
                }

                record.Program = _parts.Time.GetElapsedTime(began);
            }
            catch (Exception exception)
            {
                _parts.Log.Write(LogLevel.Error, LogSource, $"The try failed during its session with {exception.GetType().Name}.");
                result = $"The try failed ({exception.GetType().Name}).";
            }
            finally
            {
                stopped = await StopSessionAsync();
                _sessionLeft = !stopped;
            }
        }
        finally
        {
            _parts.Host.EventReceived -= observe;
            if (record.Loader is { } loader)
            {
                // The host hands its lines to this thread in the background, so some from before the stop can still be
                // on their way.
                await ShowQuietlyAsync(Stopping);
                _parts.Host.LinesReceived -= loader.OnLines;
            }
        }

        record.After = ReadMemory(peak);
        record.PeakBytes = peak.Bytes;
        result = record.Conclude(result);
        if (!stopped)
        {
            // The program may still run, so its files stay; the next launch of the app cleans the prefix, and
            // deletes that of the second round.
            return result + Environment.NewLine + UiLanguage.InEnglish(() => DockTexts.CloseNow);
        }

        await LookAndCleanAsync(client, prefixFolder, record);
        return result;
    }

    private async Task<string> RunProgramAsync(
        GameSessionConfig config,
        DockSessionTracker tracker,
        TaskCompletionSource over,
        DockTryRecord record,
        CancellationToken cancellationToken)
    {
        try
        {
            // The program's end can be reported before the call returns its handle.
            tracker.HostProcess = await _parts.Session.LaunchAsync(config);
            record.Launched = true;
        }
        catch (Exception exception)
        {
            var what = exception is NativeHostException native ? native.Status : exception.GetType().Name;
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Launching the program failed ({what}).");
            return $"The program could not start ({what}).";
        }

        if (!IsOver(tracker))
        {
            ITimer? bound = null;
            using (cancellationToken.Register(() =>
            {
                if (!record.IsThird || !TryBeginStop())
                {
                    over.TrySetResult();
                    return;
                }

                // The program hears of the end, signs off and ends by itself. It is not waited for
                // for ever.
                bound = _parts.Time.CreateTimer(
                    _ => over.TrySetResult(), null, GameSessionController.QuitBound, Timeout.InfiniteTimeSpan);
            }))
            {
                await over.Task;
            }

            bound?.Dispose();
        }

        var ending = tracker.Ending(playerStopped: false);
        record.ExitCode = ending.HostExitCode;
        return ending.HostExitCode is { } code ? record.DescribeExit(code)
            : tracker.SessionEnded ? DockTryTexts.DescribeSessionEnd(ending.SessionStatus)
            : record.Stopped;
    }

    private bool TryBeginStop()
    {
        try
        {
            _parts.Session.BeginStop();
            return true;
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Telling the session to stop failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private static bool IsOver(DockSessionTracker tracker) =>
        tracker.SessionEnded || tracker.Ending(playerStopped: false).HostExitCode is not null;

    // The stop can block the UI thread, so the page first gets a chance to say that it stops. A page that
    // fails to say so must not keep the session from being stopped.
    private async Task<bool> StopSessionAsync()
    {
        await ShowQuietlyAsync(Stopping);
        try
        {
            _parts.Session.Stop();
            return true;
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Stopping the session failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private async Task ShowQuietlyAsync(string status)
    {
        try
        {
            Status = status;
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _parts.Dispatcher.PostBackground(() => drawn.TrySetResult());
            await drawn.Task;
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Showing the status failed with {exception.GetType().Name}.");
        }
    }

    // The names first, because the cleanup deletes some of the files that they name.
    private async Task LookAndCleanAsync(DockTryClient client, string prefixFolder, DockTryRecord record)
    {
        if (record.Round != DockTryRound.First)
        {
            await ShowQuietlyAsync($"Listing and deleting the files of round {(record.IsThird ? 3 : 2)}.");
            record.SteamPidAfter = await Task.Run(() => DockRegistryLook.HoldsSteamPid(prefixFolder));
        }

        try
        {
            // The third round read the name before it began, since its sign-in can be gone by now.
            var account = record.AccountName is { } name
                ? SavedAccountName.Of(name)
                : await _parts.SignIns.ReadAccountNameAsync(CancellationToken.None);
            var known = new PrefixKnownNames(account, _parts.DeviceNames);
            record.Leftovers = await Task.Run(() => DockTryLeftovers.Find(
                Path.Combine(prefixFolder, ClientInstaller.DefaultClientFolder), client.Files, _parts.Redactor, known,
                hidesNewFolders: record.IsThird));
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Listing the client folder failed with {exception.GetType().Name}.");
            record.Leftovers = [$"the folder could not be read ({exception.GetType().Name})"];
        }

        try
        {
            _ = _parts.ValveCache.CleanPrefix(prefixFolder);
        }
        catch (Exception exception)
        {
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Cleaning Valve's cached login state failed with {exception.GetType().Name}.");
        }

        if (record.HasPassed)
        {
            NoteThePass(record, client);
        }
    }

    private GameSessionConfig Configure(DockTryClient client, DockTryRecord record)
    {
        var name = record.Round switch
        {
            DockTryRound.First => PrefixName,
            DockTryRound.Second => DockRoundPrefix.Name,
            _ => DockRoundPrefix.ThirdName,
        };
        // Always this one, never the phone's: the results of tries on different phones are compared.
        var locale = GameSessionConfig.UnixLocaleOf(AppSettings.Default.Locale);
        return new GameSessionConfig(
            TitleId.Local(name),
            TitleArchitecture.X64,
            name,
            record.IsThird
                ? [new("LANG", locale), new("LC_ALL", locale)]
                : [new("LANG", locale), new("LC_ALL", locale), new("WINEDEBUG", LoaderChannels)],
            Path.Combine(_parts.ShaderCacheRoot, name),
            _parts.HostFolder,
            DockLaunchRequest.Program,
            record.Round switch
            {
                DockTryRound.First => _parts.Arguments(client),
                DockTryRound.Second => _parts.SecondRoundArguments(Candidate!.Build, client),
                DockTryRound.SignIn => _parts.ThirdRoundArguments("sign-in", null, Candidate!.Build, client),
                _ => _parts.ThirdRoundArguments(
                    "licenses", record.WipesAfterAnswer ? "after-answer" : "after-u1", Candidate!.Build, client),
            },
            JitPoolMiB: null,
            MemoryEstimateMiB: null,
            BlockedExecutables: [],
            HelperExecutables: [],
            GameGraphics.Default,
            Input.PadLayout.StandardName)
        {
            // The program reports to its standard output. The host hands its lines to the reader of the report
            // alone, so that whatever Valve's library prints there stays out of the app's log.
            CapturesOutput = true,
            Role = ProgramRole.DockHost,
        };
    }

    // Any thread: the timer reads too.
    private MemoryStatus? ReadMemory(Peak peak)
    {
        try
        {
            var status = _parts.Host.GetMemoryStatus();
            peak.Note(status.Budget.FootprintBytes);
            return status;
        }
        catch (NativeHostException)
        {
            return null;
        }
    }

    private void UseSession()
    {
        SessionUsed = true;
        _parts.LaunchSession.MarkUsed(SessionUser.FirstTry);
    }

    // A game or the Console page can take the session, and give it back when it started none.
    private void ShowWhetherTheSessionIsFree()
    {
        if (IsSessionTaken)
        {
            Status = DockTryTexts.SessionTaken;
        }
        else if (Status == DockTryTexts.SessionTaken)
        {
            Status = UiLanguage.InEnglish(() => _parts.Session.Unavailable ?? string.Empty);
        }

        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStartSecondRound));
        OnPropertyChanged(nameof(CanStartThirdRound));
    }

    private void ShowDownload()
    {
        if (_download is { IsRunning: true } download)
        {
            Status = _round != DockTryRound.First && download.TotalBytes == 0
                ? "Checking the downloaded packages."
                : $"Downloading {LibraryText.Size(download.ReceivedBytes)} of {LibraryText.Size(download.TotalBytes)}.";
        }
    }

    private string Label() => Label("the first try");

    private string Label(string what)
    {
        var bytes = _packages!.FindMissing(Candidate!.Build.Id).Sum(package => package.Size);
        return bytes == 0
            ? $"Run {what} (the packages are on this iPhone)"
            : $"Download {LibraryText.Size(bytes)} and run {what}";
    }

    private sealed class Peak
    {
        private readonly Lock _lock = new();

        public ulong Bytes
        {
            get
            {
                lock (_lock)
                {
                    return field;
                }
            }

            private set;
        }

        public void Note(ulong bytes)
        {
            lock (_lock)
            {
                Bytes = Math.Max(Bytes, bytes);
            }
        }
    }
}
