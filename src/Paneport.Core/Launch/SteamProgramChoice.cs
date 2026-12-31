// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

// A program of a Steam title and the folder to start it in, both relative to the install folder
// with '/' between the parts. An empty folder is the install folder itself.
internal sealed record SteamProgram(string Path, string Folder);

// What the launch options leave: a program, or the reason why there is none.
internal sealed record SteamProgramChoice(SteamProgram? Program, SteamProgramProblem? Problem);
