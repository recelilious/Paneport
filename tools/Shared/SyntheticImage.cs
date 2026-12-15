// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Synthetic PE files and install folders for the classifier of stage M6.5 (C-0011 section 1,
// docs/design/pe-classifier.md section 5). tools/SyntheticPe.cs writes folders of them for manual
// and device checks, and the Paneport.Core tests build them for their cases. Everything here is our
// own: the layout follows Microsoft's public description of the PE format, and no file is copied
// from a real program. A shared file carries no #: directive of its own
// (docs/design/repository-checks.md section 2).

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// One synthetic program file. The default is a clean 64-bit program: a code section that holds the
// entry point and a data section with the import tables.
internal sealed class SyntheticImage
{
    public ushort Machine { get; set; } = 0x8664;

    public bool IsDll { get; set; }

    // The libraries of the import table.
    public IList<string> Imports { get; } = new List<string>();

    // The libraries of the delay-load import table.
    public IList<string> DelayImports { get; } = new List<string>();

    // Whether the delay-load table holds virtual addresses, as older linkers wrote it, instead of
    // addresses relative to the image base. Only a 32-bit image's addresses fit its fields.
    public bool DelayUsesVirtualAddresses { get; set; }

    // Names of extra sections after the data section, each with a page of zero bytes.
    public IList<string> ExtraSections { get; } = new List<string>();

    // Whether the extra sections can be executed; one named .bind can in any case.
    public bool ExtraSectionsExecutable { get; set; }

    // The index of the section that holds the entry point: 0 is the code section.
    public int EntrySection { get; set; }

    // True for no entry point at all.
    public bool NoEntryPoint { get; set; }

    // Whether the code section can be written as well as executed.
    public bool WritableCode { get; set; }

    // Whether the code section lacks the execute flag.
    public bool CodeNotExecutable { get; set; }

    // How many bytes to cut from the end of the file.
    public int Truncate { get; set; }

    private const int HeaderSize = 0x400;
    private const int Alignment = 0x200;
    private const uint SectionAlignment = 0x1000;
    private const ulong ImageBase64 = 0x1_4000_0000;
    private const uint ImageBase32 = 0x0040_0000;
    private const uint Execute = 0x6000_0020;
    private const uint ReadData = 0x4000_0040;
    private const uint WriteBit = 0x8000_0000;
    private const uint ExecuteBit = 0x2000_0000;

    public byte[] Build()
    {
        var wide = Machine == 0x8664 || Machine == 0xAA64;
        var imageBase = wide ? ImageBase64 : ImageBase32;
        var data = BuildData(imageBase, out var importAt, out var importSize, out var delayAt, out var delaySize);

        var sections = new List<(string Name, byte[] Raw, uint Flags)>
        {
            (".text", new byte[Alignment], CodeFlags()),
            (".rdata", Pad(data, Alignment), ReadData),
        };
        sections.AddRange(ExtraSections.Select(name => (name, new byte[Alignment], ExtraSectionsExecutable || name == ".bind" ? Execute : ReadData)));

        var file = new MemoryStream();
        var optionalSize = (wide ? 112 : 96) + (16 * 8);
        var headers = new byte[HeaderSize];
        headers[0] = (byte)'M';
        headers[1] = (byte)'Z';
        U32(headers, 0x3C, 0x80);
        headers[0x80] = (byte)'P';
        headers[0x81] = (byte)'E';
        U16(headers, 0x84, Machine);
        U16(headers, 0x86, (ushort)sections.Count);
        U16(headers, 0x94, (ushort)optionalSize);
        U16(headers, 0x96, (ushort)(0x0002 | (IsDll ? 0x2000 : 0)));

        const int Optional = 0x98;
        U16(headers, Optional, (ushort)(wide ? 0x20B : 0x10B));
        var entry = NoEntryPoint ? 0 : (uint)((EntrySection + 1) * SectionAlignment);
        U32(headers, Optional + 16, entry);
        if (wide)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(headers.AsSpan(Optional + 24), imageBase);
        }
        else
        {
            U32(headers, Optional + 28, (uint)imageBase);
        }

