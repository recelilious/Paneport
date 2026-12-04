// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Paneport.Interop;

/// <summary>
/// A fault in managed code that the signal gate raises on purpose, so that the signal dispatcher
/// passes it to the runtime (docs/design/signals.md sections 5 and 9).
/// </summary>
public static unsafe class ManagedFault
{
    /// <summary>
    /// Reads 4 bytes through a null pointer at a small offset, as the read of a null object's field
    /// does. The read always faults, and the runtime turns the fault into a
    /// <see cref="NullReferenceException"/>. Any thread.
    /// </summary>
    /// <remarks>
    /// A null reference need not fault: the code that the device's build compiles through LLVM
    /// compares a reference with null and throws. It compares this address too, which is not 0, so
    /// the read runs. Three things must stay as they are:
    /// <list type="bullet">
    /// <item>The address is an argument. LLVM removes a load through a pointer that it can see to be
    /// null.</item>
    /// <item>The method is never inlined. The exception table of a method that LLVM compiled covers
    /// its calls, not its loads, so a fault inside a <c>try</c> would pass the <c>catch</c> by.</item>
    /// <item>The <c>try</c> that catches the exception is in another assembly. LLVM compiles each
    /// assembly apart, so it cannot conclude that the call never throws and drop the <c>catch</c>.</item>
    /// </list>
    /// </remarks>
    /// <param name="offset">
    /// The offset: a multiple of 4 from 4 to 4092. At 0 the runtime may throw without a fault, and
    /// above 4096 Mono ends the app.
    /// </param>
    /// <returns>Nothing: the read faults.</returns>
    /// <exception cref="NullReferenceException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ReadThroughNull(nint offset) => *(int*)offset;
}
