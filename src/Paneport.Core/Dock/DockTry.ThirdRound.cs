// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Dock;

/// <content>
/// The third round (<c>docs/design/dock-host.md</c> sections 7.7 and 10): the person's own account
/// signs in, in Valve's client, with the sign-in that Paneport saved, and off again. A test package
/// is built for one of its two steps, and it is offered once rounds 1 and 2 have passed with
/// exactly the candidate that is set. Paneport signs off for the time of the round, and the person
/// agrees to each try.
/// </content>
public sealed partial class DockTry
{
    // How long Paneport waits for its own sign-in after a round, before it says that it is not
    // there.
    private static readonly TimeSpan s_signOnLimit = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan s_progressInterval = TimeSpan.FromSeconds(1);

    // The page looks again at least this often. No timer of .NET runs longer than 49 days, and a clock that was
    // turned back can have left a try far in the future.
    private static readonly TimeSpan s_longestPause = TimeSpan.FromDays(1);

    private const string LongestTime =
        "Unpacking takes a few minutes. After it the program waits at most 3 minutes for Steam in all, and a whole try takes about 10 minutes at the most.";

    private DockRoundPass _signInPass = null!;
    private DockSignInTries _tries = null!;
    private ITimer? _nextTry;
    private bool _triedThisLaunch;
    private string _phase = string.Empty;

    /// <summary>Gets the step of the third round that this package was built for.</summary>
    public DockThirdRoundStep ThirdRoundStep => _parts.ThirdRoundStep;

    /// <summary>Gets what the person agrees to, in the app's language.</summary>
    public static string ThirdRoundConsent => DockThirdRoundTexts.Consent;

    /// <summary>Gets whether the notes that the package's step asks for are there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartThirdRound))]
    public partial bool IsThirdRoundOffered { get; private set; }

    /// <summary>Gets or sets whether the person has agreed to the next try. Off after each
    /// try.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartThirdRound))]
    public partial bool IsThirdRoundAgreed { get; set; }

    /// <summary>Gets what the third round waits for, or an empty text.</summary>
    [ObservableProperty]
    public partial string ThirdRoundNote { get; private set; } = string.Empty;

    /// <summary>Gets what round 2 said of the call that the position of U1 rests on, or an empty
    /// text.</summary>
    [ObservableProperty]
    public partial string ThirdRoundEmptyFolderNote { get; private set; } = string.Empty;

    /// <summary>Gets what the tap that starts the third round does; an empty text while it is not
    /// offered.</summary>
    [ObservableProperty]
    public partial string ThirdRoundLabel { get; private set; } = string.Empty;

    /// <summary>Gets where a running third round is and how long it has run; an empty text
    /// else.</summary>
    [ObservableProperty]
    public partial string Progress { get; private set; } = string.Empty;

    /// <summary>Gets whether the third round may start.</summary>
    public bool CanStartThirdRound =>
        IsThirdRoundOffered && IsThirdRoundAgreed && CanStart && Candidate is { } candidate && Blocker(candidate.Build) is null;

    /// <summary>
    /// Runs the step of the third round that the package was built for, in a prefix that is made
    /// for it and deleted afterwards. It signs the saved account in, so it starts only after the
    /// person agreed.
    /// </summary>
    /// <returns>A task that completes when the round has ended, in whatever way. It never
    /// fails.</returns>
    public Task StartThirdRoundAsync()
    {
        if (!CanStart)
        {
            return Task.CompletedTask;
        }

        // The notes and the tries are read again, because the page may have been open for long.
        ShowThirdRound();
        return CanStartThirdRound
            ? StartRoundAsync(ThirdRoundStep == DockThirdRoundStep.SignIn ? DockTryRound.SignIn : DockTryRound.Licenses)
            : Task.CompletedTask;
    }

    /// <summary>Reads again what the third round waits for, such as when the page comes
    /// back.</summary>
    public void Refresh()
    {
        if (Candidate is not null && !IsRunning)
        {
            ShowThirdRound();
        }
    }

    private void FollowTheThirdRound()
    {
        _signInPass = new DockRoundPass(_parts.ContainerRoot, DockTryRound.SignIn);
        _tries = new DockSignInTries(_parts.ContainerRoot, _parts.Time);
        if (ThirdRoundStep != DockThirdRoundStep.None && _parts.Steam is { } steam)
        {
            // The service reports from any thread.
            steam.StatusChanged += (_, _) => _parts.Dispatcher.Post(Refresh);
        }
    }

