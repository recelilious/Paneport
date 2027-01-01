// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>
/// The Steam titles of the account and of the device, with their downloads
/// (<c>docs/design/library-and-downloads.md</c>).
/// </summary>
/// <remarks>
/// Members may be called from any thread. <see cref="Changed"/> comes on any thread, at most four
/// times a second for progress alone, so a view model posts its update to the UI thread. A request
/// for a title that is not in the state it needs does nothing.
/// </remarks>
public interface ISteamLibrary
{
    /// <summary>Raised after <see cref="State"/> changed.</summary>
    event EventHandler? Changed;

    /// <summary>Gets the library at this moment.</summary>
    SteamLibraryState State { get; }

    /// <summary>
    /// Reads the installed titles, the unfinished downloads and the kept list from the disk,
    /// finishes an install that was stopped, and then follows the session with Steam. Called once.
    /// </summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>A task that completes when <see cref="State"/> shows what is on the disk.</returns>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>Reads the list from Steam. A failure shows in <see cref="SteamLibraryState.SyncProblem"/>.</summary>
    /// <param name="cancellationToken">Stops waiting; the sync itself goes on.</param>
    /// <returns>A task that completes when the sync ended.</returns>
    Task SyncAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Puts the install or the update of a title into the queue, as the user's own wish. It needs a session that is
    /// logged on.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the request before it is accepted.</param>
    /// <returns>Whether it was accepted, or why not.</returns>
    Task<InstallAnswer> InstallAsync(uint appId, CancellationToken cancellationToken);

    /// <summary>Pauses a queued or running download and keeps what it has written.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>A task that completes when the download has stopped.</returns>
    Task PauseAsync(uint appId);

    /// <summary>
    /// Puts a paused or failed download back into the queue, where it waits for the connection. It needs a sign-in
    /// that is kept.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the request before it is accepted.</param>
    /// <returns>Whether it was accepted, or why not.</returns>
    Task<InstallAnswer> ResumeAsync(uint appId, CancellationToken cancellationToken);

    /// <summary>Makes a queued download the next one.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>A task that completes when the order is saved.</returns>
    Task MoveToFrontAsync(uint appId);

    /// <summary>
    /// Cancels a download and deletes what it has written. An installed title stays installed, with
    /// its update pending.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>A task that completes when the files are deleted.</returns>
    Task CancelAsync(uint appId);

    /// <summary>Removes an installed title's files, and any download of it.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="cancellationToken">Cancels the removal before it begins.</param>
    /// <returns>A task that completes when the files are deleted.</returns>
    /// <exception cref="IOException">
    /// Some files could not be deleted. When the app manifest could not, the title is still
    /// installed and no file was touched; otherwise it is not installed any more, a mark of the
    /// removal stays, and removing it again, or the next start, finishes the removal.
    /// </exception>
    Task RemoveAsync(uint appId, CancellationToken cancellationToken);

    /// <summary>
    /// Checks whether an update of an installed title is known and has not finished, so that the
    /// title must not launch (C-0007 section 4).
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>True when an update is pending.</returns>
    bool IsUpdatePending(uint appId);

    /// <summary>
    /// Stops all downloads until the hold is disposed, for a running game or for the Dock host.
    /// </summary>
    /// <param name="reason">Why, in plain words for the Downloads page.</param>
    /// <param name="cancellationToken">Stops waiting and gives the hold back.</param>
    /// <returns>The hold, once nothing downloads any more.</returns>
    Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Registers a step of the sign-out that runs after the downloads stopped and before the saved
    /// sign-in is deleted (C-0007 section 3). A step that fails is logged and does not stop the
    /// sign-out.
    /// </summary>
    /// <param name="signOutStep">The step.</param>
    void AddSignOutStep(Func<CancellationToken, Task> signOutStep);

    /// <summary>
    /// Signs out of Steam: stops the downloads, runs the registered steps, deletes the saved
    /// sign-in and ends the session, and deletes the kept list. Installed titles stay. Until the
    /// next logon no sync starts, and installing or resuming is refused.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting; the sign-in is deleted all the same.</param>
    /// <returns>A task that completes when the user is signed out.</returns>
    /// <exception cref="IOException">
    /// The saved sign-in could not be deleted, or the saved list could not, and the text says
    /// which. Everything else was done, and signing out again tries the deletions again.
    /// </exception>
    Task SignOutAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Tells the library whether the app is in the foreground. Only there does it ask iOS for
    /// background time, and only there do downloads run that the user did not start.
    /// </summary>
    /// <param name="isForeground">Whether the app is in the foreground.</param>
    void SetForeground(bool isForeground);

    /// <summary>
    /// Tells the library whether downloads wait for Wi-Fi now (<see cref="WifiOnlyDownloads"/>). While they do, nothing
    /// is fetched, what is written stays, and a download that has everything is still installed. They go on by
    /// themselves once the wait ends.
    /// </summary>
    /// <param name="waits">Whether they wait for Wi-Fi.</param>
    void SetWaitsForWifi(bool waits);

    /// <summary>
    /// Gets whether the background task of the downloads has run without a break since the app last
    /// entered the background. iOS did not suspend the app then, so its connections are as they were.
    /// </summary>
    bool KeptRunning { get; }
}
