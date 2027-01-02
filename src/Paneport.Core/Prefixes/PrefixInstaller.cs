// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Prefixes;

/// <summary>
/// The prefix installer of docs/design/runtime-ios.md section 7. A first install copies the
/// template into a staging folder next to the target, writes the marker last and renames the
/// folder. An update replaces only the folders that the template's marker names, file by file and
/// without the .ini files of the Windows folder that the prefix has, adds the parts of the registry
/// that it names, and rewrites the installed marker last. A prefix without a valid marker is never
/// touched. It also deletes the prefix of a title's own when the player removes the title with it,
/// which its turns keep apart from an install.
/// </summary>
/// <remarks>
/// The log names paths relative to the app container only. A failure is logged and reported with the
/// exception's type, because a message can hold a local path.
/// </remarks>
public sealed class PrefixInstaller : IPrefixInstaller, IDisposable
{
    // In front of the name of a prefix whose first install is not finished.
    internal const string StagingPrefix = ".staging-";

    // In front of the name of a prefix that is being deleted. A dot is in no prefix's name, so
    // nothing takes such a folder for one.
    internal const string RemovedPrefix = ".removed-";

    private const string LogSource = nameof(PrefixInstaller);
    private const string TemporarySuffix = ".paneport-tmp";
    private const string WindowsFolder = "drive_c/windows/";
    private const long Mebibyte = 1024 * 1024;

    private readonly string _containerRoot;
    private readonly string _templateFolder;
    private readonly IPrefixFiles _files;
    private readonly IBackupMarks _marks;
    private readonly ILog _log;
    private readonly Func<string, long?>? _freeBytes;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Whether this run of the app has looked for what an interrupted deletion left. Used under the
    // gate.
    private bool _swept;

    /// <summary>Creates the installer for an app container.</summary>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="templateFolder">The template's folder, <c>wine/prefix-template/</c> in the bundle. It may not exist.</param>
    /// <param name="files">The file operations.</param>
    /// <param name="marks">The backup marks, renewed on the prefixes folder after files in it changed.</param>
    /// <param name="log">The log.</param>
    /// <param name="freeBytes">
    /// Gives the free space of the volume that holds a folder, or null when the system does not say. The log
    /// says what the files from the bundle took of it; without this it does not.
    /// </param>
    public PrefixInstaller(
        string containerRoot,
        string templateFolder,
        IPrefixFiles files,
        IBackupMarks marks,
        ILog log,
        Func<string, long?>? freeBytes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(templateFolder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(log);
        _containerRoot = containerRoot;
        _templateFolder = templateFolder;
        _files = files;
        _marks = marks;
        _log = log;
        _freeBytes = freeBytes;
    }

    private string PrefixesPath => StorageLayout.PathOf(_containerRoot, StorageLayout.Prefixes);

    // Whether the latest deletion found another run at work and had to wait for it; tests ask.
    internal bool DeletionWaited { get; private set; }

    /// <inheritdoc />
    public string PathOf(string prefixName)
    {
        CheckName(prefixName);
        return Path.Combine(PrefixesPath, prefixName);
    }

    /// <inheritdoc />
    public async Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken)
    {
        CheckName(prefixName);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(
                () =>
                {
                    Sweep();
                    return Run(prefixName, cancellationToken);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteOwnAsync(TitleId id, Func<bool> isSessionThere, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(isSessionThere);
        var prefix = PathOf(PrefixNames.Of(id, PrefixMode.Isolated));
        var turn = _gate.WaitAsync(cancellationToken);
        DeletionWaited = !turn.IsCompleted;
        await turn.ConfigureAwait(false);
        try
        {
            return await Task.Run(() => DeleteOwn(prefix, isSessionThere), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Releases the lock that serializes the runs.</summary>
    public void Dispose() => _gate.Dispose();

    private static void CheckName(string prefixName)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefixName);
        if (!prefixName.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            throw new ArgumentException("A prefix name holds ASCII letters, digits and hyphens only.", nameof(prefixName));
        }
    }

    private static string Resolve(string root, string relative) =>
        Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    // The profile files directly in the Windows folder, such as win.ini. Games keep settings and
    // scores in them, so an update leaves those that a prefix has.
    private static bool IsProfileFile(string path) =>
        path.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase)
        && path.IndexOf('/', WindowsFolder.Length) < 0
        && path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);

    // The rename is the whole of the commit: before it nothing has changed, and after it the title
    // has no Windows files of its own, however far the deletion gets.
    private bool DeleteOwn(string prefix, Func<bool> isSessionThere)
    {
        if (isSessionThere())
        {
            _log.Write(LogLevel.Warning, LogSource, "A Windows session is there, so no Windows files are deleted.");
            return false;
        }

        if (!_files.DirectoryExists(prefix))
        {
            return true;
        }

        // A name of its own each time, so that what an earlier deletion left is never in the way.
        var removed = Path.Combine(PrefixesPath, RemovedPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            _files.MoveDirectory(prefix, removed);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Setting Windows files aside failed with {exception.GetType().Name}; they stay.");
            return false;
        }

        DeleteRemoved(removed);
        return true;
    }

    private void DeleteRemoved(string folder)
    {
        try
        {
            _files.DeleteDirectoryTree(folder);
        }
        catch (Exception exception)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                $"Some files of removed Windows files are left ({exception.GetType().Name}); the next start of the app deletes them.");
        }
    }

