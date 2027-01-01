// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Classification;

/// <summary>
/// Tells by the names beside a program whether it is a game on a browser engine, one that brings a web browser of
/// its own and shows its pages in it (docs/design/pe-classifier.md section 7). It opens no file.
/// </summary>
public static class BrowserEngineFinder
{
    // Windows does not tell letter cases apart, and iOS does. A link is not followed.
    private static readonly EnumerationOptions s_anyCase = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchCasing = MatchCasing.CaseInsensitive,
    };

    /// <summary>Finds the browser engine that a program stands beside.</summary>
    /// <param name="installFolder">The full path of the title's folder.</param>
    /// <param name="program">The program, relative to the folder, with forward slashes.</param>
    /// <returns>The engine's own name, or null when there is none or the folder could not be listed.</returns>
    public static string? Find(string installFolder, string program)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        if (Path.GetDirectoryName(Path.Combine(installFolder, program)) is not { } folder)
        {
            return null;
        }

        try
        {
            return HasFile(folder, "nw.dll") ? "NW.js"
                : HasFile(folder, "chrome_100_percent.pak") && Folders(folder, "resources").Any(HoldsAnApp) ? "Electron"
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Electron's own part of the game: its pages in one file, or as a folder.
    private static bool HoldsAnApp(string resources) =>
        HasFile(resources, "app.asar") || Folders(resources, "app").Any();

    private static bool HasFile(string folder, string name) => Directory.EnumerateFiles(folder, name, s_anyCase).Any();

    private static IEnumerable<string> Folders(string folder, string name) =>
        Directory.EnumerateDirectories(folder, name, s_anyCase);
}
