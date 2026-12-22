// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The paths that a build's packages use so far. A file's path may be used once, a folder's as often
// as wanted, but every path in one spelling only: the device's file system would keep two spellings
// apart, and a Windows program would find either. The paths are kept as a tree of names, so that deep
// ones do not repeat the folders above them.
internal sealed class ClientPathClaims
{
    private readonly Claim _root = new(string.Empty, isFolder: true);

    // Claims a path and the folders above it; false when it clashes with an earlier one.
    internal bool TryClaim(string path, bool isFolder)
    {
        var parts = path.Split('/');
        var claim = _root;
        for (var i = 0; i < parts.Length; i++)
        {
            var needsFolder = isFolder || i < parts.Length - 1;
            if (claim.Children.TryGetValue(parts[i], out var earlier))
            {
                if (!needsFolder || !earlier.IsFolder || earlier.Spelling != parts[i])
                {
                    return false;
                }

                claim = earlier;
            }
            else
            {
                var added = new Claim(parts[i], needsFolder);
                claim.Children.Add(parts[i], added);
                claim = added;
            }
        }

        return true;
    }

    private sealed class Claim(string spelling, bool isFolder)
    {
        private Dictionary<string, Claim>? _children;

        internal string Spelling { get; } = spelling;

        internal bool IsFolder { get; } = isFolder;

        internal Dictionary<string, Claim> Children => _children ??= new(StringComparer.OrdinalIgnoreCase);
    }
}
