// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

// Why the launch options that Steam names leave a title without a program, one member for each
// reason, in the order in which the rule meets them.
internal enum SteamProgramProblem
{
    // Steam names no launch option.
    NoLaunchOption,

    // Every option is for another system, of another type, or for a beta or a DLC.
    NoOptionCounts,

    // An option that counts has a condition that the app does not know.
    UnknownCondition,

    // More than one is left, and not exactly one of them is marked as the default.
    SeveralOptions,

    // The option has arguments, which the app cannot judge.
    HasArguments,

    // The option names no program.
    NoExecutable,

    // The program is no plain relative path, such as an address or a path that leads upwards.
    NotAPlainPath,

    // The program is no .exe, such as a script.
    NotAnExe,

    // No installed file fits the program.
    NotInstalled,

    // More than one installed file fits the program.
    SeveralFiles,

    // The working folder is no plain relative path to exactly one installed folder.
    BadWorkingFolder,
}
