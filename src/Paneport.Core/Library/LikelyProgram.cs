// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// Guesses which of a folder's programs starts the game, so that the player mostly has nothing to choose
// (docs/design/native-pages.md section 12).
internal static class LikelyProgram
{
    // Parts of the file names of uninstallers, setups, crash reporters, redistributables, updaters,
    // configuration tools and runtimes, without the signs between words.
    private static readonly string[] s_helpers =
    [
        "unins", "setup", "install", "crashreport", "crashhandler", "crashpad", "crashsender", "redist", "prereq",
        "update", "config", "dotnet", "ndp4", "oalinst", "physx", "webview",
    ];

    // The programs are relative paths with forward slashes.
    public static string? Of(IReadOnlyList<string> programs, string folderName)
    {
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(folderName);
        var folder = Plain(folderName);
        bool namedLikeFolder(string program)
        {
            var name = NameOf(program);

            // One letter alone is in many a name.
            return Math.Min(name.Length, folder.Length) > 1
                ? folder.Contains(name, StringComparison.Ordinal) || name.Contains(folder, StringComparison.Ordinal)
                : name.Length > 0 && name == folder;
        }

        // A word that the game's own name holds says nothing about a program that is named after the game.
        bool isHelper(string program) => s_helpers.Any(word =>
            NameOf(program).Contains(word, StringComparison.Ordinal)
            && !(folder.Contains(word, StringComparison.Ordinal) && namedLikeFolder(program)));

        List<string> games = [.. programs.Where(program => !isHelper(program))];
        IReadOnlyList<string> pool = games.Count > 0 ? games : programs;
        if (pool.Count == 0)
        {
            return null;
        }

        var depth = pool.Min(DepthOf);
        List<string> uppermost = [.. pool.Where(program => DepthOf(program) == depth)];
        return uppermost.FirstOrDefault(program => NameOf(program) == folder)
            ?? uppermost.FirstOrDefault(namedLikeFolder) ?? uppermost[0];
    }

    private static int DepthOf(string program) => program.Count(sign => sign == '/');

    // The program's file name without its ending, as far as it counts.
    private static string NameOf(string program) =>
        Plain(Path.GetFileNameWithoutExtension(program[(program.LastIndexOf('/') + 1)..]));

    private static string Plain(string name) =>
        new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