        U32(headers, Optional + 32, SectionAlignment);
        U32(headers, Optional + 36, Alignment);
        U32(headers, Optional + 56, (uint)((sections.Count + 1) * SectionAlignment));
        U32(headers, Optional + 60, HeaderSize);
        U16(headers, Optional + 68, 3);
        var directories = Optional + (wide ? 112 : 96);
        U32(headers, directories - 4, 16);
        if (importSize > 0)
        {
            U32(headers, directories + 8, importAt);
            U32(headers, directories + 12, importSize);
        }

        if (delaySize > 0)
        {
            U32(headers, directories + (13 * 8), delayAt);
            U32(headers, directories + (13 * 8) + 4, delaySize);
        }

        var table = Optional + optionalSize;
        var raw = (uint)HeaderSize;
        for (var index = 0; index < sections.Count; index++)
        {
            var (name, bytes, flags) = sections[index];
            var at = table + (index * 40);
            Encoding.ASCII.GetBytes(name.Length > 8 ? name[..8] : name).CopyTo(headers, at);
            U32(headers, at + 8, (uint)bytes.Length);
            U32(headers, at + 12, (uint)((index + 1) * SectionAlignment));
            U32(headers, at + 16, (uint)bytes.Length);
            U32(headers, at + 20, raw);
            U32(headers, at + 36, flags);
            raw += (uint)bytes.Length;
        }

        file.Write(headers);
        foreach (var section in sections)
        {
            file.Write(section.Raw);
        }