    // What an interrupted deletion left goes with the first run of a process. It never fails an
    // install.
    private void Sweep()
    {
        if (_swept)
        {
            return;
        }

        _swept = true;
        try
        {
            foreach (var name in _files.ListFolders(PrefixesPath).Where(name => name.StartsWith(RemovedPrefix, StringComparison.Ordinal)))
            {
                DeleteRemoved(Path.Combine(PrefixesPath, name));
            }
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Looking for removed Windows files failed with {exception.GetType().Name}.");
        }
    }

    private PrefixInstallResult Run(string prefixName, CancellationToken cancellationToken)
    {
        var shown = $"{StorageLayout.Prefixes.RelativePath}/{prefixName}";
        var markerPath = Path.Combine(_templateFolder, TemplateMarker.FileName);
        if (!_files.FileExists(markerPath))
        {
            _log.Write(LogLevel.Information, LogSource, "The app bundle holds no prefix template; no prefix is installed.");
            return new PrefixInstallResult(PrefixInstallOutcome.NoTemplate, shown, null, null);
        }

        try
        {
            var templateBytes = _files.ReadAllBytes(markerPath);
            if (!TemplateMarker.TryParse(templateBytes, out var template, out var problem))
            {
                _log.Write(LogLevel.Error, LogSource, $"The bundled template's marker is refused: {problem}.");
                return new PrefixInstallResult(PrefixInstallOutcome.Failed, shown, null, null, "template marker invalid");
            }

            var target = PathOf(prefixName);
            _files.CreateDirectory(PrefixesPath);
            var result = _files.DirectoryExists(target)
                ? Existing(shown, target, template!, templateBytes, cancellationToken)
                : FirstInstall(prefixName, shown, target, template!, templateBytes, cancellationToken);
            if (result.Outcome is PrefixInstallOutcome.Installed or PrefixInstallOutcome.Updated)
            {
                MarkPrefixesFolder();
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Installing {shown} was cancelled; the next run repeats it.");
            throw;
        }
        catch (BundledTemplateException exception)
        {
            // The reason holds no local path (BundledTemplateException.cs).
            _log.Write(LogLevel.Error, LogSource, $"Installing {shown} failed: {exception.Reason}; the next run repeats it.");
            return new PrefixInstallResult(PrefixInstallOutcome.Failed, shown, null, null, exception.Reason);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Error, LogSource, $"Installing {shown} failed with {exception.GetType().Name}; the next run repeats it.");
            return new PrefixInstallResult(PrefixInstallOutcome.Failed, shown, null, null, exception.GetType().Name);
        }
    }

