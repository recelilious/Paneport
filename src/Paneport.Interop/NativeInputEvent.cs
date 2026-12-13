// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_input_event_t of paneport/input.h: a flat struct of 56 bytes for every kind of event.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeInputEvent
{
    public uint StructSize;
    public uint Kind;
    public ulong TimeNs;
    public uint Id;
    public uint Code;
    public uint State;
    public int X;
    public int Y;
    public int RightX;
    public int RightY;
    public uint LeftTrigger;
    public uint RightTrigger;
    public uint Reserved;
}
