// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.About;

/// <summary>
/// Reads the notices from a folder, the bundle's <c>licenses</c> folder on the device. A path that
/// is rooted or leads outside the folder reads as a missing file, so that an index cannot point the
/// screen at another file of the bundle.
/// </summary>
public sealed class FolderNoticeSource : INoticeSource
{
    /// <summary>The longest file that the source reads, 16 MiB; a longer one reads as missing.</summary>
    public const long MaxLength = 16L * 1024 * 1024;

    private readonly string _root;

    /// <summary>Creates the source.</summary>
    /// <param name="folder">The folder that holds <c>index.json</c>.</param>
    public FolderNoticeSource(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
    }

    /// <inheritdoc/>
    public async Task<string?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (!NoticeIndex.IsRelativePath(path))
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine(_root, path));
        var file = new FileInfo(full);
        if (!full.StartsWith(_root, StringComparison.Ordinal) || !file.Exists || file.Length > MaxLength)
        {
            return null;
        }

        try
        {
            return await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
