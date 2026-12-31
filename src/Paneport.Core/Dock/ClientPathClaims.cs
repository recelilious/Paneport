// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// The paths that a build's packages use so far. Windows takes two spellings of a name for one, and the
// device's file system keeps them apart, so every folder and file has the spelling in which it came
// first. A folder may come as often as wanted, and a file again only with the same content. The paths
// are kept as a tree of names, so that deep ones do not repeat the folders above them.
internal sealed class ClientPathClaims
{
    private readonly Claim _root = new(string.Empty, null);

    // Claims a path and the folders above it; a file comes with its content and a folder without one.
    // The path as the build uses it, in the first spelling, is only given when nothing clashes.
    internal ClientPathClaim TryClaim(string path, ClientFileContent? content, out string used)
    {
        used = string.Empty;
        var parts = path.Split('/');
        var claim = _root;
        var result = ClientPathClaim.Again;
        for (var i = 0; i < parts.Length; i++)
        {
            var wanted = i == parts.Length - 1 ? content : null;
            if (claim.Children.TryGetValue(parts[i], out var earlier))
            {
                if (earlier.Content != wanted)
                {
                    return ClientPathClaim.Clash;
                }

                claim = earlier;
            }
            else
            {
                var added = new Claim(parts[i], wanted);
                claim.Children.Add(parts[i], added);
                claim = added;
                result = ClientPathClaim.New;
            }

            parts[i] = claim.Spelling;
        }

        used = string.Join('/', parts);
        return result;
    }

    private sealed class Claim(string spelling, ClientFileContent? content)
    {
        private Dictionary<string, Claim>? _children;

        internal string Spelling { get; } = spelling;

        // Null for a folder.
        internal ClientFileContent? Content { get; } = content;

        internal Dictionary<string, Claim> Children => _children ??= new(StringComparer.OrdinalIgnoreCase);
    }
}
