// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "candidate.h"
#include "stub_client.h"

// The names that the test programs link in place of candidate_names.c: the exports of the stub
// client, which are our own.
const struct dock_candidate_names dock_candidate_names = {
    .exports = {"pp_stub_interface", "pp_stub_message", "pp_stub_message_done"},
    .object = PP_STUB_OBJECT_NAME,
};
