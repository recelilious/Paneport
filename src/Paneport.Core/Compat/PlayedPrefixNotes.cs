// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Settings;

namespace Paneport.Core.Compat;

/// <summary>
/// Notes <c>prefix</c> for the titles that were played before a title's first start noted it, so that no later
/// change moves them away from their saves (C-0008 section 5; docs/design/compat-db.md).
/// </summary>
/// <remarks>
/// <para>
/// The first pass looks at every title with a device entry, because the times of use began later than the games
/// did, and each title that was ever started has an entry. Once it has noted them all, the settings say so
/// (<see cref="AppSettings.PrefixesNoted"/>), and later passes look only at titles that the times of use call
/// played: a new title follows the user's default until its first start. Where those times cannot be read, every
/// title with an entry counts again.
/// </para>
/// <para>
/// The note never holds the user's default. A title that has Windows files of its own ran in them. Without them a
/// title that was played ran in the shared ones. Of any other title nobody knows whether it was started, so the
/// reviewed value counts, else <c>shared</c>. A title with a noted value, and one whose file this build cannot
/// read, stay as they are.
/// </para>
/// <para>Members may be called from any thread. One pass runs at a time.</para>
/// </remarks>
public sealed class PlayedPrefixNotes
{
    private readonly Lock _lock = new();
    private readonly CompatDatabase _compat;
    private readonly ILastUsedStore _lastUsed;
    private readonly ISettingsStore _settings;
    private readonly Func<TitleId, bool> _hasOwnFiles;
    private readonly ILog _log;
    private Task<IReadOnlySet<TitleId>>? _pass;

    /// <summary>Creates the notes.</summary>
    /// <param name="compat">The compatibility database, whose device layer holds the notes.</param>
    /// <param name="lastUsed">The times of use, which say what was played.</param>
    /// <param name="settings">The app settings, which say whether the first pass is done.</param>
    /// <param name="hasOwnFiles">Whether a title has Windows files of its own (<see cref="GameImporter.HasOwnWindowsFiles"/>).</param>
    /// <param name="log">The log.</param>
    public PlayedPrefixNotes(
        CompatDatabase compat, ILastUsedStore lastUsed, ISettingsStore settings, Func<TitleId, bool> hasOwnFiles, ILog log)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(lastUsed);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(hasOwnFiles);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _lastUsed = lastUsed;
        _settings = settings;
        _hasOwnFiles = hasOwnFiles;
        _log = log;
    }

    /// <summary>
    /// Writes the notes that are missing, on a worker thread. A call while a pass runs gets that pass; a later
    /// one looks again, and so tries again what could not be written.
    /// </summary>
    /// <returns>
    /// The titles whose note could not be written, none when all are noted. The task does not fail: when it is not
    /// known which titles to note, or the settings cannot say that the first pass is done, it says so with
    /// <see cref="Unknown"/>.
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

    /// <summary>Gets what stands for every title when it is not known which ones to note.</summary>
    public static TitleId Unknown { get; } = TitleId.Local("unknown-play");

    private async Task<IReadOnlySet<TitleId>> RunAsync()
    {
        var failed = new HashSet<TitleId>();
        var failure = string.Empty;
        var noted = 0;
        try
        {
            var isFirst = !(await _settings.LoadAsync(CancellationToken.None).ConfigureAwait(false)).PrefixesNoted;
            foreach (var (id, wasPlayed) in await FindTitlesAsync(isFirst).ConfigureAwait(false))
            {
                try
                {
                    noted += await NoteAsync(id, wasPlayed).ConfigureAwait(false) ? 1 : 0;
                }
                catch (Exception exception)
                {
                    failed.Add(id);
                    failure = exception.GetType().Name;
                }
            }

            if (isFirst && failed.Count == 0)
            {
                await _settings.UpdateAsync(static settings => settings with { PrefixesNoted = true }, CancellationToken.None)
                    .ConfigureAwait(false);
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
            _log.Write(LogLevel.Information, nameof(PlayedPrefixNotes), $"Noted the Windows files of {noted} titles.");
        }

        if (failed.Count > 0)
        {
            _log.Write(LogLevel.Warning, nameof(PlayedPrefixNotes), $"Noting the Windows files of {failed.Count} titles failed with {failure}.");
        }

        return failed;
    }

    // The titles to look at, each with whether a start of it is known.
    private async Task<Dictionary<TitleId, bool>> FindTitlesAsync(bool isFirst)
    {
        await _lastUsed.LoadAsync(CancellationToken.None).ConfigureAwait(false);
        var titles = _lastUsed.Snapshot
            .Where(static use => use.Value.Played is not null)
            .ToDictionary(static use => use.Key, static _ => true);
        if (isFirst || _lastUsed.ReadFailed)
        {
            foreach (var file in await _compat.Device.LoadAllAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (file.Result.Entry is { } entry)
                {
                    titles.TryAdd(entry.Id.ToTitleId(), false);
                }
            }
        }

        return titles;
    }

    // Whether a note was written.
    private async Task<bool> NoteAsync(TitleId id, bool wasPlayed)
    {
        var device = await _compat.Device.LoadAsync(id, CancellationToken.None).ConfigureAwait(false);
        if (device.Status == TitleEntryStatus.Rejected || device.Entry?.Prefix is not null)
        {
            return false;
        }

        var bundled = (await _compat.Bundled.LoadAsync(id, CancellationToken.None).ConfigureAwait(false)).Entry;
        var prefix = _hasOwnFiles(id) ? PrefixMode.Isolated
            : wasPlayed ? PrefixMode.Shared
            : bundled?.Prefix ?? PrefixMode.Shared;
        var saved = await _compat.Device.UpdateAsync(
            id,
            entry => entry is not null
                ? entry.Prefix is null ? entry with { Prefix = prefix } : null
                : TitleEntry.NewForDevice(id, bundled) is { } made ? made with { Prefix = prefix } : null,
            CancellationToken.None).ConfigureAwait(false);
        return saved is not null;
    }
}
