// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// pp_display_size_t of paneport/display.h. Reserved must be 0.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeDisplaySize
{
    public uint StructSize;
    public uint Reserved;
    public double Width;
    public double Height;
    public double Scale;
    public double RefreshRate;
}
