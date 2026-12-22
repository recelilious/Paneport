// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Steam;

/// <summary>
/// Makes room for the Dock host's Steam sign-in (C-0007 section 4,
/// <c>docs/design/steam-service.md</c> section 4): the downloads stop, the session signs off and
/// keeps the saved sign-in, and the lease's end logs on again.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SignOffForDockAsync"/> takes the library's hold first, so that every download has
/// stopped, and then signs the session off. It returns the lease only once the session is logged
/// off and disconnected. If either step fails or is cancelled after the sign-off was requested, the
/// session may be signed off all the same, so the hand-off undoes it: a resume is started, the hold
/// is released, and the failure is thrown. The resume waits until the sign-off has settled, which the
/// session's own log-off timeout bounds, because a resume that began under a sign-off on its way would never reconnect.
/// </para>
/// <para>
/// Disposing the lease resumes whenever a sign-in is saved, also when the session was not logged on
/// before the lease: the saved sign-in's goal is to be logged on. It ends the sign-off block,
/// starts a resume (which logs on with the saved sign-in, or finds nothing saved when the user signed out meanwhile) and releases the hold right
/// after the resume has started, without waiting for the logon. The queue starts no download while
/// the session is not logged on, so the hold would protect nothing during the logon, and it would keep
/// saying that a game uses Steam, and wait as long as the reconnect policy does, when the game has
/// ended. A sign-out by the user during the lease proceeds as ever; the resume then finds nothing
/// saved and the library's signed-out gate stays as the sign-out left it.
/// </para>
/// <para>
/// <see cref="HandTokenOverAsync"/> gives the saved refresh token to the channel of the native host.
/// The token's bytes lie in one pinned buffer, which is zeroed before the call returns, so that the
/// garbage collector never leaves a moved copy of them behind; the string that the token store and
/// SteamKit2 work with cannot be zeroed (<c>docs/design/steam-service.md</c> section 5). The lease's end
/// clears the channel first, so that a launch given up before its session leaves no token behind. The
/// channel is set and cleared under the lock that also guards the lease, so no token can follow the clear.
/// </para>
/// <para>
/// One Wine session runs per app process, so a second lease is refused while one is active. The
/// log carries states and exception type names only.
/// </para>
/// </remarks>
public sealed class DockSteamHandoff : IDockSteamHandoff
{
    /// <summary>The reason that the Downloads page shows while the lease is active.</summary>
    public const string HoldReason = "A game is using Steam.";

    private const string LogSource = "DockSteamHandoff";

    private readonly ISteamLibrary _library;
    private readonly SteamService _service;
    private readonly IDockTokenChannel _channel;
    private readonly ILog _log;
    private readonly Lock _lock = new();
    private bool _active;

    // The lease that the caller holds, from its return until its disposal begins.
    private Lease? _lease;

