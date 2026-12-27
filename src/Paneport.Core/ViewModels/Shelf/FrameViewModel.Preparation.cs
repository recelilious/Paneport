// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

public sealed partial class FrameViewModel
{
    /// <summary>
    /// Gets the pages of the sheet that prepares the phone for a game that waits for it, or null while
    /// there is no sheet.
    /// </summary>
    [ObservableProperty]
    public partial PageStack? Preparation { get; private set; }

    /// <summary>
    /// Tells the frame that the player swiped the sheet of the preparation away, which is the same as its
    /// Not now.
    /// </summary>
    public void LeavePreparation() => (Preparation?.Pages[0] as PreparationViewModel)?.Later.Command.Execute(null);

    // For as long as the frame lives, because a launch can come to wait from any page.
    private void FollowLaunches()
    {
        if (_services.Games is not { } games)
        {
            return;
        }

        games.Controller.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(GameSessionController.Phase))
            {
                _ = ShowPreparationAsync();
            }
        };
    }

    // Brings the sheet where a launch waits for the preparation and the frame is there to show it.
    private async Task ShowPreparationAsync()
    {
        if (!isAwaited())
        {
            return;
        }

        var workedBefore = false;
        try
        {
            workedBefore = (await _services.Settings.LoadAsync(CancellationToken.None)).PreparationWorked;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(FrameViewModel), $"Reading the settings failed with {exception.GetType().Name}.");
        }

        // Looked at again, because anything can have happened while the settings were read.
        if (!isAwaited() || _services.Games is not { Controller.Title: { } title } games)
        {
            return;
        }

        PageStack? pages = null;
        pages = new PageStack(
            new PreparationViewModel(
                _services,
                games,
                _time,
                new LateNavigator(() => pages!),
                title,
                workedBefore,
                () =>
                {
                    if (ReferenceEquals(Preparation, pages))
                    {
                        pages!.Hide();
                        Preparation = null;
                    }
                }),
            _log);
        Preparation = pages;
        await pages.ShowAsync();

        // With JIT ready there is nothing to prepare. The host can refuse a session for JIT all the same,
        // and a sheet would then launch again and again.
        bool isAwaited() => _shown && Preparation is null
            && _services.Games?.Controller.Phase == GameLaunchPhase.NeedsJit
            && _services.Jit.Status is not { State: JitState.Ready };
    }
}
