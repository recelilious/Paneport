// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// paneport_absent.dll, the library that is not there when missing_dll.exe runs: a game whose
// folder lacks a DLL that it imports, as one without its C++ runtime does. The build links
// missing_dll.exe against its import library, and the case missing_dll brings only the program
// along. It exports one function of our own, so that no system has a library of the name or an
// export that could stand in for it.

// NOLINTNEXTLINE(misc-use-internal-linkage): the library exports it.
__declspec(dllexport) int paneport_absent_answer(void) { return 42; }
