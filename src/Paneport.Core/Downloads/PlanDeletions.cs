// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// What an update removes from the installed tree: files that only the old manifests name, and
// folders of the old manifests that go when they are empty, the deepest first.
internal sealed class PlanDeletions
{
    internal static PlanDeletions None { get; } = new([], []);

    internal PlanDeletions(IReadOnlyList<string> files, IReadOnlyList<string> folders)
    {
        Files = files;
        Folders = folders;
    }

    internal IReadOnlyList<string> Files { get; }

    internal IReadOnlyList<string> Folders { get; }
}
