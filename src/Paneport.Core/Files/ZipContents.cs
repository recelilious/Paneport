// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Downloads;

namespace Paneport.Core.Files;

// An entry of an archive that passed the checks: the names of its path, and the entry that holds a
// file's data.
internal sealed record ZipItem(string[] Parts, ZipArchiveEntry? File);

// A zip archive whose entries are all checked before anything of it is written.
internal sealed class ZipContents : IDisposable
{
    internal const int MaxEntries = 200_000;

    private const int LinkType = 0xA000;
    private const int TypeMask = 0xF000;

    private readonly ZipArchive _archive;

    private ZipContents(ZipArchive archive, List<ZipItem> items)
    {
        _archive = archive;
        Items = items;
    }

    internal List<ZipItem> Items { get; }

    // The one folder that every entry lies below, or null.
    internal string? TopFolder =>
        Items.Count > 0 && Items.All(item => item.Parts[0] == Items[0].Parts[0] && (item.File is null || item.Parts.Length > 1))
            ? Items[0].Parts[0]
            : null;

    internal long Bytes => Items.Sum(item => item.File?.Length ?? 0);

    internal int Files => Items.Count(item => item.File is not null);

    public void Dispose() => _archive.Dispose();

    internal static ZipContents Open(string path, string? programLanguage)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        ZipArchive? archive = null;
        try
        {
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false, new NameEncoding(CodePageOf(programLanguage)));
            return new ZipContents(archive, Check(archive));
        }
        catch (Exception exception)
        {
            archive?.Dispose();
            stream.Dispose();
            if (exception is InvalidDataException)
            {
                throw new FileRefusedException(FileProblem.NotArchive);
            }

            throw;
        }
    }

    // Writes a file's data to a new file. The reader cuts an entry at the size that it states without a
    // word, so the checksum says whether the data is what the archive states.
    internal static long Extract(ZipArchiveEntry entry, string destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        var written = 0L;
        var checksum = new Crc32();
        try
        {
            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                written += read;
                if (written > entry.Length)
                {
                    break;
                }

                checksum.Append(buffer.AsSpan(0, read));
                output.Write(buffer, 0, read);
            }

            output.Flush(flushToDisk: true);
        }
        catch (InvalidDataException)
        {
            throw new FileRefusedException(FileProblem.ArchiveDamaged);
        }

        return written == entry.Length && checksum.Value == entry.Crc32
            ? written
            : throw new FileRefusedException(FileProblem.ArchiveDamaged);
    }

    // The code page of the names that are not UTF-8, by the language of the user's programs.
    private static Encoding CodePageOf(string? programLanguage) => CodePagesEncodingProvider.Instance.GetEncoding(
        programLanguage switch
        {
            "zh-CN" => 936,
            "zh-TW" => 950,
            "ja-JP" => 932,
            "ko-KR" => 949,
            _ => 437,
        })!;

    private static List<ZipItem> Check(ZipArchive archive)
    {
        if (archive.Entries.Count > MaxEntries)
        {
            throw new FileRefusedException(FileProblem.ArchiveTooMany);
        }

        var items = new List<ZipItem>();

        // Every file and folder of the result by the key of its path: its name as written, and whether
        // it is a folder.
        var seen = new Dictionary<string, (string Path, bool IsFolder)>(StringComparer.Ordinal);
        var bytes = 0L;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            var isFolder = name.EndsWith('/') || name.EndsWith('\\');
            var parts = PartsOf(isFolder ? name[..^1] : name);
            if (((entry.ExternalAttributes >> 16) & TypeMask) == LinkType)
            {
                throw new FileRefusedException(FileProblem.ArchiveLink);
            }

            if (!isFolder)
            {
                if (entry.IsEncrypted)
                {
                    throw new FileRefusedException(FileProblem.ArchivePassword);
                }

                CheckReadable(entry);
                bytes = entry.Length >= 0 && entry.Length <= long.MaxValue - bytes - FileManager.SpaceMargin
                    ? bytes + entry.Length
                    : throw new FileRefusedException(FileProblem.NoSpace);
            }

            var key = string.Empty;
            for (var i = 0; i < parts.Length; i++)
            {
                var path = string.Join('/', parts, 0, i + 1);
                var folder = isFolder || i < parts.Length - 1;
                key += "/" + PlaceRules.Key(parts[i]);
                if (!seen.TryGetValue(key, out var other))
                {
                    seen.Add(key, (path, folder));
                }
                else if (other.Path != path || (!other.IsFolder && !folder))
                {
                    throw new FileRefusedException(FileProblem.SameNames);
                }
                else if (other.IsFolder != folder)
                {
                    throw new FileRefusedException(FileProblem.FileAndFolder);
                }
            }

            items.Add(new ZipItem(parts, isFolder ? null : entry));
        }

        return items;
    }

    // The names of an entry's path, each one a name of Windows.
    private static string[] PartsOf(string name)
    {
        if (InstallPath.TryParse(name, out var path))
        {
            return path.Split('/');
        }

        var parts = name.Split('/', '\\');
        var leaves = parts[0].Length == 0 || (parts[0].Length >= 2 && parts[0][1] == ':') || parts.Contains("..");
        throw new FileRefusedException(leaves ? FileProblem.ArchivePath : FileProblem.BadName);
    }

    // Opening an entry reads its header and nothing else, and fails on a method that cannot be read.
    private static void CheckReadable(ZipArchiveEntry entry)
    {
        try
        {
            using var data = entry.Open();
        }
        catch (InvalidDataException)
        {
            throw new FileRefusedException(FileProblem.ArchiveMethod);
        }
    }

    // The encoding of the names that are not marked as UTF-8: they are read as UTF-8 when their bytes
    // are valid UTF-8, else in the code page. Old Chinese archives from Windows are the reason.
    private sealed class NameEncoding(Encoding fallback) : Encoding
    {
        private static readonly UTF8Encoding s_utf8 = new(false, throwOnInvalidBytes: true);

        public override int GetCharCount(byte[] bytes, int index, int count) => Decode(bytes, index, count).Length;

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            var text = Decode(bytes, byteIndex, byteCount);
            text.CopyTo(0, chars, charIndex, text.Length);
            return text.Length;
        }

        public override int GetByteCount(char[] chars, int index, int count) => s_utf8.GetByteCount(chars, index, count);

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) =>
            s_utf8.GetBytes(chars, charIndex, charCount, bytes, byteIndex);

        public override int GetMaxByteCount(int charCount) => s_utf8.GetMaxByteCount(charCount);

        public override int GetMaxCharCount(int byteCount) => byteCount + 1;

        private string Decode(byte[] bytes, int index, int count)
        {
            try
            {
                return s_utf8.GetString(bytes, index, count);
            }
            catch (DecoderFallbackException)
            {
                return fallback.GetString(bytes, index, count);
            }
        }
    }
}
