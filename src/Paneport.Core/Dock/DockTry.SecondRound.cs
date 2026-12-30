// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Logging;

namespace Paneport.Core.Dock;

/// <content>
/// The second round: a session of Valve's client without an account, in which the client may contact Valve's
/// servers by itself. It is offered once the first round has passed with exactly the candidate that is set,
/// and nothing but <see cref="StartSecondRoundAsync"/> starts it.
/// </content>
public sealed partial class DockTry
{
    /// <summary>Gets whether the first round has passed with exactly this candidate.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartSecondRound))]
    public partial bool IsSecondRoundOffered { get; private set; }

    /// <summary>Gets what the second round waits for, or that the first has passed; an empty text without a candidate.</summary>
    [ObservableProperty]
    public partial string SecondRoundNote { get; private set; } = string.Empty;

    /// <summary>Gets what the tap that starts the second round does; an empty text while it is not offered.</summary>
    [ObservableProperty]
    public partial string SecondRoundLabel { get; private set; } = string.Empty;

    /// <summary>Gets whether the second round may start.</summary>
    public bool CanStartSecondRound => IsSecondRoundOffered && CanStart;

    /// <summary>
    /// Runs the second round, in a prefix that is made for it and deleted afterwards. The caller has told the
    /// person who tapped that Valve's client may contact Valve's servers in it.
    /// </summary>
    /// <returns>A task that completes when the round has ended, in whatever way. It never fails.</returns>
    public Task StartSecondRoundAsync()
    {
        if (!CanStart)
        {
            return Task.CompletedTask;
        }

        // The note is read again, because the page may have been open for long.
        ShowSecondRound();
        return CanStartSecondRound ? StartRoundAsync(DockTryRound.Second) : Task.CompletedTask;
    }

    // Whatever happens in between, the prefix is gone afterwards, unless the session may still run in it.
    private async Task<string> RunInNewPrefixAsync(ClientBuildPin build, DockTryRecord record, CancellationToken cancellationToken)
    {
        if (await _parts.SecondRoundPrefix.DeleteAsync() is { } left)
        {
            return $"The files that an earlier round 2 left could not be deleted ({left}).";
        }

        try
        {
            return await RunInPrefixAsync(DockRoundPrefix.Name, build, record, cancellationToken);
        }
        finally
        {
            record.IsPrefixDeleted = !_sessionLeft;
            if (!_sessionLeft)
            {
                record.PrefixProblem = await _parts.SecondRoundPrefix.DeleteAsync();
            }
        }
    }

    // The step "licenses" of the third round leaves no note.
    private DockRoundPass? PassOf(DockTryRound round) => round switch
    {
        DockTryRound.First => _firstPass,
        DockTryRound.Second => _secondPass,
        DockTryRound.SignIn => _signInPass,
        _ => null,
    };

    private void NoteThePass(DockTryRecord record, DockTryClient client)
    {
        var round = record.Round;
        if (PassOf(round) is not { } pass)
        {
            return;
        }

        try
        {
            pass.Write(Candidate!.Build, client);
            if (record.Output?.Read() is DockSecondRoundReport report)
            {
                pass.WriteEmptyFolderAnswer(report.Fact("answer-u20"));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the note the round has to run again before the one that asks for it.
            var which = round switch
            {
                DockTryRound.First => "first",
                DockTryRound.Second => "second",
                _ => "third",
            };
            _parts.Log.Write(LogLevel.Warning, LogSource, $"Noting that the {which} round passed failed with {exception.GetType().Name}.");
        }
    }

    private void ShowSecondRound()
    {
        var pass = _firstPass.Read(Candidate!.Build);
        IsSecondRoundOffered = pass == DockRoundPassState.Passed;
        SecondRoundNote = pass switch
        {
            DockRoundPassState.Passed => SessionUsed ? DockTryTexts.FirstRoundPassedRelaunch : DockTryTexts.FirstRoundPassed,
            DockRoundPassState.Other => DockTryTexts.FirstRoundOther,
            DockRoundPassState.Damaged => DockTryTexts.FirstRoundDamaged,
            _ => DockTryTexts.FirstRoundFirst,
        };
        SecondRoundLabel = IsSecondRoundOffered ? Label("round 2") : string.Empty;
    }
}
