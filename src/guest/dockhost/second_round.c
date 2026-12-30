// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "second_round.h"

#include "round.h"

enum dock_exit dock_second_round_run(const struct dock_host *host, struct dock_watch *watch,
                                     const struct dock_second_round *arguments) {
    const struct dock_round_setup setup = {
        .library = arguments->library,
        .client_folder = arguments->client_folder,
        .build = arguments->build,
        .computer_name = "paneport-second-round",
        // Nothing that needs an account can be called.
        .entries = DOCK_ENTRIES_OF_T4,
    };
    struct dock_round round;
    dock_round_start(&round, host, watch, &setup);
    (void)dock_round_ask_known(&round);
    dock_round_shut_down(&round);
    return dock_round_result(&round);
}
