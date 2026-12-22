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
    // upper half, and the DOS attribute of a reparse point in the lower.
    private const uint UnixTypeMask = 0xF000;
    private const uint UnixRegular = 0x8000;
    private const uint UnixFolder = 0x4000;
    private const uint DosReparsePoint = 0x400;

    // The programs of Valve's client that Paneport never runs (C-0007 section 6).
    private static readonly string[] s_neverUnpacked = ["steam.exe", "steamwebhelper.exe"];

    private readonly IClientFolderFiles _files;
    private readonly ZipArchive _archive;

    private ClientPackageReader(IClientFolderFiles files, ZipArchive archive)
    {
        _files = files;
        _archive = archive;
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

            if (ClientZipDirectory.CountEntries(stream, entryLimit) > entryLimit)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
            }

            stream.Position = 0;
            return new ClientPackageReader(files, new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false));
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

    // Checks every entry of the package before any is unpacked, and gives those to unpack.
    internal Plan ReadPlan(ClientPathClaims claims, int entriesSoFar, long bytesSoFar)
    {
        var entries = _archive.Entries;
        if (entriesSoFar + entries.Count > ClientInstaller.MaxEntries)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
        }

        var planned = new List<PlannedEntry>();
        var leftOut = 0;
        var bytes = bytesSoFar;
        foreach (var entry in entries)
        {
            var isFolder = entry.FullName.EndsWith('/');
            var name = isFolder ? entry.FullName[..^1] : entry.FullName;

            // The path rules take a backslash as a separator, but a zip file's separator is '/', and
            // what a backslash means there depends on the system that reads it.
            if (name.Contains('\\', StringComparison.Ordinal)
                || !InstallPath.TryParse(name, out var path)
                || string.Equals(path, ClientMarker.FileName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.UnsafeName);
            }

            CheckType(entry, isFolder);
            if (path.Count(character => character == '/') >= ClientInstaller.MaxDepth)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
            }

            if (!claims.TryClaim(path, isFolder))
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.NameClash);
            }

            if (ClientFolderView.IsOwnPath(path)
                || (!isFolder && s_neverUnpacked.Contains(path[(path.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase)))
            {
                leftOut++;
                continue;
            }

            if (entry.Length < 0 || entry.Length > ClientInstaller.MaxUnpackedBytes - bytes)
            {
                throw new ClientInstallRefusedException(ClientInstallRefusal.TooLarge);
            }

            bytes += entry.Length;
            planned.Add(new PlannedEntry(entry, path, isFolder));
        }

        return new Plan(planned, entries.Count, bytes, leftOut);
    }

    // The entry of a file that an earlier plan of this package gave, or null.
    internal ZipArchiveEntry? Find(string path) => _archive.GetEntry(path);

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
                    throw new ClientInstallRefusedException(ClientInstallRefusal.DamagedEntry);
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
                throw new ClientInstallRefusedException(ClientInstallRefusal.DamagedEntry);
            }

            output.Flush();
            return (Convert.ToHexStringLower(hasher.GetHashAndReset()), ClientProgram.IsStart(start));
        }
        catch (InvalidDataException)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.DamagedEntry);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public void Dispose() => _archive.Dispose();

    // Only a regular file and a folder may be unpacked. A zip file made on a system without Unix file
    // types states none. An encrypted entry cannot be read, and nothing of Valve's needs one.
    private static void CheckType(ZipArchiveEntry entry, bool isFolder)
    {
        if (entry.IsEncrypted)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.PackageUnreadable);
        }

        var attributes = (uint)entry.ExternalAttributes;
        var type = (attributes >> 16) & UnixTypeMask;
        var expected = isFolder ? UnixFolder : UnixRegular;
        if ((type != 0 && type != expected) || (attributes & DosReparsePoint) != 0)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.SpecialFile);
        }

        if (isFolder && entry.Length != 0)
        {
            throw new ClientInstallRefusedException(ClientInstallRefusal.DamagedEntry);
        }
    }

    // One entry to unpack, with its checked path.
    internal sealed record PlannedEntry(ZipArchiveEntry Entry, string Path, bool IsFolder);

    // What a package gives: the entries to unpack, how many entries it has in all, the bytes of the
    // build up to its end, and how many entries are left out.
    internal sealed record Plan(IReadOnlyList<PlannedEntry> Entries, int EntryCount, long BytesSoFar, int LeftOut);
}
