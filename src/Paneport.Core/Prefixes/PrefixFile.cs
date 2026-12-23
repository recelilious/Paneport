// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

// A file or a link of a prefix: its path relative to the prefix with "/" between names, whether it is a
// link, its size, and when it was last written. The path is the real one, so it never leaves this
// assembly: what a person sees comes from PrefixNameMask.
internal sealed record PrefixFile(string Path, bool IsLink, long Size, DateTimeOffset LastWrite)
{
    public override string ToString() => "a file of a prefix";
}
