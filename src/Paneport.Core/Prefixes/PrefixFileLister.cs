// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.Core.Prefixes;

/// <summary>
/// Lists the files of a prefix by place, name, size and time, also while a Windows session runs in it
/// (<c>docs/design/dock-host.md</c> section 1.8). It opens no file. A link is listed as a link and never
/// followed, and so is an entry whose name ends in <c>?</c>, the form in which Wine keeps a link that a
/// Windows program made.
/// </summary>
/// <remarks>
/// A file or a folder that is locked or goes away during the walk is counted, and the walk goes on.
/// Folders themselves are not listed. The walk goes level by level, so that a limit that is reached
/// cuts the deepest entries first.
/// </remarks>
public sealed class PrefixFileLister
{
    /// <summary>How many entries, folders included, a walk looks at before it stops.</summary>
    public const int MaxEntries = 50_000;

    private readonly IPrefixFolderReader _reader;
    private readonly TimeProvider _time;
    private readonly int _maxEntries;

    /// <summary>Creates the lister.</summary>
    /// <param name="time">The clock that dates a list.</param>
    public PrefixFileLister(TimeProvider time)
        : this(new PhysicalPrefixFolderReader(), time, MaxEntries)
    {
    }

    internal PrefixFileLister(IPrefixFolderReader reader, TimeProvider time, int maxEntries)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(time);
        _reader = reader;
        _time = time;
        _maxEntries = maxEntries;
    }

    /// <summary>Lists a prefix's files on a worker thread.</summary>
    /// <param name="prefixFolder">The prefix's folder.</param>
    /// <param name="cancellationToken">Stops the walk between two entries.</param>
    /// <returns>The list. A folder that is not there, is a link or cannot be read gives an empty one that says so.</returns>
    public Task<PrefixFileList> ListAsync(string prefixFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        return Task.Run(() => List(prefixFolder, cancellationToken), cancellationToken);
    }

    // The walk on the caller's thread.
    internal PrefixFileList List(string root, CancellationToken cancellationToken)
    {
        var takenAt = _time.GetUtcNow();
        List<PrefixFile> files = [];
        List<string> folders = [];
        var unreadable = 0;
        int? limit = null;
        var state = StateOf(root);
        if (state != PrefixFolderState.Listed)
        {
            return new PrefixFileList(takenAt, state, files, folders, 0, null);
        }

        // A folder that changes while it is read can give a name twice.
        HashSet<string> paths = new(StringComparer.Ordinal);
        var seen = 0;
        Queue<string> waiting = new([string.Empty]);
        while (limit is null && waiting.TryDequeue(out var parent))
        {
            try
            {
                foreach (var name in _reader.NamesIn(Path.Combine(root, parent)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = parent + name;
                    if (!paths.Add(path))
                    {
                        continue;
                    }

                    if (seen == _maxEntries)
                    {
                        limit = _maxEntries;
                        break;
                    }

                    seen++;
                    if (TryRead(Path.Combine(root, path)) is not { } facts)
                    {
                        unreadable++;
                    }
                    else if (facts.IsLink || name.EndsWith(ClientFolderEntry.WineLinkSuffix))
                    {
                        files.Add(new PrefixFile(path, true, 0, facts.LastWrite));
                    }
                    else if (facts.IsFolder)
                    {
                        folders.Add(path);
                        waiting.Enqueue(path + "/");
                    }
                    else
                    {
                        files.Add(new PrefixFile(path, false, facts.Size, facts.LastWrite));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The folder is locked, or it went away after its parent was read.
                if (seen == 0)
                {
                    return new PrefixFileList(takenAt, PrefixFolderState.Unreadable, files, folders, 0, null);
                }

                unreadable++;
            }
        }

        files.Sort(static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        return new PrefixFileList(takenAt, PrefixFolderState.Listed, files, folders, unreadable, limit);
    }

    private PrefixFolderState StateOf(string root)
    {
        try
        {
            return _reader.Read(root) switch
            {
                null => PrefixFolderState.Missing,
                { IsFolder: true } => PrefixFolderState.Listed,
                _ => PrefixFolderState.NotAFolder,
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return PrefixFolderState.Unreadable;
        }
    }

    // Null for an entry that is gone or cannot be read.
    private PrefixEntryFacts? TryRead(string path)
    {
        try
        {
            return _reader.Read(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
