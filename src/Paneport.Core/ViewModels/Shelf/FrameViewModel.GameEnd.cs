// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

public sealed partial class FrameViewModel
{
    /// <summary>Gets the page after a game, which covers the whole frame for good, or null.</summary>
    [ObservableProperty]
    public partial GameEndViewModel? GameEnd { get; private set; }

    // Also while the frame is hidden, as it is while the game is on the screen.
    private void FollowGameEnd()
    {
        if (_services.Games is not { } games)
        {
            return;
        }

        // The monitor was made before the frame, so it has ended its count when the frame hears of the end.
        games.Controller.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Notice))
            {
                ShowGameEnd(games);
            }
        };
    }

    private void ShowGameEnd(GameServices games)
    {
        if (games.Controller is not { Phase: GameLaunchPhase.Ended, End: { } end } controller)
        {
            return;
        }

        if (GameEnd is { } page)
        {
            page.Update(games.Monitor.PlayedFor, controller.Notice);
            return;
        }

        var row = _catalog.Rows.FirstOrDefault(row => row.Id == controller.Title);
        GameEnd = new GameEndViewModel(
            controller.Title, row?.Name, end, games.Monitor.PlayedFor, controller.Notice, games.CloseApp, row?.Cover);
    }
}