    /// <summary>Creates the hand-off.</summary>
    /// <param name="library">The library whose downloads are held.</param>
    /// <param name="service">The Steam service whose session signs off.</param>
    /// <param name="channel">The way of the saved token to the Dock host.</param>
    /// <param name="log">The log.</param>
    public DockSteamHandoff(ISteamLibrary library, SteamService service, IDockTokenChannel channel, ILog log)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(log);
        _library = library;
        _service = service;
        _channel = channel;
        _log = log;
    }

    /// <inheritdoc />
    public async Task<IAsyncDisposable> SignOffForDockAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_active)
            {
                throw new InvalidOperationException("A Dock session holds Steam already; one runs per app process.");
            }

            _active = true;
        }

        IAsyncDisposable hold;
        try
        {
            hold = await _library.HoldAsync(HoldReason, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Nothing else happened; a cancelled hold gave itself back.
            End();
            throw;
        }

        try
        {
            await _service.SignOffKeepingSignInAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Signing off for the Dock session failed with {exception.GetType().Name}, so the session is resumed.");
            await SettleSignOffAsync().ConfigureAwait(false);
            _service.EndDockSignOff();
            _ = StartResume();
            await ReleaseAsync(hold).ConfigureAwait(false);
            End();
            throw;
        }

        _log.Write(LogLevel.Information, LogSource, "The session is signed off for the Dock session; the saved sign-in stays.");
        var lease = new Lease(this, hold);
        lock (_lock)
        {
            _lease = lease;
        }

        return lease;
    }

    /// <inheritdoc />
    public async Task<DockTokenHandover> HandTokenOverAsync(CancellationToken cancellationToken)
    {
        Lease lease;
        lock (_lock)
        {
            lease = _lease ?? throw NoActiveLease();
        }

        DockTokenHandover? result;
        try
        {
            var saved = await _service.ReadSavedSignInAsync(cancellationToken).ConfigureAwait(false);
            result = saved is null ? DockTokenHandover.NothingSaved : Set(lease, saved.RefreshToken.Reveal());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The type alone: a message may come from a store or a channel that this class does not know.
            _log.Write(LogLevel.Warning, LogSource, $"Handing the saved sign-in to the Dock host failed with {exception.GetType().Name}.");
            return DockTokenHandover.Failed;
        }

        if (result is not { } ended)
        {
            throw NoActiveLease();
        }

        _log.Write(LogLevel.Information, LogSource, $"Handing the saved sign-in to the Dock host ended with {ended}.");
        return ended;
    }

    private static InvalidOperationException NoActiveLease() =>
        new("The Steam session is not signed off for a Dock session, so no Dock host can take the token.");

    // Gives the channel the token's bytes. Null when the lease ended meanwhile.
    private DockTokenHandover? Set(Lease lease, string token)
    {
        var bytes = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(token), pinned: true);
        try
        {
            Encoding.UTF8.GetBytes(token, bytes);
            lock (_lock)
            {
                if (_lease != lease)
                {
                    return null;
                }

                return _channel.SetToken(bytes) ? DockTokenHandover.HandedOver : DockTokenHandover.NoChannel;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    // The lease's end begins: no token follows from here on, and one that waits is dropped.
    private void EndLease()
    {
        lock (_lock)
        {
            _lease = null;
            try
            {
                _channel.Clear();
            }
            catch (Exception exception)
            {
                _log.Write(LogLevel.Error, LogSource, $"Dropping the Dock host's token failed with {exception.GetType().Name}.");
            }
        }
    }

    // A sign-off that was cancelled may still be on its way: the log-off is not confirmed yet. A resume
    // that began then would restart the connection under the sign-off, whose disconnection would not
    // reconnect. So the failure path waits for the session to settle first, bounded by the session's own
    // log-off timeout, by asking for the sign-off again, which joins the pending one.
    private async Task SettleSignOffAsync()
    {
        try
        {
            await _service.SignOffKeepingSignInAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Settling the sign-off failed with {exception.GetType().Name}.");
        }
    }

    private void End()
    {
        lock (_lock)
        {
            _active = false;
        }
    }

    // Ends the block on logons and starts the resume, and observes its end without waiting for it:
    // a failure is logged by type. Never throws.
    private Task StartResume()
    {
        try
        {
            return _service.ResumeAsync(CancellationToken.None).ContinueWith(
                (task, state) =>
                {
                    var log = (ILog)state!;
                    if (task.IsFaulted)
                    {
                        log.Write(LogLevel.Warning, LogSource, $"Resuming after the Dock session failed with {task.Exception!.GetBaseException().GetType().Name}.");
                    }
                    else if (task.IsCompletedSuccessfully)
                    {
                        log.Write(LogLevel.Information, LogSource, $"Resuming after the Dock session ended with {task.Result.Outcome}.");
                    }
                },
                _log,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Resuming after the Dock session failed with {exception.GetType().Name}.");
            return Task.CompletedTask;
        }
    }

    private async Task ReleaseAsync(IAsyncDisposable hold)
    {
        try
        {
            await hold.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Releasing the downloads failed with {exception.GetType().Name}.");
        }
    }

    private sealed class Lease(DockSteamHandoff owner, IAsyncDisposable hold) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            owner.EndLease();
            owner._service.EndDockSignOff();
            try
            {
                _ = owner.StartResume();
            }
            finally
            {
                await owner.ReleaseAsync(hold).ConfigureAwait(false);
                owner.End();
            }
        }
    }
}
