// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;
using Paneport.Core.Downloads;

namespace Paneport.Core.Dock;

// One package, checked against its pin and then read as a zip file from the same open file, so that
// the bytes that were checked are the bytes that are unpacked.
internal sealed class ClientPackageReader : IDisposable
{
    private const int BufferSize = 81920;

    // The parts of an entry's external attributes that say what it is: the Unix file type in the
    // upper half, and the DOS attributes of a reparse point and of a folder in the lower.
    private const uint UnixTypeMask = 0xF000;
    private const uint UnixRegular = 0x8000;
    private const uint UnixFolder = 0x4000;
    private const uint DosReparsePoint = 0x400;
    private const uint DosFolder = 0x10;

    // The compression methods that .NET's zip reader can read.
    private const ushort Stored = 0;
    private const ushort Deflate = 8;
    private const ushort Deflate64 = 9;

    // The programs of Valve's client that Paneport never runs (C-0007 section 6).
    private static readonly string[] s_neverUnpacked = ["steam.exe", "steamwebhelper.exe"];

    private readonly IClientFolderFiles _files;
    private readonly ZipArchive _archive;
    private readonly IReadOnlyList<ushort> _methods;
    private readonly string _package;

    private ClientPackageReader(IClientFolderFiles files, ZipArchive archive, IReadOnlyList<ushort> methods, string package)
    {
        _files = files;
        _archive = archive;
        _methods = methods;
        _package = package;
    }

    // Checks the package and opens it. The verifier refuses a file that does not match its pin, and one
    // with more entries than the build may still have is refused before the zip reader lists them.
    internal static ClientPackageReader Open(
        IClientFolderFiles files,
        ClientPackageVerifier verifier,
        string buildId,
        ClientPackagePin pin,
        string path,
        int entryLimit,
        ClientInstallTally? tally,
        CancellationToken cancellationToken)
    {
        switch (files.KindOf(path))
        {
            case ClientFolderKind.File:
                break;
            case ClientFolderKind.Link:
                throw new ClientInstallRefusedException(ClientInstallRefusal.LinkInTheWay);
            default:
                throw new ClientInstallRefusedException(ClientInstallRefusal.PackageMissing);
        }

        var stream = files.OpenRead(path);
        try
        {
            if (stream.Length != pin.Size)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.PackageMismatch);
            }

