// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// dock_stub_part.dll: a library that the stub client needs, as the client's library needs others.
// The tests also put copies of it, under the other two names, beside the client and beside the
// program, for the stub to look for at run time.

#ifndef PP_STUB_PART_H
#define PP_STUB_PART_H

#define PP_STUB_PART_NAME L"dock_stub_part.dll"
#define PP_STUB_BESIDE_NAME L"dock_stub_beside.dll"
#define PP_STUB_AWAY_NAME L"dock_stub_away.dll"

#define PP_STUB_PART_ANSWER 1789

#ifdef PP_STUB_PART_BUILD
__declspec(dllexport) int pp_stub_part_answer(void);
#else
__declspec(dllimport) int pp_stub_part_answer(void);
#endif

#endif
