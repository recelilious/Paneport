// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Logging;

namespace Paneport.Core.Sessions;

/// <summary>
/// The files of the diagnostics export (S5.0.2), one text file each, below the caches folder. The
/// text is already free of personal data when it comes here (<see cref="EvidenceReport"/>).
/// </summary>
public sealed class EvidenceStore
{
    /// <summary>How many files the folder keeps; older ones are deleted.</summary>
    public const int Kept = 5;

    /// <summary>The ending of a file's name.</summary>
    public const string Extension = ".txt";

    private const string FolderName = "evidence";
    private const string Prefix = "paneport-evidence-";
    private const string LogSource = nameof(EvidenceStore);

    private readonly string _folder;
    private readonly ILog _log;

    /// <summary>Creates the store.</summary>
    /// <param name="cachesFolder">The app's caches folder; the files lie in its folder <c>evidence</c>.</param>
    /// <param name="log">The log.</param>
    public EvidenceStore(string cachesFolder, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachesFolder);
        ArgumentNullException.ThrowIfNull(log);
        _folder = Path.Combine(cachesFolder, FolderName);
        _log = log;
    }

    /// <summary>Lists the files, the newest first.</summary>
    /// <returns>The full paths.</returns>
    public IReadOnlyList<string> List()
    {
        try
        {
            if (!Directory.Exists(_folder))
            {
                return [];
            }

            // The names hold the time, so their order is the order of the exports; without the ending,
            // so that "-2" of a second export in one second sorts after the first.
            return [.. Directory.EnumerateFiles(_folder, Prefix + "*" + Extension)
                .OrderByDescending(Path.GetFileNameWithoutExtension, StringComparer.Ordinal)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Listing the diagnostics exports failed with {exception.GetType().Name}.");
            return [];
        }
    }

    /// <summary>Writes an export and deletes the oldest files beyond <see cref="Kept"/>.</summary>
    /// <param name="text">The text, as <see cref="EvidenceReport.Build"/> gives it.</param>
    /// <param name="madeAt">When the export was made; it names the file, in UTC.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The file's full path.</returns>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public async Task<string> WriteAsync(string text, DateTimeOffset madeAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        Directory.CreateDirectory(_folder);
        var name = Prefix + madeAt.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(_folder, name + Extension);

        // Two exports in one second do not overwrite each other.
        for (var number = 2; File.Exists(path); number++)
        {
            path = Path.Combine(_folder, $"{name}-{number}{Extension}");
        }

        await File.WriteAllTextAsync(path, text, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        Prune();
        return path;
    }

    private void Prune()
    {
        foreach (var path in List().Skip(Kept))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Deleting an old diagnostics export failed with {exception.GetType().Name}.");
            }
        }
    }
}
