// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.NativePage;

internal enum ProgramAction
{
    Start,
    Update,
    Downloading,
    Get,
}

// An invented program. Tone and Pale are the cover's two colours as 0xRRGGBB.
internal sealed record SampleProgram(
    string Key, int Tone, int Pale, string Size, ProgramAction Action, string? NoteKey)
{
    public static SampleProgram Fog { get; } =
        new("fog", 0x0F333B, 0xDCEBE6, "3.2 GB", ProgramAction.Start, "note.fog");

    public static SampleProgram Copper { get; } =
        new("copper", 0x451426, 0xFBE3D0, "1.8 GB", ProgramAction.Start, "note.copper");

    public static SampleProgram Dough { get; } =
        new("dough", 0x58230F, 0xFFF0CC, "0.9 GB", ProgramAction.Update, "note.dough");

    public static SampleProgram Well { get; } =
        new("well", 0x0A1D42, 0xD6E9F7, "0.6 GB", ProgramAction.Start, "note.well");

    public static SampleProgram Garden { get; } =
        new("garden", 0x30103A, 0xF8DFE0, "8.1 GB", ProgramAction.Downloading, "note.garden");

    public static SampleProgram Moon { get; } =
        new("moon", 0x1B2350, 0xDFE3F4, "5.4 GB", ProgramAction.Get, null);

    public static SampleProgram Salt { get; } =
        new("salt", 0x432A77, 0xFDE0E8, "12.4 GB", ProgramAction.Get, null);

    public string Name => Texts.Get("program." + Key);

    public string Note => NoteKey is null ? Size : Texts.Get(NoteKey);
}