        var result = file.ToArray();
        return Truncate > 0 ? result[..^Math.Min(Truncate, result.Length)] : result;
    }

    private uint CodeFlags()
    {
        var flags = Execute;
        if (WritableCode)
        {
            flags |= WriteBit;
        }

        return CodeNotExecutable ? flags & ~ExecuteBit : flags;
    }

    // The data section at address 0x2000: the import descriptors, the delay-load descriptors, an
    // empty thunk table and the names.
    private byte[] BuildData(ulong imageBase, out uint importAt, out uint importSize, out uint delayAt, out uint delaySize)
    {
        const uint Base = 2 * SectionAlignment;
        var descriptors = Imports.Count > 0 ? (Imports.Count + 1) * 20 : 0;
        var delays = DelayImports.Count > 0 ? (DelayImports.Count + 1) * 32 : 0;
        var thunkAt = descriptors + delays;
        var namesAt = thunkAt + 16;
        var names = new List<byte>();
        var offsets = new List<uint>();
        foreach (var name in Imports.Concat(DelayImports))
        {
            offsets.Add((uint)(Base + namesAt + names.Count));
            names.AddRange(Encoding.ASCII.GetBytes(name));
            names.Add(0);
        }

        var data = new byte[namesAt + names.Count];
        names.CopyTo(data, namesAt);
        for (var index = 0; index < Imports.Count; index++)
        {
            U32(data, index * 20, (uint)(Base + thunkAt));
            U32(data, (index * 20) + 12, offsets[index]);
            U32(data, (index * 20) + 16, (uint)(Base + thunkAt));
        }

        for (var index = 0; index < DelayImports.Count; index++)
        {
            var at = descriptors + (index * 32);
            var name = offsets[Imports.Count + index];
            U32(data, at, DelayUsesVirtualAddresses ? 0u : 1u);
            U32(data, at + 4, DelayUsesVirtualAddresses ? (uint)(imageBase + name) : name);
            U32(data, at + 16, (uint)(Base + thunkAt));
        }

        importAt = Base;
        importSize = (uint)descriptors;
        delayAt = (uint)(Base + descriptors);
        delaySize = (uint)delays;
        return data;
    }

    private static byte[] Pad(byte[] data, int alignment)
    {
        var size = Math.Max((data.Length + alignment - 1) / alignment, 1) * alignment;
        var padded = new byte[size];
        data.CopyTo(padded, 0);
        return padded;
    }

    private static void U16(byte[] target, int at, ushort value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(target.AsSpan(at), value);

    private static void U32(byte[] target, int at, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(target.AsSpan(at), value);
}

// Whole install folders of synthetic files, one kind for each thing that the classifier looks for.
internal static class SyntheticFolder
{
    public static readonly IReadOnlyList<string> Kinds =
    [
        "clean", "steam-api-file", "steam-api-import", "steam-api-delay", "wrapper", "app-id", "malformed",
        "steam-api-nested", "steam-api-delay-upper", "odd-program-name", "unparseable-program",
    ];

    // The main program of every kind.
    public const string MainProgram = "game.exe";

    // Writes a folder of the given kind into an empty or missing folder.
    public static void Write(string folder, string kind)
    {
        if (!Kinds.Contains(kind))
        {
            throw new ArgumentException("Unknown kind.", nameof(kind));
        }

        Directory.CreateDirectory(folder);
        if (Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new InvalidOperationException("The folder is not empty.");
        }

        var main = new SyntheticImage();
        main.Imports.Add("KERNEL32.dll");
        var library = new SyntheticImage { IsDll = true };
        library.Imports.Add("KERNEL32.dll");
        switch (kind)
        {
            case "steam-api-file":
                Directory.CreateDirectory(Path.Combine(folder, "bin"));
                File.WriteAllBytes(Path.Combine(folder, "bin", "Steam_API64.DLL"), library.Build());
                break;
            case "steam-api-import":
                library.Imports.Add("Steam_Api.dll");
                break;
            case "steam-api-delay":
                library.DelayImports.Add("STEAM_API64.dll");
                break;
            case "wrapper":
                main.ExtraSections.Add(".bind");
                main.EntrySection = 2;
                break;
            case "app-id":
                File.WriteAllText(Path.Combine(folder, "steam_appid.txt"), "0");
                break;
            case "malformed":
                main.Truncate = 600;
                break;
            case "steam-api-nested":
                // The library sits several folders deep, as an engine ships it.
                var nested = Path.Combine(folder, "Engine", "Binaries", "ThirdParty", "Steamworks", "Win64");
                Directory.CreateDirectory(nested);
                File.WriteAllBytes(Path.Combine(nested, "steam_api64.dll"), library.Build());
                break;
            case "steam-api-delay-upper":
                // The name is in the delay-load table only, in capitals and with its extension.
                library.DelayImports.Add("STEAM_API.DLL");
                break;
            case "odd-program-name":
                // A PE image of a name that is no program name; it counts because it starts like one.
                var plugin = new SyntheticImage { IsDll = true };
                plugin.Imports.Add("steam_api64.dll");
                Directory.CreateDirectory(Path.Combine(folder, "plugins"));
                File.WriteAllBytes(Path.Combine(folder, "plugins", "render.asi"), plugin.Build());
                break;
            case "unparseable-program":
                // A program name whose file starts with MZ, then names a PE header far outside the file.
                var broken = new byte[256];
                broken[0] = (byte)'M';
                broken[1] = (byte)'Z';
                BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(0x3C), 0x7FFF_0000);
                Directory.CreateDirectory(Path.Combine(folder, "tools"));
                File.WriteAllBytes(Path.Combine(folder, "tools", "helper.exe"), broken);
                break;
        }

        File.WriteAllBytes(Path.Combine(folder, MainProgram), main.Build());
        File.WriteAllBytes(Path.Combine(folder, "engine.dll"), library.Build());
        File.WriteAllText(Path.Combine(folder, "readme.txt"), "Synthetic files for Paneport's checks; not a program that runs.");
    }
}
