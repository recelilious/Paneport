// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mark that every file of the test implementation leaves in a program that links it.
// eng/mac/build-dockhost.sh fails when dockhost.exe, which ships, holds it, and also when
// dockhost_test.exe does not.

#ifndef PP_TEST_MARKER_H
#define PP_TEST_MARKER_H

#define PP_TEST_IMPLEMENTATION_MARKER                                                              \
    __attribute__((used)) static const char test_implementation_marker[] =                         \
        "paneport-dockhost-test-implementation"

#endif
