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
            if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Notice)
                or nameof(GameSessionController.MayBeIncompleteNote))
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

        // At most one of the two is set: the first is a Steam game's, the other an added one's.
        var guess = controller.MayNeedSteamNote ?? controller.MayBeIncompleteNote;
        if (GameEnd is { } page)
        {
            page.Update(games.Monitor.PlayedFor, controller.Notice, guess);
            return;
        }

        var row = _catalog.Rows.FirstOrDefault(row => row.Id == controller.Title);

        // The rows stand still while a title's page is open, so the library says which cover the title has now.
        var title = _services.SteamLibrary?.Library.State.Titles.FirstOrDefault(
            title => title.AppId == controller.Title?.SteamAppId);
        GameEnd = new GameEndViewModel(
            controller.Title, row?.Name, end, games.Monitor.PlayedFor, controller.Notice, games.CloseApp,
            title is null ? null : _catalog.CoverOf(title),
            guess);
    }
}
