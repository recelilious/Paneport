// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// The disk. It asks for names and attributes without opening a file, so a file that a program holds open
// without sharing it is listed too.
internal sealed class PhysicalPrefixFolderReader : IPrefixFolderReader
{
    private static readonly EnumerationOptions s_everything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        MatchType = MatchType.Simple,
        RecurseSubdirectories = false,
    };

    public IEnumerable<string> NamesIn(string folder) =>
        Directory.EnumerateFileSystemEntries(folder, "*", s_everything).Select(path => Path.GetFileName(path));

    public byte[] ContentOf(string path) => File.ReadAllBytes(path);

    public PrefixEntryFacts? Read(string path)
    {
        // One read of the disk: the object keeps what it read first. An entry that is gone has every
        // attribute set, which would look like a link.
        var info = new FileInfo(path);
        var attributes = info.Attributes;
        if ((int)attributes == -1)
        {
            return null;
        }

        var isLink = attributes.HasFlag(FileAttributes.ReparsePoint);
        var isFolder = !isLink && attributes.HasFlag(FileAttributes.Directory);
        var size = isLink || isFolder ? 0 : info.Length;
        return new PrefixEntryFacts(isFolder, isLink, size, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));
    }
}
