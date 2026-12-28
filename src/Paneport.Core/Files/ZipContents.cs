// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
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
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false, new NameEncoding(NamesOf(programLanguage)));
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

    // Writes a file's data. The reader cuts an entry at the size that it states without a word, so the
    // checksum says whether the data is what the archive states. look hears before each part how much is
    // written, and ends it by throwing.
    internal static long Extract(ZipArchiveEntry entry, Stream output, Action<long> look)
    {
        var buffer = new byte[128 * 1024];
        var written = 0L;
        var checksum = new Crc32();
        look(written);
        try
        {
            using var input = entry.Open();
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                look(written);
                written += read;
                if (written > entry.Length)
                {
                    break;
                }

                checksum.Append(buffer.AsSpan(0, read));
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException)
        {
            throw new FileRefusedException(FileProblem.ArchiveDamaged);
        }

        return written == entry.Length && checksum.Value == entry.Crc32
            ? written
            : throw new FileRefusedException(FileProblem.ArchiveDamaged);
    }

    // How the names that are not UTF-8 are read. No archive says in which code page they were written. The
    // language of the user's programs tells one, or else that of the phone: the programs' is English until the
    // user chooses another, and that says nothing about where an archive comes from.
    private static Encoding NamesOf(string? programLanguage) => CodePagesEncodingProvider.Instance.GetEncoding(
        CodePageOf(programLanguage) ?? CodePageOf(CultureInfo.CurrentUICulture.Name) ?? 437)!;

    // The code page of Windows for a language that needs one of its own, else null.
    private static int? CodePageOf(string? language) => language?.Split('-') switch
    {
        ["zh", .. var rest] => rest.Any(part => part is "Hant" or "TW" or "HK" or "MO") ? 950 : 936,
        ["ja", ..] => 932,
        ["ko", ..] => 949,
        _ => null,
    };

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
