// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

/// <summary>
/// What receives files from a computer (C-0004 section 4): the one transfer and the one server of
/// the app. A head makes it once and puts it into <see cref="Sessions.GameServices"/>. It listens
/// only while its page is open.
/// </summary>
public sealed class FileReceiver : IAsyncDisposable
{
    private bool _disposed;

    /// <summary>Creates it. Nothing of the disk is read and nothing listens yet.</summary>
    /// <param name="options">What it needs from the head.</param>
    public FileReceiver(FileReceiverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        Transfer = new Transfer(new TransferOptions
        {
            ContainerRoot = options.ContainerRoot,
            Storage = options.Storage,
            Gate = options.Gate,
            GameRuns = options.GameRuns,
            FreeBytes = options.FreeBytes,
            Log = options.Log,
            TakenAgain = options.TakenAgain ?? TransferOptions.DefaultTakenAgain,
        });
        Server = new ReceiveServer(Transfer, ReceivePage.Find, options.Time, options.Log, options.Ports);
    }

    internal FileReceiverOptions Options { get; }

    internal Transfer Transfer { get; }

    internal ReceiveServer Server { get; }

    /// <summary>
    /// Puts right what an ended run of the app left. The head calls it at the start. It runs once
    /// and never throws.
    /// </summary>
    /// <returns>A task that completes when the disk is in order.</returns>
    public Task RecoverAsync() => Transfer.RecoverAsync();

    /// <summary>Closes the server, and waits for what still works on the disk.</summary>
    /// <returns>A task that completes when nothing of it runs any more.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await Server.DisposeAsync().ConfigureAwait(false);
        await Transfer.SettleAsync().ConfigureAwait(false);
        Transfer.Dispose();
    }
}
