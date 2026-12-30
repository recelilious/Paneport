// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Downloads;
using Paneport.Core.Storage;

namespace Paneport.Core.Dock;

// The note that a round passed (docs/design/dock-host.md section 10), one for each round under a
// name of its own. The second round asks for that of the first, and a later round can ask for both.
// Between two rounds lies a relaunch of the app. It is a small text file of a form of our own, and
// every line ends in one line feed. That of the first round, first-round.txt:
//
//   paneport-dock-first-round 1
//   version <the candidate's version>
//   packages <SHA-256 of the names, sizes and hashes of the candidate's packages>
//   library <SHA-256 of the unpacked library>
//   unpacked-files <SHA-256 of the list of unpacked files>
//   exit 81
//   report 1
//
// That of the second round, second-round.txt, has "second" in its first line and ends in "report
// 2". That of the third round's step "sign-in", sign-in.txt, has "sign-in" there and ends in
// "report 3". The step "licenses" leaves no note.
//
// The packages are named so that another candidate is known before anything is unpacked. The two
// values after it are compared once the unpacking has given them again.
//
// Every Windows program can reach the file through Wine's Unix paths, so it proves nothing. It only
// keeps the page from offering a round too early; what a round loads is checked against the
// candidate itself.
internal sealed partial class DockRoundPass
{
    internal const int MaxBytes = 1024;

    // What names the round in the file's name and first line, and the version of its report.
    private readonly string _round;
    private readonly string _report;

    public DockRoundPass(string containerRoot, DockTryRound round)
    {
        (_round, _report) = round switch
        {
            DockTryRound.First => ("first-round", "1"),
            DockTryRound.Second => ("second-round", "2"),
            DockTryRound.SignIn => ("sign-in", "3"),
            _ => throw new ArgumentOutOfRangeException(nameof(round)),
        };
        Path = System.IO.Path.Combine(StorageLayout.PathOf(containerRoot, StorageLayout.Runtime), "dock-try", _round + ".txt");
    }

    internal string Path { get; }

    private string EmptyFolderPath => Path[..^".txt".Length] + "-u20.txt";

    public DockRoundPassState Read(ClientBuildPin build) => Find(build).State;

    // Whether the unpacking gave the library and the files with which the round passed.
    public bool IsFor(ClientBuildPin build, DockTryClient client) =>
        Find(build) is (DockRoundPassState.Passed, var library, var list) && library == client.LibrarySha256 && list == client.ListSha256;

    public void Write(ClientBuildPin build, DockTryClient client)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var unfinished = Path + ".new";

        // Whatever a Windows program may have put under one of the two names goes as itself.
        SafeTree.DeleteTree(unfinished);
        File.WriteAllText(unfinished, TextOf(build.Id, PackagesOf(build), client.LibrarySha256, client.ListSha256));
        SafeTree.DeleteTree(Path);
        File.Move(unfinished, Path);
    }

    public void Forget()
    {
        SafeTree.DeleteTree(Path);
        SafeTree.DeleteTree(EmptyFolderPath);
    }

    // What the second round said of U20, "expected" or "open", which the third round's page shows
    // before its tap (section 7.7). A file of its own, so that the note keeps its form.
    public void WriteEmptyFolderAnswer(string verdict)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        SafeTree.DeleteTree(EmptyFolderPath);
        File.WriteAllText(EmptyFolderPath, verdict == "expected" ? "expected\n" : "open\n");
    }

    // Null when nothing says it.
    public string? ReadEmptyFolderAnswer()
    {
        try
        {
            var file = new FileInfo(EmptyFolderPath);
            return !file.Exists || SafeTree.IsLink(EmptyFolderPath) || file.Length > MaxBytes ? null
                : File.ReadAllText(EmptyFolderPath) switch
                {
                    "expected\n" => "expected",
                    "open\n" => "open",
                    _ => null,
                };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string PackagesOf(ClientBuildPin build)
    {
        var text = new StringBuilder();
        foreach (var package in build.Packages)
        {
            text.Append(CultureInfo.InvariantCulture, $"{package.Sha256} {package.Size} {package.File}\n");
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private string TextOf(string version, string packages, string library, string list) =>
        $"paneport-dock-{_round} 1\nversion {version}\npackages {packages}\nlibrary {library}\nunpacked-files {list}\nexit 81\nreport {_report}\n";

    private (DockRoundPassState State, string Library, string List) Find(ClientBuildPin build)
    {
        string text;
        try
        {
            if (SafeTree.IsLink(Path) || Directory.Exists(Path))
            {
                return (DockRoundPassState.Damaged, string.Empty, string.Empty);
            }

            if (!File.Exists(Path))
            {
                return (DockRoundPassState.Missing, string.Empty, string.Empty);
            }

            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bytes = new byte[MaxBytes + 1];
            var count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            text = count > MaxBytes ? string.Empty : Encoding.Latin1.GetString(bytes, 0, count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (DockRoundPassState.Damaged, string.Empty, string.Empty);
        }

        // The note of another round, under this one's name, is none.
        if (Form().Match(text) is not { Success: true } match || match.Groups["round"].Value != _round || match.Groups["report"].Value != _report)
        {
            return (DockRoundPassState.Damaged, string.Empty, string.Empty);
        }

        var state = match.Groups["version"].Value == build.Id && match.Groups["packages"].Value == PackagesOf(build)
            ? DockRoundPassState.Passed
            : DockRoundPassState.Other;
        return (state, match.Groups["library"].Value, match.Groups["list"].Value);
    }

    [GeneratedRegex(
        @"\Apaneport-dock-(?<round>first-round|second-round|sign-in) 1\nversion (?<version>[A-Za-z0-9._-]{1,128})\npackages (?<packages>[0-9a-f]{64})\nlibrary (?<library>[0-9a-f]{64})\nunpacked-files (?<list>[0-9a-f]{64})\nexit 81\nreport (?<report>[123])\n\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Form();
}
