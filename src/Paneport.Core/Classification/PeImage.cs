// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Text;

namespace Paneport.Core.Classification;

/// <summary>The machine of a program file's COFF header.</summary>
public enum PeMachine
{
    /// <summary>A machine that Paneport does not run, such as ARM64.</summary>
    Other,

    /// <summary>32-bit x86 (<c>IMAGE_FILE_MACHINE_I386</c>).</summary>
    I386,

    /// <summary>64-bit x86 (<c>IMAGE_FILE_MACHINE_AMD64</c>).</summary>
    Amd64,
}

/// <summary>One section of a program file, as its section header describes it.</summary>
/// <param name="Name">The name of up to eight characters, without its trailing NUL bytes.</param>
/// <param name="VirtualAddress">The address of the section relative to the image base.</param>
/// <param name="VirtualSize">The size of the section in memory.</param>
/// <param name="RawPointer">The offset of the section's data in the file.</param>
/// <param name="RawSize">The size of the section's data in the file.</param>
/// <param name="Characteristics">The flags of the section.</param>
public sealed record PeSection(
    string Name, uint VirtualAddress, uint VirtualSize, uint RawPointer, uint RawSize, uint Characteristics)
{
    /// <summary>The flag of a section that holds executable code or memory.</summary>
    public const uint MemoryExecute = 0x20000000;

    /// <summary>The flag of a section that can be written.</summary>
    public const uint MemoryWrite = 0x80000000;

    /// <summary>Gets whether the section can be executed.</summary>
    public bool IsExecutable => (Characteristics & MemoryExecute) != 0;

    /// <summary>Gets whether the section can be written.</summary>
    public bool IsWritable => (Characteristics & MemoryWrite) != 0;

    // Whether an address lies inside the section. A section whose virtual size is 0 takes its raw
    // size, as the loader does.
    internal bool Contains(uint address)
    {
        var size = VirtualSize == 0 ? RawSize : VirtualSize;
        return address >= VirtualAddress && address - VirtualAddress < size;
    }
}

/// <summary>
/// What the classifier reads from one program file: the headers, the sections and the names of the
/// libraries that its normal and delay-load import tables name. Written from Microsoft's public
/// description of the PE format (docs/design/pe-classifier.md section 6), with our own reading code.
/// The reader only reads.
/// </summary>
public sealed class PeImage
{
    private PeImage(
        PeMachine machine,
        bool isDll,
        uint entryPoint,
        IReadOnlyList<PeSection> sections,
        IReadOnlyList<string> imports,
        bool importsReadable,
        bool sectionsTruncated)
    {
        Machine = machine;
        IsDll = isDll;
        EntryPoint = entryPoint;
        Sections = sections;
        Imports = imports;
        ImportsReadable = importsReadable;
        SectionsTruncated = sectionsTruncated;
    }

    /// <summary>Gets the machine of the file.</summary>
    public PeMachine Machine { get; }

    /// <summary>Gets whether the file is a dynamic-link library.</summary>
    public bool IsDll { get; }

    /// <summary>Gets the address of the entry point relative to the image base; 0 when it has none.</summary>
    public uint EntryPoint { get; }

    /// <summary>Gets the sections in the order of the section table.</summary>
    public IReadOnlyList<PeSection> Sections { get; }

    /// <summary>
    /// Gets the names of the libraries that the import table and the delay-load import table name, as
    /// the file writes them.
    /// </summary>
    public IReadOnlyList<string> Imports { get; }

    /// <summary>
    /// Gets whether both import tables could be read to their end. When false, <see cref="Imports"/>
    /// holds what could be read and the file may import more.
    /// </summary>
    public bool ImportsReadable { get; }

    /// <summary>Gets whether a section's data reaches past the end of the file.</summary>
    public bool SectionsTruncated { get; }