    private void ShowThirdRound()
    {
        _nextTry?.Dispose();
        _nextTry = null;
        if (ThirdRoundStep == DockThirdRoundStep.None || Candidate is not { } candidate)
        {
            return;
        }

        var build = candidate.Build;
        IsThirdRoundOffered = NotesPass(build);
        ThirdRoundNote = Blocker(build) ?? Warning(build) ?? string.Empty;
        ThirdRoundEmptyFolderNote = !IsThirdRoundOffered ? string.Empty : _secondPass.ReadEmptyFolderAnswer() switch
        {
            "expected" => "In round 2, U20 gave a folder, as expected. That supports the position of the call that hands the sign-in over.",
            "open" => "In round 2, U20 gave an empty text (open). Less then supports the position of the call that hands the sign-in over.",
            _ => "What U20 gave in round 2 is not noted.",
        };
        var action = ThirdRoundStep == DockThirdRoundStep.SignIn ? "Sign in and sign off" : "Sign in and ask about licenses";
        var bytes = _packages!.FindMissing(build.Id).Sum(package => package.Size);
        ThirdRoundLabel = !IsThirdRoundOffered ? string.Empty
            : bytes == 0 ? $"{action} (the packages are on this iPhone)"
            : $"Download {LibraryText.Size(bytes)}, then: {action}";
        OnPropertyChanged(nameof(CanStartThirdRound));
    }

    private bool NotesPass(ClientBuildPin build) =>
        _firstPass.Read(build) == DockRoundPassState.Passed
        && _secondPass.Read(build) == DockRoundPassState.Passed
        && (ThirdRoundStep != DockThirdRoundStep.Licenses || _signInPass.Read(build) == DockRoundPassState.Passed);

    // Why no try may run now, or null.
    private string? Blocker(ClientBuildPin build)
    {
        if (ThirdRoundStep == DockThirdRoundStep.None)
        {
            return string.Empty;
        }

        if (_firstPass.Read(build) != DockRoundPassState.Passed || _secondPass.Read(build) != DockRoundPassState.Passed)
        {
            return DockThirdRoundTexts.SecondRoundFirst;
        }

        var signInPassed = _signInPass.Read(build) == DockRoundPassState.Passed;
        if (ThirdRoundStep == DockThirdRoundStep.Licenses && !signInPassed)
        {
            return DockThirdRoundTexts.SignInRoundFirst;
        }

        if (_parts.Steam is not { } steam || steam.Status.SignInSaved != true)
        {
            return DockThirdRoundTexts.SignInFirst;
        }

        if (steam.Status.State != SteamSessionState.LoggedOn)
        {
            return DockThirdRoundTexts.NotSignedOn;
        }

        var allowed = _tries.Allowed(build.Id, signInPassed);
        if (allowed.IsStopped)
        {
            return DockThirdRoundTexts.RefusedTwice;
        }

        if (allowed.From is { } from)
        {
            WakeAt(from);
            var local = TimeZoneInfo.ConvertTime(from, _parts.Time.LocalTimeZone);

            // Rounded up to the minute, so that the time said is never too early.
            var minute = local.AddTicks(TimeSpan.TicksPerMinute - 1);
            var said = string.Create(CultureInfo.InvariantCulture, $"The next try is possible from {minute:yyyy-MM-dd HH:mm}.");
            return allowed.LookFirst ? $"{said} {DockThirdRoundTexts.LookFirst}" : said;
        }

        return _triedThisLaunch || SessionUsed ? DockThirdRoundTexts.OnePerLaunch : null;
    }

    private string? Warning(ClientBuildPin build) =>
        _tries.Allowed(build.Id, _signInPass.Read(build) == DockRoundPassState.Passed).LookFirst
            ? DockThirdRoundTexts.LookFirst
            : null;

    private void WakeAt(DateTimeOffset from)
    {
        var pause = from - _parts.Time.GetUtcNow();
        _nextTry?.Dispose();
        _nextTry = _parts.Time.CreateTimer(
            _ => _parts.Dispatcher.Post(Refresh),
            null,
            pause > s_longestPause ? s_longestPause : pause > TimeSpan.Zero ? pause : TimeSpan.Zero,
            Timeout.InfiniteTimeSpan);
    }

