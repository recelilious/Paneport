// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The paths that a build's packages use so far. A file's path may be used once, a folder's as often
// as wanted, but every path in one spelling only: the device's file system would keep two spellings
// apart, and a Windows program would find either.
internal sealed class ClientPathClaims
{
    private readonly Dictionary<string, (string Spelling, bool IsFolder)> _claims = new(StringComparer.OrdinalIgnoreCase);

    // Claims a path and the folders above it; false when it clashes with an earlier one.
    internal bool TryClaim(string path, bool isFolder)
    {
        for (var slash = path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = path.IndexOf('/', slash + 1))
        {
            if (!TryClaimOne(path[..slash], isFolder: true))
            {
                return false;
            }
        }

        return TryClaimOne(path, isFolder);
    }

    private bool TryClaimOne(string path, bool isFolder)
    {
        if (_claims.TryAdd(path, (path, isFolder)))
        {
            return true;
        }

        var earlier = _claims[path];
        return isFolder && earlier.IsFolder && earlier.Spelling == path;
    }
}