    /// <summary>Finds the section that holds an address.</summary>
    /// <param name="address">The address relative to the image base.</param>
    /// <returns>The index of the section, or -1 when none holds it.</returns>
    public int SectionIndexOf(uint address)
    {
        for (var index = 0; index < Sections.Count; index++)
        {
            if (Sections[index].Contains(address))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Reads a program file's headers and import tables.</summary>
    /// <param name="stream">The file, seekable and readable. It is not closed.</param>
    /// <returns>The image, or null when the file is not a PE image or its headers are malformed.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    public static PeImage? Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek || !stream.CanRead)
        {
            throw new ArgumentException("The stream must be seekable and readable.", nameof(stream));
        }

        var reader = new Reader(stream);
        return reader.Read();
    }

    // The limits that keep a malformed or hostile file from costing much time or memory.
    private const int MaxSections = 96;
    private const int MaxImportDescriptors = 4096;
    private const int MaxNameBytes = 260;
    private const int DosHeaderSize = 64;
    private const int CoffHeaderSize = 20;
    private const int SectionHeaderSize = 40;
    private const int ImportDescriptorSize = 20;
    private const int DelayDescriptorSize = 32;
    private const ushort Magic32 = 0x10B;
    private const ushort Magic64 = 0x20B;
    private const int ImportDirectory = 1;
    private const int DelayImportDirectory = 13;

    private sealed class Reader(Stream stream)
    {
        private readonly long _length = stream.Length;
        private readonly List<PeSection> _sections = [];
        private ulong _imageBase;
        private uint _headersSize;

        public PeImage? Read()
        {
            if (!TryRead(0, DosHeaderSize, out var dos) || dos[0] != 'M' || dos[1] != 'Z')
            {
                return null;
            }

            long signature = BinaryPrimitives.ReadUInt32LittleEndian(dos.AsSpan(0x3C));
            if (!TryRead(signature, 4 + CoffHeaderSize, out var coff)
                || coff[0] != 'P' || coff[1] != 'E' || coff[2] != 0 || coff[3] != 0)
            {
                return null;
            }

            var machine = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(4)) switch
            {
                0x014C => PeMachine.I386,
                0x8664 => PeMachine.Amd64,
                _ => PeMachine.Other,
            };
            var sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(6));
            var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(20));
            var characteristics = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(22));
            var optionalOffset = signature + 4 + CoffHeaderSize;
            if (sectionCount > MaxSections || !TryRead(optionalOffset, optionalSize, out var optional) || optional.Length < 2)
            {
                return null;
            }

            var magic = BinaryPrimitives.ReadUInt16LittleEndian(optional);
            if (magic is not (Magic32 or Magic64))
            {
                return null;
            }

            var wide = magic == Magic64;
            var directoriesAt = wide ? 112 : 96;
            if (optional.Length < directoriesAt)
            {
                return null;
            }

            var entryPoint = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(16));
            _imageBase = wide
                ? BinaryPrimitives.ReadUInt64LittleEndian(optional.AsSpan(24))
                : BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(28));
            _headersSize = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(60));
            var directoryCount = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(directoriesAt - 4));
            directoryCount = Math.Min(directoryCount, (uint)((optional.Length - directoriesAt) / 8));

            if (!ReadSections(optionalOffset + optionalSize, sectionCount, out var truncated))
            {
                return null;
            }

            var imports = new List<string>();
            var readable = true;
            if (TryDirectory(optional, directoriesAt, directoryCount, ImportDirectory, out var importAt))
            {
                readable &= ReadImports(importAt, imports);
            }

            if (TryDirectory(optional, directoriesAt, directoryCount, DelayImportDirectory, out var delayAt))
            {
                readable &= ReadDelayImports(delayAt, imports);
            }

            return new PeImage(machine, (characteristics & 0x2000) != 0, entryPoint, _sections, imports, readable, truncated);
        }

        private static bool TryDirectory(byte[] optional, int directoriesAt, uint count, int index, out uint address)
        {
            address = 0;
            if (index >= count)
            {
                return false;
            }

            address = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(directoriesAt + (index * 8)));
            return address != 0;
        }

        private bool ReadSections(long offset, int count, out bool truncated)
        {
            truncated = false;
            if (!TryRead(offset, count * SectionHeaderSize, out var table))
            {
                return false;
            }

            for (var index = 0; index < count; index++)
            {
                var header = table.AsSpan(index * SectionHeaderSize, SectionHeaderSize);
                var nameLength = header[..8].IndexOf((byte)0);
                var name = Encoding.Latin1.GetString(header[..(nameLength < 0 ? 8 : nameLength)]);
                var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
                var rawPointer = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
                truncated |= rawSize != 0 && (long)rawPointer + rawSize > _length;
                _sections.Add(new PeSection(
                    name,
                    BinaryPrimitives.ReadUInt32LittleEndian(header[12..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(header[8..]),
                    rawPointer,
                    rawSize,
                    BinaryPrimitives.ReadUInt32LittleEndian(header[36..])));
            }

            return true;
        }

        private bool ReadImports(uint address, List<string> imports)
        {
            for (var index = 0; index < MaxImportDescriptors; index++)
            {
                if (!TryReadAddress(address + (uint)(index * ImportDescriptorSize), ImportDescriptorSize, out var descriptor))
                {
                    return false;
                }

                var nameAddress = BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(12));
                if (nameAddress == 0 && descriptor.AsSpan().IndexOfAnyExcept((byte)0) < 0)
                {
                    return true;
                }

                if (!TryReadName(nameAddress, out var name))
                {
                    return false;
                }

                imports.Add(name);
            }

            return false;
        }

        private bool ReadDelayImports(uint address, List<string> imports)
        {
            for (var index = 0; index < MaxImportDescriptors; index++)
            {
                if (!TryReadAddress(address + (uint)(index * DelayDescriptorSize), DelayDescriptorSize, out var descriptor))
                {
                    return false;
                }

                if (descriptor.AsSpan().IndexOfAnyExcept((byte)0) < 0)
                {
                    return true;
                }

                var attributes = BinaryPrimitives.ReadUInt32LittleEndian(descriptor);
                var nameAddress = BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(4));

                // Bit 0 says that the fields are addresses relative to the image base. Older linkers
                // wrote virtual addresses instead.
                if ((attributes & 1) == 0)
                {
                    if (nameAddress < _imageBase || nameAddress - _imageBase > uint.MaxValue)
                    {
                        return false;
                    }

                    nameAddress = (uint)(nameAddress - _imageBase);
                }

                if (!TryReadName(nameAddress, out var name))
                {
                    return false;
                }

                imports.Add(name);
            }

            return false;
        }

        // A library's name: NUL-terminated bytes inside the image, none of them a control character.
        private bool TryReadName(uint address, out string name)
        {
            name = string.Empty;
            if (!TryOffsetOf(address, out var offset, out var available))
            {
                return false;
            }

            var length = (int)Math.Min(available, MaxNameBytes);
            if (!TryRead(offset, length, out var bytes))
            {
                return false;
            }

            var end = bytes.AsSpan().IndexOf((byte)0);
            if (end <= 0 || bytes.AsSpan(0, end).IndexOfAnyInRange((byte)0, (byte)0x1F) >= 0)
            {
                return false;
            }

            name = Encoding.Latin1.GetString(bytes, 0, end);
            return true;
        }

        private bool TryReadAddress(uint address, int length, out byte[] bytes)
        {
            bytes = [];
            return TryOffsetOf(address, out var offset, out var available)
                && available >= length
                && TryRead(offset, length, out bytes);
        }

        // The file offset of an address, and how many bytes of the file follow it inside its part.
        // The headers are mapped at their own offsets; a section's data may be shorter than its
        // virtual size, and the rest of the section is zero in memory, which a reader of a file
        // does not see.
        private bool TryOffsetOf(uint address, out long offset, out long available)
        {
            foreach (var section in _sections)
            {
                if (section.Contains(address))
                {
                    var within = address - section.VirtualAddress;
                    offset = (long)section.RawPointer + within;
                    available = within < section.RawSize ? Math.Min(section.RawSize - within, _length - offset) : 0;
                    return available > 0;
                }
            }

            offset = address;
            available = address < _headersSize ? Math.Min(_headersSize, _length) - address : 0;
            return available > 0;
        }

        private bool TryRead(long offset, int length, out byte[] bytes)
        {
            bytes = [];
            if (length < 0 || offset < 0 || offset + length > _length)
            {
                return false;
            }

            bytes = new byte[length];
            stream.Position = offset;
            stream.ReadExactly(bytes);
            return true;
        }
    }
}