            var (size, hash) = HashOf(stream, tally, cancellationToken);
            if (verifier.Check(buildId, pin.File, size, hash) is not null)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.PackageMismatch);
            }

            if (ClientZipDirectory.ReadMethods(stream, entryLimit) is not { } methods)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
            }

            stream.Position = 0;
            var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

            // The zip reader reads the directory with the first look at the entries.
            if (archive.Entries.Count != methods.Count)
            {
                throw new InvalidDataException("The zip file's directory was not read whole.");
            }

            return new ClientPackageReader(files, archive, methods, pin.File);
        }
        catch (InvalidDataException)
        {
            stream.Dispose();
            throw new ClientInstallRefusedException(
                ClientInstallRefusal.PackageUnreadable, [$"- no zip file that can be read: {pin.File}"]);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    // Reads a stream to its end.
    internal static (long Size, string Sha256) HashOf(Stream stream, ClientInstallTally? tally, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            var size = 0L;
            int read;
            while ((read = stream.Read(buffer, 0, BufferSize)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                hasher.AppendData(buffer, 0, read);
                size += read;
                tally?.Add(read);
            }

            return (size, Convert.ToHexStringLower(hasher.GetHashAndReset()));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // Checks every entry of the package before any is unpacked, and gives those to unpack and those that
    // refuse the build. It goes on after the first of the latter, so that one run names all of them.
    internal Plan ReadPlan(ClientPathClaims claims, ClientPackageNames names, int entriesSoFar, long bytesSoFar)
    {
        var entries = _archive.Entries;
        if (entriesSoFar + entries.Count > ClientInstaller.MaxEntries)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
        }

        var planned = new List<PlannedEntry>();
        var problems = new List<ClientEntryProblem>();
        var leftOut = 0;
        var bytes = bytesSoFar;
        names.Entries += entries.Count;
        foreach (var (entry, method) in entries.Zip(_methods))
        {
            var isFolder = IsFolder(entry);
            names.WithBackslash += entry.FullName.Contains('\\', StringComparison.Ordinal) ? 1 : 0;
            if (Check(entry, method, isFolder, out var path) is { } refusal)
            {
                refuse(entry, refusal);
                continue;
            }

            var claim = claims.TryClaim(path, isFolder ? null : new ClientFileContent(entry.Length, entry.Crc32), out var used);
            if (claim == ClientPathClaim.Clash)
            {
                refuse(entry, ClientInstallRefusal.NameClash);
                continue;
            }

            names.Respelled += used != path ? 1 : 0;
            if (claim == ClientPathClaim.Again && !isFolder)
            {
                names.Repeated++;
                continue;
            }

            if (ClientFolderView.IsOwnPath(used)
                || (!isFolder && s_neverUnpacked.Contains(used[(used.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase)))
            {
                leftOut++;
                continue;
            }

            if (entry.Length < 0 || entry.Length > ClientInstaller.MaxUnpackedBytes - bytes)
            {
                refuse(entry, ClientInstallRefusal.TooLarge);
                continue;
            }

            bytes += entry.Length;
            planned.Add(new PlannedEntry(entry, used, isFolder));
        }

        return new Plan(planned, problems, entries.Count, bytes, leftOut);

        void refuse(ZipArchiveEntry entry, ClientInstallRefusal refusal) =>
            problems.Add(new ClientEntryProblem(refusal, _package, entry.FullName));
    }

    // The entry of a file that an earlier plan of this package gave, or null. The plan has '/' between
    // names, and the spelling in which a folder came first.
    internal ZipArchiveEntry? Find(string path) => _archive.Entries.FirstOrDefault(entry =>
        !IsFolder(entry)
        && InstallPath.TryParse(NameOf(entry), out var name)
        && string.Equals(name, path, StringComparison.OrdinalIgnoreCase));

    // Unpacks one entry to a new file, and gives its SHA-256 and whether it starts as a program does.
    internal (string Sha256, bool IsProgram) Unpack(ZipArchiveEntry entry, string destination, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var checksum = new Crc32();
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            using var input = entry.Open();
            using var output = _files.CreateFile(destination);
            var size = 0L;
            var start = (Span<byte>)stackalloc byte[ClientProgram.StartLength];
            int read;
            while ((read = input.Read(buffer, 0, BufferSize)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                size += read;
                if (size > entry.Length)
                {
                    throw Damaged(entry);
                }

                // The zip reader may give any number of bytes at a time.
                for (var i = 0; i < read && size - read + i < start.Length; i++)
                {
                    start[(int)(size - read) + i] = buffer[i];
                }

                hasher.AppendData(buffer, 0, read);
                checksum.Append(buffer.AsSpan(0, read));
                output.Write(buffer, 0, read);
            }

            if (size != entry.Length || checksum.Value != entry.Crc32)
            {
                throw Damaged(entry);
            }

            output.Flush();
            return (Convert.ToHexStringLower(hasher.GetHashAndReset()), ClientProgram.IsStart(start));
        }
        catch (InvalidDataException)
        {
            throw Damaged(entry);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public void Dispose() => _archive.Dispose();

    private ClientInstallRefusedException Damaged(ZipArchiveEntry entry) => new(
        ClientInstallRefusal.DamagedEntry,
        ClientInstallTexts.DescribeEntries([new ClientEntryProblem(ClientInstallRefusal.DamagedEntry, _package, entry.FullName)]));

    // A folder's name ends in a separator. Some zip writers leave it away and say it by the attribute.
    private static bool IsFolder(ZipArchiveEntry entry) =>
        entry.FullName is [.., '/' or '\\'] || ((uint)entry.ExternalAttributes & DosFolder) != 0;

    private static string NameOf(ZipArchiveEntry entry) =>
        entry.FullName is [.., '/' or '\\'] ? entry.FullName[..^1] : entry.FullName;

    // What is wrong with an entry alone, or null, and its path with '/' between names. The zip format asks
    // for '/' as well, but some zip writers on Windows put a backslash there, and Windows reads it as
    // it is meant. No name on Windows can hold one, so it separates names here too, and the path rules
    // check every name between two separators alike.
    private static ClientInstallRefusal? Check(ZipArchiveEntry entry, ushort method, bool isFolder, out string path)
    {
        if (!InstallPath.TryParse(NameOf(entry), out path)
            || string.Equals(path, ClientMarker.FileName, StringComparison.OrdinalIgnoreCase))
        {
            return ClientInstallRefusal.UnsafeName;
        }

        // An encrypted entry cannot be read, and nothing of Valve's needs one. Nor can one that is packed
        // in a way that the zip reader does not know.
        if (entry.IsEncrypted || method is not (Stored or Deflate or Deflate64))
        {
            return ClientInstallRefusal.PackageUnreadable;
        }

        // Only a regular file and a folder may be unpacked. A zip file made on a system without Unix
        // file types states none.
        var attributes = (uint)entry.ExternalAttributes;
        var type = (attributes >> 16) & UnixTypeMask;
        var expected = isFolder ? UnixFolder : UnixRegular;
        if ((type != 0 && type != expected) || (attributes & DosReparsePoint) != 0)
        {
            return ClientInstallRefusal.SpecialFile;
        }

        if (isFolder && entry.Length != 0)
        {
            return ClientInstallRefusal.DamagedEntry;
        }

        return path.Count(character => character == '/') >= ClientInstaller.MaxDepth ? ClientInstallRefusal.TooLarge : null;
    }

    // One entry to unpack, with its checked path.
    internal sealed record PlannedEntry(ZipArchiveEntry Entry, string Path, bool IsFolder);

    // What a package gives: the entries to unpack, those that refuse the build, how many entries it has in
    // all, the bytes of the build up to its end, and how many entries are left out.
    internal sealed record Plan(
        IReadOnlyList<PlannedEntry> Entries, IReadOnlyList<ClientEntryProblem> Problems, int EntryCount, long BytesSoFar, int LeftOut);
}
