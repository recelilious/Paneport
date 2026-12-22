// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// The bundle lacks something that the template's marker names: the source of a file to materialize, or
// a registry key. The reason names it relative to the bundle's wine folder or to the registry's file,
// and holds no local path.
internal sealed class BundledTemplateException(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}
