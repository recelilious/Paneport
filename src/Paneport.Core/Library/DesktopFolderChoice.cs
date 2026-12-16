// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>
/// What the desktop head's <c>--folder &lt;path&gt;</c> argument asks for: a folder below which the
/// real Steam library, its downloads and its cache go, in place of the sample titles
/// (<c>docs/design/app-shell.md</c>). The folder must not lie inside a git working tree, because no
/// game file may come into the repository (C-0002 section 6).
/// </summary>
public sealed class DesktopFolderChoice
{
    private const string Option = "--folder";

    private DesktopFolderChoice(string? root, string? problem)
    {
        Root = root;
        Problem = problem;
    }

    /// <summary>Gets whether the argument was given and is usable.</summary>
    public bool IsRequested => Root is not null;

    /// <summary>Gets the full path of the chosen folder, or null.</summary>
    public string? Root { get; }

    /// <summary>
    /// Gets what is wrong with the argument, in one line that names no path, or null. The head ends
    /// with exit code 2 then.
    /// </summary>
    public string? Problem { get; }

    /// <summary>Gets the library folder below the chosen one.</summary>
    public string? LibraryFolder => Root is null ? null : Path.Combine(Root, "library");

    /// <summary>Gets the downloads folder below the chosen one, on the same volume as the library.</summary>
    public string? DownloadsFolder => Root is null ? null : Path.Combine(Root, "downloads");

    /// <summary>Gets the folder of the cache of the library list.</summary>
    public string? CacheFolder => Root is null ? null : Path.Combine(Root, "cache");

    /// <summary>Reads the program's arguments.</summary>
    /// <param name="args">The arguments; <c>--folder &lt;path&gt;</c> and <c>--folder=&lt;path&gt;</c> are read.</param>
    /// <param name="currentDirectory">What a relative path is made full against.</param>
    /// <returns>The choice. With no <c>--folder</c> it is neither requested nor a problem.</returns>
    public static DesktopFolderChoice Parse(IReadOnlyList<string> args, string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentDirectory);
        string? value = null;
        var given = false;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == Option)
            {
                given = true;
                value = i + 1 < args.Count ? args[i + 1] : null;
                break;
            }

            if (args[i].StartsWith(Option + "=", StringComparison.Ordinal))
            {
                given = true;
                value = args[i][(Option.Length + 1)..];
                break;
            }
        }

        if (!given)
        {
            return new DesktopFolderChoice(null, null);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return new DesktopFolderChoice(null, "--folder needs the path of a folder.");
        }

        string full;
        try
        {
            full = Path.GetFullPath(value, currentDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new DesktopFolderChoice(null, "--folder names a path that cannot be used.");
        }

        return InsideWorkingTree(full)
            ? new DesktopFolderChoice(null, "--folder must not lie inside a git working tree, because no game file may come into the repository.")
            : new DesktopFolderChoice(full, null);
    }

    // A git working tree has a .git folder, or a .git file in a worktree or a submodule, at its root.
    private static bool InsideWorkingTree(string path)
    {
        for (var folder = path; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            var marker = Path.Combine(folder, ".git");
            if (Directory.Exists(marker) || File.Exists(marker))
            {
                return true;
            }
        }

        return false;
    }
}