    private PrefixInstallResult FirstInstall(
        string prefixName,
        string shown,
        string target,
        TemplateMarker template,
        byte[] templateBytes,
        CancellationToken cancellationToken)
    {
        // A staging folder that is still there comes from a copy that was interrupted, whatever it
        // holds: the copy starts again from nothing.
        var staging = Path.Combine(PrefixesPath, StagingPrefix + prefixName);
        if (_files.DirectoryExists(staging))
        {
            _log.Write(LogLevel.Information, LogSource, $"Removing the staging folder of an interrupted copy of {shown}.");
            _files.DeleteDirectoryTree(staging);
        }

        // A source that the bundle lacks fails the install before anything is copied.
        CheckSources(template.MaterializedFiles);
        _files.CreateDirectory(staging);
        var copied = new List<PrefixEntry>();
        foreach (var entry in _files.List(_templateFolder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Path == TemplateMarker.FileName)
            {
                continue;
            }

            CopyEntry(entry, Resolve(staging, entry.Path), cancellationToken);
            copied.Add(entry);
        }

        var (materializedCount, materializeTime) = Materialize(template.MaterializedFiles, staging, replaceFiles: false, cancellationToken);

        // The list of what the template put here goes in before the marker, so that a later update
        // removes nothing else. Then the marker, then the folder gets its name in one step: a prefix
        // under its name is always whole.
        _files.WriteAllBytes(
            Path.Combine(staging, TemplateFileList.FileName),
            TemplateFileList.Write(OwnedPaths(copied, template.MaterializedFiles)));
        _files.WriteAllBytes(Path.Combine(staging, TemplateMarker.FileName), templateBytes);
        _files.MoveDirectory(staging, target);
        _log.Write(LogLevel.Information, LogSource, $"Installed {shown} from template version {template.Version}.");
        return new PrefixInstallResult(
            PrefixInstallOutcome.Installed,
            shown,
            template.Version,
            template.Version,
            MaterializedFiles: materializedCount,
            MaterializeTime: materializeTime);
    }