    // The gate again, at the tap and right before Paneport signs off.
    private async Task<string?> BlockedThirdAsync(ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        if (Blocker(build) is { } blocker)
        {
            return blocker;
        }

        // Asked of the store itself, since the service's status can be behind it.
        if (await _parts.SignIns.ReadAsync(cancellationToken) is null)
        {
            return DockThirdRoundTexts.SignInFirst;
        }

        _parts.Jit.Refresh();
        if (_parts.Jit.Status is not { State: JitState.Ready } jit)
        {
            return DockTryTexts.NeedsJit;
        }

        record.PoolMiB = jit.PoolMiB;
        return null;
    }

    // Whatever happens in between, the prefix is gone afterwards and Paneport signs on again,
    // unless the session may still run.
    private async Task<string> RunThirdRoundAsync(ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        record.Redactor = _parts.Redactor;
        if (await BlockedThirdAsync(build, record, cancellationToken) is { } blocked)
        {
            return blocked;
        }

        // The name is read now: Paneport's next logon removes a sign-in that Steam no longer takes.
        var saved = await _parts.SignIns.ReadAccountNameAsync(cancellationToken);
        if (saved.Name is not { } name)
        {
            return "The account name of the saved sign-in cannot be read, so nothing was started.";
        }

        record.AccountName = name;
        _phase = "download";
        if (await DownloadAsync(build, record, cancellationToken) is { } failed)
        {
            return failed;
        }

        if (await _parts.ThirdRoundPrefix.DeleteAsync() is { } left)
        {
            return $"The files that an earlier round 3 left could not be deleted ({left}).";
        }

        var lease = new Held();
        string result;
        try
        {
            result = await RunThirdInPrefixAsync(build, record, lease, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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
            record.IsPrefixDeleted = !_sessionLeft;
            if (!_sessionLeft)
            {
                record.PrefixProblem = await _parts.ThirdRoundPrefix.DeleteAsync();
            }
        }

        // A session that may still run keeps the lease: the service must not sign on beside it.
        if (!lease.IsAskedFor || _sessionLeft)
        {
            return result;
        }

        // A sign-off that was stopped or failed has no lease, and the hand-off lets the service sign on again.
        if (lease.Lease is { } held)
        {
            try
            {
                await held.DisposeAsync();
            }
            catch (Exception exception)
            {
                _parts.Log.Write(LogLevel.Warning, LogSource, $"Ending the sign-off failed with {exception.GetType().Name}.");
            }
        }

        record.SignedOn = await SignOnAgainAsync();
        return $"{result} {record.SignedOn}";
    }

    private async Task<string> RunThirdInPrefixAsync(
        ClientBuildPin build, DockTryRecord record, Held lease, CancellationToken cancellationToken)
    {
        _phase = "unpacking";
        var (client, prefixFolder, problem) = await UnpackAsync(DockRoundPrefix.ThirdName, build, record, cancellationToken);
        if (client is null)
        {
            return problem;
        }

        if (!_firstPass.IsFor(build, client) || !_secondPass.IsFor(build, client)
            || (record.Round == DockTryRound.Licenses && !_signInPass.IsFor(build, client)))
        {
            // No round that passed says anything of these files.
            _firstPass.Forget();
            _secondPass.Forget();
            _signInPass.Forget();
            return DockTryTexts.FilesDiffer;
        }

        // Before the check, because it reads a file on a worker thread.
        record.SteamPidBefore = await Task.Run(() => DockRegistryLook.HoldsSteamPid(prefixFolder), CancellationToken.None);

        // While Paneport's service is still signed on, which the question needs.
        if (record.Round == DockTryRound.Licenses && _parts.KnownApp is { } known)
        {
            try
            {
                record.KnownApp = await known.LookAsync(cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                _parts.Log.Write(LogLevel.Warning, LogSource, $"Asking the service failed with {exception.GetType().Name}.");
            }
        }

        record.WipesAfterAnswer = record.Round == DockTryRound.Licenses && _tries.OverwritesAfterTheAnswer(build.Id);
        cancellationToken.ThrowIfCancellationRequested();
        if (await BlockedThirdAsync(build, record, cancellationToken) is { } blocked)
        {
            return blocked;
        }

        var step = record.Round == DockTryRound.SignIn ? DockSignInTries.SignIn
            : record.WipesAfterAnswer ? DockSignInTries.LicensesAfterAnswer
            : DockSignInTries.LicensesAfterU1;

        // Noted before Paneport signs off, so that whatever goes wrong from here on counts as a
        // try.
        if (!_tries.Begin(step, build.Id))
        {
            return "The try could not be noted, so nothing was signed in.";
        }

        _triedThisLaunch = true;
        try
        {
            return await SignOffAndRunAsync(client, prefixFolder, record, lease, cancellationToken);
        }
        finally
        {
            var report = record.Output?.Read() as DockThirdRoundReport;
            _tries.Settle(
                build.Id,
                record.ExitCode,
                record.Launched,
                report is null ? default : DockSteamResult.Of(report, record.ExitCode));
        }
    }

    private async Task<string> SignOffAndRunAsync(
        DockTryClient client, string prefixFolder, DockTryRecord record, Held lease, CancellationToken cancellationToken)
    {
        _phase = "signing Paneport off";
        Status = "Signing Paneport off.";
        _parts.Tokens.Clear();
        lease.IsAskedFor = true;
        lease.Lease = await _parts.Handoff.SignOffForDockAsync(cancellationToken);

        // Before the session starts, which is the only time at which the host takes a token.
        var handover = await _parts.Handoff.HandTokenOverAsync(cancellationToken);
        if (handover != DockTokenHandover.HandedOver)
        {
            return handover switch
            {
                DockTokenHandover.NothingSaved => "No sign-in is saved any more, so nothing was started.",
                DockTokenHandover.NoChannel => "This build of the host takes no sign-in, so nothing was started.",
                _ => "The saved sign-in could not be handed over, so nothing was started.",
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var result = await RunSessionAsync(client, prefixFolder, record, cancellationToken);
        if (_sessionLeft)
        {
            _parts.Tokens.Clear();
        }

        return result;
    }

    // The record's cross-check: a sign-in that Steam refused in the client says something of the
    // call only when Paneport's own service then signs on with the same one
    // (docs/design/dock-interfaces.md section 8).
    private async Task<string> SignOnAgainAsync()
    {
        if (_parts.Steam is not { } steam)
        {
            return "Paneport has no Steam service that could sign on again.";
        }

        static bool isSettled(SteamSessionStatus status) =>
            status.State == SteamSessionState.LoggedOn || status.SignInSaved == false;

        await ShowQuietlyAsync("Waiting for Paneport to sign on to Steam again.");
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void changed(object? sender, EventArgs args)
        {
            if (isSettled(steam.Status))
            {
                settled.TrySetResult();
            }
        }

        steam.StatusChanged += changed;
        try
        {
            if (!isSettled(steam.Status))
            {
                await using var limit = _parts.Time.CreateTimer(_ => settled.TrySetResult(), null, s_signOnLimit, Timeout.InfiniteTimeSpan);
                await settled.Task;
            }
        }
        finally
        {
            steam.StatusChanged -= changed;
        }

        var status = steam.Status;
        var problem = status.EnglishProblem is { } said ? " " + said : string.Empty;
        return status.State == SteamSessionState.LoggedOn ? "Paneport is signed on to Steam again."
            : status.SignInSaved == false ? "Paneport then removed the saved sign-in, because Steam no longer takes it. Sign in again in Paneport, and send this result." + problem
            : "Paneport is not signed on to Steam again after 60 seconds." + problem;
    }

    private void ShowProgress(long began, DockTryRecord record)
    {
        if (!IsRunning)
        {
            return;
        }

        var step = (record.Output as DockThirdRoundReportReader)?.StepNow() ?? _phase;
        var seconds = (long)_parts.Time.GetElapsedTime(began).TotalSeconds;
        Progress = string.Create(CultureInfo.InvariantCulture, $"Now: {step}. {seconds} s since the tap. {LongestTime}");
    }

    // The sign-off of the service, which the round that made it ends.
    private sealed class Held
    {
        public bool IsAskedFor { get; set; }

        public IAsyncDisposable? Lease { get; set; }
    }
}
