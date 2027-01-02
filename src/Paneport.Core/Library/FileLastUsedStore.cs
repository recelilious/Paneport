// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Compat;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

/// <summary>
/// Keeps the times in <c>last-used.json</c> beside the app's settings, in the settings folder of C-0004
/// section 4, with a title's identity and its two times, or the Windows files of a program that was removed, and
/// nothing else.
/// </summary>
/// <remarks>
/// The file is read once and then held in memory. A change shows in <see cref="Snapshot"/> at once, or
/// when the reading ends where it has not yet, and is then written as <see cref="FileSettingsStore"/>
/// writes. A file that cannot be read, or of a version that this build does not know, counts as empty, and
/// <see cref="ReadFailed"/> says so.
/// No title and no time goes into the log.
/// </remarks>
public sealed class FileLastUsedStore : ILastUsedStore, IDisposable
{
    /// <summary>The file's name.</summary>
    public const string FileName = "last-used.json";

    private const string TemporaryName = FileName + ".tmp";
    private const string LogSource = nameof(FileLastUsedStore);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly IFileSystem _files;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly string _path;
    private readonly string _temporaryPath;
    private volatile Dictionary<TitleId, LastUse> _snapshot = [];
    private volatile bool _readFailed;
    private TaskCompletionSource? _loaded;

    /// <summary>Opens the store.</summary>
    /// <param name="folder">The settings folder, which exists.</param>
    /// <param name="files">The file system.</param>
    /// <param name="time">The clock that gives the times.</param>
    /// <param name="log">The log.</param>
    public FileLastUsedStore(string folder, IFileSystem files, TimeProvider time, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _files = files;
        _time = time;
        _log = log;
        _path = Path.Combine(folder, FileName);
        _temporaryPath = Path.Combine(folder, TemporaryName);
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyDictionary<TitleId, LastUse> Snapshot => _snapshot;

    /// <inheritdoc />
    public bool ReadFailed => _readFailed;

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource loaded;
        bool first;
        lock (_lock)
        {
            first = _loaded is null;
            loaded = _loaded ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        if (first)
        {
            _ = ReadAsync(loaded);
        }

        return loaded.Task.WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task PlayedAsync(TitleId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var now = _time.GetUtcNow();
        return ChangeAsync(titles =>
        {
            var use = titles.GetValueOrDefault(id) with { Played = now };

            // An added title that came later than it was played: the clock was ahead then or is behind now.
            // Nothing says which, so the time stays and is marked, also once it has passed.
            if (id.SteamAppId is null && use.Arrived > now)
            {
                use = use with { ArrivedIsUncertain = true };
            }

            titles[id] = use;
            return true;
        });
    }

    /// <inheritdoc />
    public Task ArrivedAsync(TitleId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var now = _time.GetUtcNow();
        return ChangeAsync(titles =>
        {
            titles[id] = titles.GetValueOrDefault(id) with { Arrived = now, ArrivedIsUncertain = false, Prefix = null };
            return true;
        });
    }

    /// <inheritdoc />
    public Task RemovedAsync(TitleId id, PrefixMode? prefix)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (prefix is null)
        {
            return ForgetAsync([id]);
        }

        return ChangeAsync(titles =>
        {
            titles[id] = new LastUse(null, null) { Prefix = prefix };
            return true;
        });
    }

    /// <inheritdoc />
    public Task ForgetAsync(IReadOnlyCollection<TitleId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ChangeAsync(titles =>
        {
            var forgotten = false;
            foreach (var id in ids)
            {
                forgotten |= titles.Remove(id);
            }

            return forgotten;
        });
    }

    /// <inheritdoc />
    public void Dispose() => _writing.Dispose();

    private async Task ChangeAsync(Func<Dictionary<TitleId, LastUse>, bool> change)
    {
        // Once the file was read this does not wait, so the snapshot changes before the call returns.
        await LoadAsync(CancellationToken.None).ConfigureAwait(false);
        lock (_lock)
        {
            var next = new Dictionary<TitleId, LastUse>(_snapshot);
            if (!change(next))
            {
                return;
            }

            _snapshot = next;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        await WriteAsync().ConfigureAwait(false);
    }

    // Writes what is known when its turn comes, so that writes in any order leave the latest.
    private async Task WriteAsync()
    {
        await _writing.WaitAsync().ConfigureAwait(false);
        try
        {
            var titles = new SortedDictionary<string, LastUsedEntry>(StringComparer.Ordinal);
            foreach (var (id, use) in _snapshot)
            {
                titles[id.ToString()] = new LastUsedEntry
                {
                    Played = use.Played,
                    Arrived = use.Arrived,
                    ArrivedIsUncertain = use.ArrivedIsUncertain,
                    Prefix = use.Prefix is { } prefix ? CompatNames.Prefix.NameOf(prefix) : null,
                };
            }

            var document = new LastUsedDocument { Version = LastUsedDocument.CurrentVersion, Titles = titles };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, SettingsJsonContext.Default.LastUsedDocument);
            await _files.WriteAllBytesAsync(_temporaryPath, bytes, CancellationToken.None).ConfigureAwait(false);
            _files.ReplaceFile(_temporaryPath, _path);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Writing the last-used file failed with {exception.GetType().Name}.");
            RemoveTemporaryFile();
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task ReadAsync(TaskCompletionSource loaded)
    {
        var titles = new Dictionary<TitleId, LastUse>();
        try
        {
            if (_files.FileExists(_path))
            {
                var bytes = await _files.ReadAllBytesAsync(_path, CancellationToken.None).ConfigureAwait(false);
                var document = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.LastUsedDocument);
                if (document is { Version: LastUsedDocument.CurrentVersion, Titles: { } kept })
                {
                    foreach (var (text, entry) in kept)
                    {
                        if (entry is not null && TitleId.TryParse(text, out var id))
                        {
                            titles[id] = new LastUse(entry.Played, entry.Arrived)
                            {
                                ArrivedIsUncertain = entry.ArrivedIsUncertain,
                                Prefix = PrefixNamed(entry.Prefix),
                            };
                        }
                    }
                }
                else
                {
                    _readFailed = true;
                    _log.Write(LogLevel.Warning, LogSource, "The last-used file could not be read; it counts as empty.");
                }
            }
        }
        catch (Exception exception)
        {
            _readFailed = true;
            _log.Write(LogLevel.Warning, LogSource, $"Reading the last-used file failed with {exception.GetType().Name}.");
        }

        // The load ends before the listeners hear of it, so that none of them can hold it up.
        _snapshot = titles;
        loaded.SetResult();
        if (titles.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // A name that this build does not know is no reason to reject the file.
    private static PrefixMode? PrefixNamed(string? name) =>
        name is not null && CompatNames.Prefix.TryParse(name, out var prefix) ? prefix : null;

    private void RemoveTemporaryFile()
    {
        try
        {
            _files.DeleteFile(_temporaryPath);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing the temporary last-used file failed with {exception.GetType().Name}.");
        }
    }
}