    private PrefixInstallResult Existing(
        string shown,
        string target,
        TemplateMarker template,
        byte[] templateBytes,
        CancellationToken cancellationToken)
    {
        // A staging folder beside a finished prefix is a leftover; it only costs space.
        var staging = Path.Combine(PrefixesPath, StagingPrefix + Path.GetFileName(target));
        _files.DeleteDirectoryTree(staging);

        var installedMarkerPath = Path.Combine(target, TemplateMarker.FileName);
        TemplateMarker? installed = null;
        string? problem = "the prefix has no marker";
        if (_files.FileExists(installedMarkerPath)
            && TemplateMarker.TryParse(_files.ReadAllBytes(installedMarkerPath), out var parsed, out problem))
        {
            installed = parsed;
        }

        if (installed is null)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                $"{shown} was not made by the installer ({problem}); it is left as it is.");
            return new PrefixInstallResult(PrefixInstallOutcome.Unmanaged, shown, template.Version, null);
        }

        if (installed.Version == template.Version)
        {
            return new PrefixInstallResult(PrefixInstallOutcome.AlreadyCurrent, shown, template.Version, installed.Version);
        }

        if (installed.Version > template.Version)
        {
            _log.Write(
                LogLevel.Warning,
                LogSource,
                $"{shown} comes from template version {installed.Version}, newer than the bundled version {template.Version}; it is left as it is.");
            return new PrefixInstallResult(PrefixInstallOutcome.TemplateOlder, shown, template.Version, installed.Version);
        }

        var (materializedCount, materializeTime) = Update(target, template, templateBytes, cancellationToken);
        _log.Write(
            LogLevel.Information,
            LogSource,
            $"Updated {shown} from template version {installed.Version} to {template.Version}.");
        return new PrefixInstallResult(
            PrefixInstallOutcome.Updated,
            shown,
            template.Version,
            template.Version,
            MaterializedFiles: materializedCount,
            MaterializeTime: materializeTime);
    }

    // Replaces what lies under the marker's folders, then rewrites the installed marker. The marker
    // is the last step, so an update that stops earlier still shows the old version and repeats.
    private (int Count, TimeSpan Time) Update(string target, TemplateMarker template, byte[] templateBytes, CancellationToken cancellationToken)
    {
        bool inScope(string path) => template.ReplaceOnUpdate.Any(folder => (path + "/").StartsWith(folder, StringComparison.Ordinal));
        var templateEntries = _files.List(_templateFolder).Where(entry => inScope(entry.Path)).ToList();
        var materialized = template.MaterializedFiles.Where(file => inScope(file.Path)).ToList();
        CheckSources(materialized);
        CheckRegistry(template.RegistryRules);

        foreach (var entry in templateEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = Resolve(target, entry.Path);
            if (IsProfileFile(entry.Path) && _files.FileExists(destination))
            {
                continue;
            }

            if (entry.Kind == PrefixEntryKind.File)
            {
                var temporary = destination + TemporarySuffix;
                _files.CopyFile(Resolve(_templateFolder, entry.Path), temporary, cancellationToken);
                _files.ReplaceFile(temporary, destination);
            }
            else
            {
                CopyEntry(entry, destination, cancellationToken);
            }
        }

        // The materialized files are copied again like the template's own, each through a temporary file.
        var copied = Materialize(materialized, target, replaceFiles: true, cancellationToken);

        UpdateRegistry(target, template.RegistryRules);

        // What the previous template put here and the new one no longer has goes, and so do the
        // temporary files of an interrupted update. Nothing else under those folders is touched: the
        // files that a guest or a runtime component installed there are not on the list. A profile
        // file of the Windows folder stays even when it is on it. A folder goes once it is empty. A
        // prefix with no list (made before the list existed) loses nothing but temporary files.
        var owned = OwnedPaths(templateEntries, materialized);
        var previous = new HashSet<string>(StringComparer.Ordinal);
        var listPath = Path.Combine(target, TemplateFileList.FileName);
        if (_files.FileExists(listPath) && !TemplateFileList.TryParse(_files.ReadAllBytes(listPath), out previous))
        {
            _log.Write(LogLevel.Warning, LogSource, "The prefix's list of template files is not valid; no old file is removed.");
        }

        var present = _files.List(target).Where(entry => inScope(entry.Path)).ToDictionary(entry => entry.Path, StringComparer.Ordinal);
        var dropped = previous
            .Where(path => !owned.Contains(path) && inScope(path.TrimEnd('/')) && present.ContainsKey(path.TrimEnd('/')))
            .ToList();
        var leftovers = present.Values
            .Where(entry => entry.Kind == PrefixEntryKind.File && entry.Path.EndsWith(TemporarySuffix, StringComparison.Ordinal))
            .Select(entry => entry.Path);
        foreach (var path in dropped.Where(path => !path.EndsWith('/') && !IsProfileFile(path)).Concat(leftovers))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A path that the list names as a file but that is a folder now is the guest's.
            if (present.TryGetValue(path, out var entry) && entry.Kind != PrefixEntryKind.Directory)
            {
                _files.DeleteFile(Resolve(target, path));
            }
        }

        foreach (var path in dropped.Where(path => path.EndsWith('/')).OrderByDescending(path => path, StringComparer.Ordinal))
        {
            _files.DeleteDirectoryIfEmpty(Resolve(target, path.TrimEnd('/')));
        }

        // The list moves on: what the previous one held outside the replaced folders stays, and the
        // new template's paths inside them join it.
        var next = previous.Where(path => !inScope(path.TrimEnd('/'))).Concat(owned);
        _files.WriteAllBytes(listPath + TemporarySuffix, TemplateFileList.Write(next));
        _files.ReplaceFile(listPath + TemporarySuffix, listPath);

        var installedMarker = Path.Combine(target, TemplateMarker.FileName);
        _files.WriteAllBytes(installedMarker + TemporarySuffix, templateBytes);
        _files.ReplaceFile(installedMarker + TemporarySuffix, installedMarker);
        return copied;
    }

    // The paths that a template puts into a prefix: its entries (a folder with a trailing slash) and
    // the materialized files with the folders above them.
    private static HashSet<string> OwnedPaths(IEnumerable<PrefixEntry> entries, IEnumerable<MaterializedFile> materialized)
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            owned.Add(entry.Kind == PrefixEntryKind.Directory ? entry.Path + "/" : entry.Path);
        }

        foreach (var file in materialized)
        {
            owned.Add(file.Path);
            for (var slash = file.Path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = file.Path.IndexOf('/', slash + 1))
            {
                owned.Add(file.Path[..(slash + 1)]);
            }
        }

        return owned;
    }

    // The bundle's wine folder, which holds the sources of the materialized files and the template.
    private string WineFolder => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_templateFolder)) ?? _templateFolder;

    private void CheckSources(IReadOnlyList<MaterializedFile> files)
    {
        foreach (var file in files)
        {
            if (!_files.FileExists(Resolve(WineFolder, file.From)))
            {
                throw new BundledTemplateException($"materialize source missing: {file.From}");
            }
        }
    }

    // A rule whose file or key the template lacks is a fault of the bundle, found before anything is
    // copied, like a missing source.
    private void CheckRegistry(IReadOnlyList<RegistryRule> rules)
    {
        foreach (var file in rules.GroupBy(rule => rule.File))
        {
            var registry = ReadRegistry(_templateFolder, file.Key);
            foreach (var rule in file.Where(rule => registry?.HasKey(rule.Key) != true))
            {
                throw new BundledTemplateException($"registry key missing in the template's {rule.File}: {rule.Key}");
            }
        }
    }

    private RegistryAdditions? ReadRegistry(string root, string file)
    {
        var path = Resolve(root, file);
        return _files.FileExists(path) ? RegistryAdditions.TryRead(_files.ReadAllBytes(path)) : null;
    }

    // Adds what the prefix's registry lacks of the template's to the end of its files, through a
    // temporary file. A repeated update adds nothing twice. No session runs in a prefix during its
    // update, so no server holds the registry.
    private void UpdateRegistry(string target, IReadOnlyList<RegistryRule> rules)
    {
        foreach (var file in rules.GroupBy(rule => rule.File))
        {
            if (ReadRegistry(target, file.Key) is not { } installed)
            {
                _log.Write(LogLevel.Warning, LogSource, $"The prefix's {file.Key} is missing or no registry file; the template's additions to it are left out.");
                continue;
            }

            var additions = installed.For(ReadRegistry(_templateFolder, file.Key)!, file);
            if (additions.Length == 0)
            {
                continue;
            }

            var path = Resolve(target, file.Key);
            var before = _files.ReadAllBytes(path);
            byte[] end = before[^1] == (byte)'\n' ? [] : [(byte)'\n'];
            _files.WriteAllBytes(path + TemporarySuffix, [.. before, .. end, .. Encoding.Latin1.GetBytes(additions)]);
            _files.ReplaceFile(path + TemporarySuffix, path);
            _log.Write(LogLevel.Information, LogSource, $"Added {installed.AddedKeys} keys and {installed.AddedValues} values of the template to {file.Key}.");
        }
    }

    // Copies each materialized file from the bundle's wine folder into the prefix at root with the
    // platform's own copy, which clones on APFS where it can (to be confirmed on a device), and logs
    // how long it took. During an update a file goes through a temporary file, as the template's do.
    private (int Count, TimeSpan Time) Materialize(IReadOnlyList<MaterializedFile> files, string root, bool replaceFiles, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            return (0, TimeSpan.Zero);
        }

        // Whether the copies are clones shows in the free space only. In a new prefix clones take next to
        // none of it. In an update each old copy goes as its new one comes, so copies that take space
        // leave it about as it was, and clones give back what the old ones held.
        var free = _freeBytes?.Invoke(root);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = Resolve(root, file.Path);
            _files.CreateDirectory(Path.GetDirectoryName(destination)!);
            var source = Resolve(WineFolder, file.From);
            if (replaceFiles)
            {
                var temporary = destination + TemporarySuffix;
                _files.CloneFile(source, temporary);
                _files.ReplaceFile(temporary, destination);
            }
            else
            {
                _files.CloneFile(source, destination);
            }
        }

        var time = watch.Elapsed;
        var space = free is { } before && _freeBytes?.Invoke(root) is { } after
            ? $" The free space went from {before / Mebibyte} to {after / Mebibyte} MiB."
            : string.Empty;
        _log.Write(
            LogLevel.Information,
            LogSource,
            $"Materialized {files.Count} files from the bundle in {(long)time.TotalMilliseconds} ms{(replaceFiles ? ", in place of the old ones" : string.Empty)}.{space}");
        return (files.Count, time);
    }

    // Creates a folder or a link, or copies a file straight to its place (a first install's
    // staging folder is not visible under the prefix's name, so it needs no temporary file).
    private void CopyEntry(PrefixEntry entry, string destination, CancellationToken cancellationToken)
    {
        switch (entry.Kind)
        {
            case PrefixEntryKind.Directory:
                _files.CreateDirectory(destination);
                break;
            case PrefixEntryKind.Symlink:
                _files.DeleteFile(destination);
                _files.CreateSymbolicLink(destination, entry.LinkTarget!);
                break;
            default:
                _files.CopyFile(Resolve(_templateFolder, entry.Path), destination, cancellationToken);
                break;
        }
    }

    // C-0004 section 4: the mark is set again after files in the folder were replaced. iOS treats
    // it as guidance, so a failure is logged and the run still counts.
    private void MarkPrefixesFolder()
    {
        try
        {
            _marks.SetExcluded(PrefixesPath);
        }
        catch (Exception exception)
        {
            _log.Write(
                LogLevel.Error,
                LogSource,
                $"Marking {StorageLayout.Prefixes.RelativePath} failed with {exception.GetType().Name}.");
        }
    }
}
