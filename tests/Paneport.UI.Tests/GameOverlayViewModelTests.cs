// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.UI.Tests;

// S6.1.5: what the overlay's view model takes from the input for the on-screen gamepad. It uses
// the game fixture of this project, which composes the services that it needs.
public sealed class GameOverlayViewModelTests
{
    [Fact]
    public async Task TheGamepadIsShownWhenTheInputSaysSoAndTheGameRuns()
    {
        using var game = new GameFixture();
        game.Input.ShowsOnScreenGamepad = true;
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        Assert.False(overlay.IsGamepadShown);

        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        Assert.True(overlay.IsGamepadShown);

        game.Input.HasOnScreenGamepad = false;
        Assert.False(overlay.IsGamepadShown);
        Assert.False(overlay.HasGamepad);

        game.Input.HasOnScreenGamepad = true;
        Assert.True(overlay.IsGamepadShown);
    }

    [Fact]
    public async Task TheMenuEntryFollowsTheInputWhenItChangesTheGamepad()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        var changed = new List<string?>();
        overlay.PropertyChanged += (_, change) => changed.Add(change.PropertyName);
        Assert.Equal("Show the on-screen gamepad", overlay.GamepadButtonText);

        // The user's wish may change from somewhere else than the menu, such as a controller's settings.
        game.Input.ShowsOnScreenGamepad = true;

        Assert.Contains(nameof(GameOverlayViewModel.GamepadButtonText), changed);
        Assert.Contains(nameof(GameOverlayViewModel.IsGamepadShown), changed);
        Assert.Equal("Hide the on-screen gamepad", overlay.GamepadButtonText);
        Assert.True(overlay.IsGamepadShown);

        overlay.ToggleGamepadCommand.Execute(null);
        Assert.False(game.Input.ShowsOnScreenGamepad);
        Assert.False(overlay.IsGamepadShown);
    }

    [Fact]
    public void TheStateOfTheTouchesGoesToTheInput()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);

        overlay.UpdateGamepad(new PadState(PadButtons.A));
        overlay.UpdateGamepad(PadState.Neutral);

        Assert.Equal([new PadState(PadButtons.A), PadState.Neutral], game.Input.OnScreenStates);
    }

    [Fact]
    public async Task ADisposedViewModelFollowsTheInputNoMore()
    {
        using var game = new GameFixture();
        game.Input.ShowsOnScreenGamepad = true;
        var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.Dispose();
        var changed = new List<string?>();
        overlay.PropertyChanged += (object? _, PropertyChangedEventArgs change) => changed.Add(change.PropertyName);

        game.Input.ShowsOnScreenGamepad = false;
        game.Input.HasOnScreenGamepad = false;

        Assert.Empty(changed);
        Assert.True(overlay.IsGamepadShown);
    }
}
