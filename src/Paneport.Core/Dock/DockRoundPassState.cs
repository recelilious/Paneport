// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What the note of a passed first round says about the candidate that is set now.
internal enum DockRoundPassState
{
    // There is no note.
    Missing,

    // The note cannot be read, or it has not exactly the form in which it is written.
    Damaged,

    // The first round passed with other packages.
    Other,

    // The first round passed with exactly these packages.
    Passed,
}
