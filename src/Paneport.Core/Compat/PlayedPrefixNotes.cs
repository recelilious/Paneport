// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Compat;

/// <summary>
/// Notes <c>prefix</c> for the titles that were played before a title's first start noted it, so that no later
/// change moves them away from their saves (C-0008 section 5; docs/design/compat-db.md).
/// </summary>
/// <remarks>
/// <para>
/// A title counts as played where the times of use hold a start of it. Its note is the reviewed value, else
/// <c>shared</c>, and never the user's default: no default could move a title before this note existed, so
/// that is where its saves lie. A title with a noted value, and one whose file this build cannot read, stay as
/// they are.
/// </para>
/// <para>Members may be called from any thread. One pass runs at a time.</para>
/// </remarks>
public sealed class PlayedPrefixNotes
{
    private readonly Lock _lock = new();
    private readonly CompatDatabase _compat;
    private readonly ILastUsedStore _lastUsed;
    private readonly ILog _log;
    private Task<IReadOnlySet<TitleId>>? _pass;

    /// <summary>Creates the notes.</summary>
    /// <param name="compat">The compatibility database, whose device layer holds the notes.</param>
    /// <param name="lastUsed">The times of use, which say what was played.</param>
    /// <param name="log">The log.</param>
    public PlayedPrefixNotes(CompatDatabase compat, ILastUsedStore lastUsed, ILog log)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(lastUsed);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _lastUsed = lastUsed;
        _log = log;
    }

    /// <summary>
    /// Writes the notes that are missing, on a worker thread. A call while a pass runs gets that pass; a later
    /// one looks again, and so tries again what could not be written.
    /// </summary>
    /// <returns>
    /// The played titles whose note could not be written, none when all are noted. The task does not fail: when
    /// the times of use cannot be read, it says so with <see cref="Unknown"/>.
    /// </returns>
    public Task<IReadOnlySet<TitleId>> NoteAsync()
    {
        lock (_lock)
        {
            if (_pass is null || _pass.IsCompleted)
            {
                _pass = Task.Run(RunAsync);
            }

            return _pass;
        }
    }

    /// <summary>Gets what stands for every title when it is not known what was played.</summary>
    public static TitleId Unknown { get; } = TitleId.Local("unknown-play");

    private async Task<IReadOnlySet<TitleId>> RunAsync()
    {
        var failed = new HashSet<TitleId>();
        var failure = string.Empty;
        var noted = 0;
        try
        {
            await _lastUsed.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            foreach (var (id, use) in _lastUsed.Snapshot)
            {
                if (use.Played is null)
                {
                    continue;
                }

                try
                {
                    noted += await NoteAsync(id).ConfigureAwait(false) ? 1 : 0;
                }
                catch (Exception exception)
                {
                    failed.Add(id);
                    failure = exception.GetType().Name;
                }
            }
        }
        catch (Exception exception)
        {
            failed.Add(Unknown);
            failure = exception.GetType().Name;
        }

        // No title is named, and of an exception only its type, because its message can hold a local path.
        if (noted > 0)
        {
            _log.Write(LogLevel.Information, nameof(PlayedPrefixNotes), $"Noted the Windows files of {noted} played titles.");
        }

        if (failed.Count > 0)
        {
            _log.Write(LogLevel.Warning, nameof(PlayedPrefixNotes), $"Noting the Windows files of {failed.Count} played titles failed with {failure}.");
        }

        return failed;
    }

    // Whether a note was written.
    private async Task<bool> NoteAsync(TitleId id)
    {
        var device = await _compat.Device.LoadAsync(id, CancellationToken.None).ConfigureAwait(false);
        if (device.Status == TitleEntryStatus.Rejected || device.Entry?.Prefix is not null)
        {
            return false;
        }

        var bundled = (await _compat.Bundled.LoadAsync(id, CancellationToken.None).ConfigureAwait(false)).Entry;
        var prefix = bundled?.Prefix ?? PrefixMode.Shared;
        var saved = await _compat.Device.UpdateAsync(
            id,
            entry => entry is not null
                ? entry.Prefix is null ? entry with { Prefix = prefix } : null
                : TitleEntry.NewForDevice(id, bundled) is { } made ? made with { Prefix = prefix } : null,
            CancellationToken.None).ConfigureAwait(false);
        return saved is not null;
    }
}
