// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Paneport.Core.Controls;
using Paneport.Core.Input;

namespace Paneport.Core.Sessions;

/// <summary>
/// The host's session and process calls for a game (C-0005 section 2). The iOS head implements it
/// over Paneport.Interop. A failed call throws <see cref="Hosting.NativeHostException"/> with the
/// host's status.
/// </summary>
public interface IGameSession
{
    /// <summary>Gets why no game can run in this build, or null when games can run.</summary>
    string? Unavailable { get; }

    /// <summary>
    /// Starts the session (<c>pp_session_start</c>), on the UI thread, with the host pacing the presents to
    /// the configuration's frame rate cap (<c>pp_frames_set_cap</c>), or to none.
    /// </summary>
    /// <param name="config">The game's configuration.</param>
    /// <param name="prefixFolder">The full path of the game's prefix.</param>
    void Start(GameSessionConfig config, string prefixFolder);

    /// <summary>
    /// Launches the game's process (<c>pp_process_launch</c>), off the UI thread, and completes once
    /// the program finished its start.
    /// </summary>
    /// <param name="config">The game's configuration.</param>
    /// <returns>The process's handle.</returns>
    Task<ulong> LaunchAsync(GameSessionConfig config);

    /// <summary>Terminates a process (<c>pp_process_terminate</c>).</summary>
    /// <param name="process">The process's handle.</param>
    void Terminate(ulong process);

    /// <summary>
    /// Begins to end the session (<c>pp_session_begin_stop</c>) and returns at once. The session-ended event
    /// follows once every process has ended, the Dock host after its time to sign off.
    /// </summary>
    void BeginStop();

    /// <summary>Stops the session (<c>pp_session_stop</c>), on the UI thread; it may block.</summary>
    // The name is the host's own (pp_session_stop); no other language implements this interface.
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The name follows pp_session_stop, and only C# implements the interface.")]
    void Stop();
}

/// <summary>The screen of a running game: the view that the game draws into and its overlay.</summary>
public interface IGameScreen
{
    /// <summary>
    /// Gets the highest refresh rate of the screen that the game shows on, in Hz, or 0 when there is no
    /// screen to ask, as when the game view is in no window. A frame rate cap must divide it
    /// (<see cref="GameGraphics.CapDivides"/>), and none can be checked against 0.
    /// </summary>
    double RefreshRate { get; }

    /// <summary>
    /// Gets the size of the game screen in the screen's own pixels, or <see cref="ScreenPixels.Unknown"/>
    /// when there is no screen to ask. The game's picture takes the part of it that its shape allows
    /// (<see cref="PictureArea"/>), which is what MetalFX upscales to and what the game's monitor has at a
    /// render scale of 1.
    /// </summary>
    ScreenPixels Pixels { get; }

    /// <summary>
    /// Holds the app in landscape for a game, from here until <see cref="Hide"/>, and waits for the screen to
    /// turn, for a short time at most (<see cref="LandscapeHold"/>). A second call asks and waits again.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait. <see cref="Hide"/> ends the hold then too.</param>
    /// <returns>A task that completes once the screen has turned or the time is up.</returns>
    Task HoldLandscapeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Shows the game screen and attaches its layer to the host, before the session starts.
    /// </summary>
    /// <param name="graphics">
    /// The title's graphics settings, whose shape places the game's picture on the screen
    /// (<see cref="PictureArea"/>) and whose render scale sets the size of the monitor that the game sees
    /// (<see cref="GameGraphics.HostScale"/>).
    /// </param>
    /// <param name="touch">
    /// What a finger on the picture does as the mouse, from the title's control preset; null for a program that is
    /// no title, which takes the usual <see cref="PresetMouse"/>.
    /// </param>
    /// <returns>A task that completes once the layer is attached.</returns>
    Task ShowAsync(GameGraphics graphics, PresetMouse? touch = null);

    /// <summary>
    /// Detaches the layer, takes the game screen away and allows every orientation again. It also ends a hold
    /// of <see cref="HoldLandscapeAsync"/> after which nothing was shown.
    /// </summary>
    void Hide();
}

/// <summary>Ends the app, as the user asks for after a session (decision D9).</summary>
public interface IAppExit
{
    /// <summary>Ends the app. On a device it does not return.</summary>
    void EndApp();
}
