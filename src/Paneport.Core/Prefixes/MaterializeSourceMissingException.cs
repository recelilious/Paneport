// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// A file that the template's marker asks to materialize has no source in the bundle. The reason
// names the source relative to the bundle's wine folder and holds no local path.
internal sealed class MaterializeSourceMissingException(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}
