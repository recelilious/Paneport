// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Storage;

namespace Paneport.Core.Heat;

/// <summary>
/// Keeps the rates in <c>own-rates.json</c> beside the app's settings, in the settings folder of C-0004
/// section 4, with a title's identity and its rate and nothing else.
/// </summary>
/// <remarks>
/// A save writes a temporary file in the same folder and then moves it over the file in one step, as
/// <see cref="FileSettingsStore"/> does. A file that cannot be read, or of a version that this build does
/// not know, counts as empty, and the next save replaces it. The store runs one operation at a time.
/// </remarks>
public sealed class FileOwnRateStore : IOwnRateStore, IDisposable
{
    /// <summary>The file's name.</summary>
    public const string FileName = "own-rates.json";

    private const string TemporaryName = FileName + ".tmp";
    private const string LogSource = nameof(FileOwnRateStore);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly string _path;
    private readonly string _temporaryPath;

    /// <summary>Opens the store.</summary>
    /// <param name="folder">The settings folder, which exists.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    public FileOwnRateStore(string folder, IFileSystem files, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _files = files;
        _log = log;
        _path = Path.Combine(folder, FileName);
        _temporaryPath = Path.Combine(folder, TemporaryName);
    }

    /// <inheritdoc />
    public async Task<int> LoadAsync(TitleId id, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var rates = await ReadAsync(cancellationToken).ConfigureAwait(false);
            return rates.GetValueOrDefault(id.ToString());
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(TitleId id, int rate, CancellationToken cancellationToken) => ChangeAsync(
        rates =>
        {
            var key = id.ToString();
            if (!OwnRateRecognizer.Rates.Contains(rate) || rates.GetValueOrDefault(key) >= rate)
            {
                return false;
            }

            rates[key] = rate;
            return true;
        },
        cancellationToken);

    /// <inheritdoc />
    public Task RemoveAsync(TitleId id, CancellationToken cancellationToken) =>
        ChangeAsync(rates => rates.Remove(id.ToString()), cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task ChangeAsync(Func<SortedDictionary<string, int>, bool> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var rates = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!change(rates))
            {
                return;
            }

            var document = new OwnRateDocument { Version = OwnRateDocument.CurrentVersion, Rates = rates };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, SettingsJsonContext.Default.OwnRateDocument);
            try
            {
                await _files.WriteAllBytesAsync(_temporaryPath, bytes, cancellationToken).ConfigureAwait(false);
                _files.ReplaceFile(_temporaryPath, _path);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Writing the games' own rates failed with {exception.GetType().Name}.");
                RemoveTemporaryFile();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    // The rates of the file, without those that no build would have written; none for a file that is not
    // there or cannot be read.
    private async Task<SortedDictionary<string, int>> ReadAsync(CancellationToken cancellationToken)
    {
        var rates = new SortedDictionary<string, int>(StringComparer.Ordinal);
        try
        {
            if (!_files.FileExists(_path))
            {
                return rates;
            }

            var bytes = await _files.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
            var document = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.OwnRateDocument);
            if (document is { Version: OwnRateDocument.CurrentVersion, Rates: { } kept })
            {
                foreach (var (title, rate) in kept.Where(pair => OwnRateRecognizer.Rates.Contains(pair.Value)))
                {
                    rates[title] = rate;
                }

                return rates;
            }

            _log.Write(LogLevel.Warning, LogSource, "The file of the games' own rates could not be read; none is known.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the games' own rates failed with {exception.GetType().Name}; none is known.");
        }

        return rates;
    }

    private void RemoveTemporaryFile()
    {
        try
        {
            _files.DeleteFile(_temporaryPath);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing the temporary file of the own rates failed with {exception.GetType().Name}.");
        }
    }
}
