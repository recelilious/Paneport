// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>A Windows test program that the console can run, with the arguments to run it with.</summary>
/// <param name="Name">The name that the console shows, such as <c>pool.exe requests</c>.</param>
/// <param name="File">The program's file, relative to the prefix's folder for test programs.</param>
/// <param name="Arguments">The arguments after the program's name.</param>
/// <param name="Description">One sentence about what the program does.</param>
public sealed record GuestProgram(string Name, string File, IReadOnlyList<string> Arguments, string Description);
