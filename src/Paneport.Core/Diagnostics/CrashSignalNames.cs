// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

// The names of the signals that the native host's crash records carry, on Darwin.
internal static class CrashSignalNames
{
    public static string Name(int signal) => signal switch
    {
        0 => "none (test record)",
        4 => "SIGILL",
        5 => "SIGTRAP",
        6 => "SIGABRT",
        8 => "SIGFPE",
        10 => "SIGBUS",
        11 => "SIGSEGV",
        _ => $"signal {signal}",
    };
}
