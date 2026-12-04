// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>One exception of a managed exception record: its type and its frames, by name only.</summary>
/// <param name="Type">The exception type's full name; a generic type by its generic definition.</param>
/// <param name="Frames">Up to 32 frames, from the throw site outward, each as <c>Type.Method</c>.</param>
/// <param name="FramesLeftOut">How many frames beyond those in <paramref name="Frames"/> the record left out.</param>
public sealed record ManagedExceptionInfo(string Type, IReadOnlyList<string> Frames, int FramesLeftOut);
