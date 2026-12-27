// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Storage;

namespace Paneport.Core.Compat;

/// <summary>
/// Keeps the user's defaults in <c>defaults.json</c> in the settings folder of C-0004 section 4.
/// </summary>
/// <remarks>
/// <para>
/// A save writes a temporary file in the same folder and then moves it over the file in one step, so a
/// save that fails or is interrupted leaves the previous file. The store runs one operation at a time.
/// </para>
/// <para>
/// A file whose content cannot be read, such as one that a newer build wrote, counts as nothing set. It
/// is moved to <see cref="UnreadableName"/> and an empty file takes its place. A file that the system
/// cannot read stays where it is.
/// </para>
/// <para>
/// Before the file exists, the three settings that used to hold for the whole app are taken from
/// <c>settings.json</c>: the language, the touch mode and the heat preset, each only where it differs from
/// the app's own default, because a value that nobody touched must give way to a reviewed one.
/// </para>
/// </remarks>
public sealed class FileUserDefaultsStore : IUserDefaultsStore, IDisposable
{
    /// <summary>The file's name.</summary>
    public const string FileName = "defaults.json";

    /// <summary>The name under which a file whose content cannot be read is kept.</summary>
    public const string UnreadableName = "defaults-unreadable.json";

    private const string TemporaryName = FileName + ".tmp";
    private const string LogSource = nameof(FileUserDefaultsStore);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly ISettingsStore _settings;
    private readonly string _path;
    private readonly string _temporaryPath;
    private readonly string _unreadablePath;

    /// <summary>Opens the store.</summary>
    /// <param name="folder">The settings folder, which exists.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    /// <param name="settings">The app's settings, from which the older values are taken.</param>
    public FileUserDefaultsStore(string folder, IFileSystem files, ILog log, ISettingsStore settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(settings);
        _files = files;
        _log = log;
        _settings = settings;
        _path = Path.Combine(folder, FileName);
        _temporaryPath = Path.Combine(folder, TemporaryName);
        _unreadablePath = Path.Combine(folder, UnreadableName);
    }

    /// <inheritdoc />
    public async Task<UserDefaults> LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (defaults, isNew) = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (isNew && defaults != UserDefaults.Empty)
            {
                await TryWriteAsync(defaults, cancellationToken).ConfigureAwait(false);
            }

            return defaults;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the user's defaults failed with {exception.GetType().Name}; nothing is set.");
            return UserDefaults.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The changed defaults break a rule.</exception>
    /// <exception cref="OperationCanceledException">The update was cancelled before the file was replaced.</exception>
    /// <exception cref="IOException">
    /// The file could not be read or written, and stays as it is. The message can hold a local path.
    /// </exception>
    public async Task UpdateAsync(Func<UserDefaults, UserDefaults> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (saved, _) = await ReadAsync(cancellationToken).ConfigureAwait(false);
            await WriteAsync(UserDefaultsJson.Write(change(saved)), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    // The saved defaults, or what the older settings give where there is no file yet (IsNew). Under the gate.
    // A file that the system cannot read, and one that cannot be moved aside, end in an exception.
    private async Task<(UserDefaults Defaults, bool IsNew)> ReadAsync(CancellationToken cancellationToken)
    {
        if (!_files.FileExists(_path))
        {
            var old = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
            return (FromOlderSettings(old), true);
        }

        var bytes = await _files.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        var (defaults, broken) = UserDefaultsJson.Read(bytes);
        if (defaults is not null)
        {
            return (defaults, false);
        }

        _log.Write(LogLevel.Warning, LogSource, $"The user's defaults cannot be read ({broken}); nothing is set.");
        _files.ReplaceFile(_path, _unreadablePath);

        // Without a file, the next read would bring the older settings back.
        await TryWriteAsync(UserDefaults.Empty, cancellationToken).ConfigureAwait(false);
        return (UserDefaults.Empty, false);
    }

    private static UserDefaults FromOlderSettings(AppSettings old)
    {
        var fallback = AppSettings.Default;
        var locale = LocaleOption.Find(old.Locale)?.Tag;
        var play = new PlaySettings
        {
            Locale = locale == fallback.Locale ? null : locale,
            Touch = old.TouchMouseMode == fallback.TouchMouseMode ? null : old.TouchMouseMode,
        };
        HeatPreset? heat = old.HeatPreset == fallback.HeatPreset ? null : old.HeatPreset;
        return new UserDefaults
        {
            Graphics = heat is null ? null : new GraphicsSettings { HeatPreset = heat },
            Play = play == new PlaySettings() ? null : play,
        };
    }

    // A write that a read asked for. Its failure costs nothing that the next read cannot make again.
    private async Task TryWriteAsync(UserDefaults defaults, CancellationToken cancellationToken)
    {
        try
        {
            await WriteAsync(UserDefaultsJson.Write(defaults), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Writing the user's defaults failed with {exception.GetType().Name}.");
        }
    }

    // Replaces the file in one step. Under the gate.
    private async Task WriteAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        try
        {
            await _files.WriteAllBytesAsync(_temporaryPath, bytes, cancellationToken).ConfigureAwait(false);

            // The last point at which a newer change can still stop this save.
            cancellationToken.ThrowIfCancellationRequested();
            _files.ReplaceFile(_temporaryPath, _path);
        }
        catch
        {
            RemoveTemporaryFile();
            throw;
        }
    }

    private void RemoveTemporaryFile()
    {
        try
        {
            _files.DeleteFile(_temporaryPath);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing the temporary defaults file failed with {exception.GetType().Name}.");
        }
    }
}
