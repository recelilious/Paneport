// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Controls;

/// <summary>
/// Keeps the user's own control presets in the folder <c>controls/</c> of C-0004 section 4: one file each, in a folder
/// of the title that it belongs to, or in <c>shared/</c>.
/// </summary>
/// <remarks>
/// <para>
/// A file holds the text of <see cref="ControlPresetCode"/> and has the preset's id as its name. A save writes a
/// temporary file and moves it over the file in one step. The store runs one operation at a time.
/// </para>
/// <para>
/// A file that is damaged, or that a newer version of the app wrote, counts as missing and stays where it is. Nothing
/// writes over it, because a new preset gets a new id.
/// </para>
/// <para>No line of the log names a preset or says what is in it (C-0008 section 7).</para>
/// </remarks>
public sealed class ControlPresetStore : IDisposable
{
    // No title is called that: the name of its folder begins with steam- or local-.
    private const string SharedFolder = "shared";
    private const string Extension = ".txt";
    private const string LogSource = nameof(ControlPresetStore);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _folder;
    private readonly IFileSystem _files;
    private readonly ILog _log;

    /// <summary>Opens the store.</summary>
    /// <param name="folder">The folder <c>controls/</c>, which exists.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    public ControlPresetStore(string folder, IFileSystem files, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _folder = folder;
        _files = files;
        _log = log;
    }

    /// <summary>Reads the presets that belong to a title, or those that all titles share.</summary>
    /// <param name="title">The title, or null for the shared ones.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The presets that can be read, in the order in which they were made.</returns>
    public Task<IReadOnlyList<OwnPreset>> ListAsync(TitleId? title, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<OwnPreset>>(
            async () =>
            {
                var presets = new List<OwnPreset>();
                foreach (var id in IdsIn(FolderOf(title)).Order(StringComparer.Ordinal))
                {
                    if (await ReadAsync(id, title, cancellationToken).ConfigureAwait(false) is { } preset)
                    {
                        presets.Add(preset);
                    }
                }

                return presets;
            },
            cancellationToken);

    /// <summary>Reads a preset that a title can use: one of its own or a shared one.</summary>
    /// <param name="id">The preset's id.</param>
    /// <param name="title">The title.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The preset, or null when there is none for this title that can be read.</returns>
    public Task<OwnPreset?> FindAsync(string id, TitleId title, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        return !ControlPresetNames.IsOwn(id)
            ? Task.FromResult<OwnPreset?>(null)
            : RunAsync(
                async () => await ReadAsync(id, title, cancellationToken).ConfigureAwait(false)
                    ?? await ReadAsync(id, null, cancellationToken).ConfigureAwait(false),
                cancellationToken);
    }

    /// <summary>Saves a preset in place of its file, in one step.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="cancellationToken">Cancels the save before the file is replaced.</param>
    /// <returns>A task that completes once the file is replaced.</returns>
    /// <exception cref="ArgumentException">The id is not one of the user's own, or the preset breaks a limit.</exception>
    /// <exception cref="IOException">
    /// The file could not be written, and stays as it is. The message can hold a local path, so a caller logs only the
    /// type. The same holds for <see cref="UnauthorizedAccessException"/>.
    /// </exception>
    public Task SaveAsync(OwnPreset preset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preset);
        CheckId(preset.Id);
        var bytes = Encoding.ASCII.GetBytes(ControlPresetCode.Write(preset.Preset) + "\n");
        var path = FileOf(preset.Id, preset.Title);
        var temporary = path + ".tmp";
        return RunAsync(
            async () =>
            {
                _files.CreateDirectory(FolderOf(preset.Title));
                try
                {
                    await _files.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    _files.ReplaceFile(temporary, path);
                }
                catch
                {
                    TryDelete(temporary);
                    throw;
                }

                return true;
            },
            cancellationToken);
    }

    /// <summary>Makes a preset of one title one that all titles share.</summary>
    /// <param name="id">The preset's id, which it keeps.</param>
    /// <param name="title">The title that it belongs to.</param>
    /// <param name="cancellationToken">Cancels the change before it starts.</param>
    /// <returns>A task that completes once the file is moved.</returns>
    /// <exception cref="IOException">The file could not be moved, and stays where it is.</exception>
    public Task ShareAsync(string id, TitleId title, CancellationToken cancellationToken)
    {
        CheckId(id);
        ArgumentNullException.ThrowIfNull(title);
        return RunAsync(
            () =>
            {
                _files.CreateDirectory(FolderOf(null));
                _files.ReplaceFile(FileOf(id, title), FileOf(id, null));
                return Task.FromResult(true);
            },
            cancellationToken);
    }

    /// <summary>Deletes a preset.</summary>
    /// <param name="id">The preset's id.</param>
    /// <param name="title">The title that it belongs to, or null for a shared one.</param>
    /// <param name="cancellationToken">Cancels the deletion before it starts.</param>
    /// <returns>A task that completes once the file is gone.</returns>
    /// <exception cref="IOException">The file could not be deleted.</exception>
    public Task DeleteAsync(string id, TitleId? title, CancellationToken cancellationToken)
    {
        CheckId(id);
        return RunAsync(
            () =>
            {
                _files.DeleteFile(FileOf(id, title));
                return Task.FromResult(true);
            },
            cancellationToken);
    }

    /// <summary>
    /// Deletes all presets that belong to a title, also those that cannot be read, as the removal of a title that the
    /// user added does (C-0008 section 7).
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="cancellationToken">Cancels the deletion before it starts.</param>
    /// <returns>A task that completes once they are gone.</returns>
    /// <exception cref="IOException">Some could not be deleted.</exception>
    public Task DeleteAllOfAsync(TitleId title, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        return RunAsync(
            () =>
            {
                var folder = FolderOf(title);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return Task.FromResult(true);
            },
            cancellationToken);
    }

    /// <summary>Gets whether presets belong to a title, which <see cref="DeleteAllOfAsync"/> would delete.</summary>
    /// <param name="title">The title.</param>
    /// <returns>Whether there is one. A folder that cannot be listed counts as one with presets.</returns>
    public bool HasAnyOf(TitleId title)
    {
        ArgumentNullException.ThrowIfNull(title);
        try
        {
            return IdsIn(FolderOf(title)).Any();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // The presets that belong to a title, of all titles but one, or of all of them for null.
    internal async Task<IReadOnlyList<OwnPreset>> ListOfOthersAsync(TitleId? title, CancellationToken cancellationToken)
    {
        var presets = new List<OwnPreset>();
        foreach (var folder in Directory.Exists(_folder) ? Directory.EnumerateDirectories(_folder) : [])
        {
            if (TitleId.TryParse(Path.GetFileName(folder), out var other) && other != title)
            {
                presets.AddRange(await ListAsync(other, cancellationToken).ConfigureAwait(false));
            }
        }

        return presets;
    }

    // The name itself where no preset has it that stands in a list with this one, unless a number is wanted in any
    // case, else with the first number from 2 on that none has. A title's preset stands in the list of that title. A
    // shared one, for which the title is null, stands in those of all titles. The preset with the id does not count.
    internal async Task<string> FreeNameAsync(
        TitleId? title, string name, bool numbered, CancellationToken cancellationToken, string? id = null)
    {
        var own = await (title is null ? ListOfOthersAsync(null, cancellationToken) : ListAsync(title, cancellationToken))
            .ConfigureAwait(false);
        var shared = await ListAsync(null, cancellationToken).ConfigureAwait(false);
        var taken = ShippedPresets.Names.Select(shipped => ShippedPresets.Find(shipped)!.Name)
            .Concat(own.Concat(shared).Where(preset => preset.Id != id).Select(preset => preset.Preset.Name))
            .Select(ControlPresetRules.SeenOf)
            .ToHashSet(StringComparer.Ordinal);
        var free = name;
        for (var number = 2; (numbered && free == name) || taken.Contains(ControlPresetRules.SeenOf(free)); number++)
        {
            var suffix = string.Create(CultureInfo.InvariantCulture, $" {number}");
            var length = Math.Min(name.Length, ControlPresetRules.MaxNameLength - suffix.Length);

            // Half of a surrogate pair is no character.
            if (length < name.Length && char.IsHighSurrogate(name[length - 1]))
            {
                length--;
            }

            free = name[..length].TrimEnd() + suffix;
        }

        return free;
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private static IEnumerable<string> IdsIn(string folder) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder)
            .Where(file => Path.GetExtension(file) == Extension)
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .Where(ControlPresetNames.IsOwn)
        : [];

    private static void CheckId(string id)
    {
        if (!ControlPresetNames.IsOwn(id))
        {
            throw new ArgumentException("This is no id of a preset of the user's own.", nameof(id));
        }
    }

    private string FolderOf(TitleId? title) => Path.Combine(_folder, title?.ToString() ?? SharedFolder);

    private string FileOf(string id, TitleId? title) => Path.Combine(FolderOf(title), id + Extension);

    // The preset in a file, or null for one that is missing or cannot be read: nothing about a preset stops a launch.
    private async Task<OwnPreset?> ReadAsync(string id, TitleId? title, CancellationToken cancellationToken)
    {
        var path = FileOf(id, title);
        if (!_files.FileExists(path))
        {
            return null;
        }

        try
        {
            // The app writes none that is longer than a text may be. A longer one is not read into the memory.
            var read = new FileInfo(path).Length > ControlPresetCode.MaxTextLength
                ? new ControlPresetCodeResult(null, ControlPresetCodeProblem.TooLong)
                : ControlPresetCode.Read(Encoding.ASCII.GetString(
                    await _files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)));
            if (read.Preset is { } preset)
            {
                return new OwnPreset(id, title, preset);
            }

            _log.Write(LogLevel.Warning, LogSource, $"A control preset cannot be read ({read.Problem}) and counts as missing.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading a control preset failed with {exception.GetType().Name}; it counts as missing.");
        }

        return null;
    }

    private async Task<T> RunAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await operation().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // After a failed save, whose own exception is the one that matters.
    private void TryDelete(string file)
    {
        try
        {
            _files.DeleteFile(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing a temporary file failed with {exception.GetType().Name}.");
        }
    }
}
