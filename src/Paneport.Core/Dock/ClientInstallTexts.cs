// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

/// <summary>The plain reasons for an install refusal, which hold no local path.</summary>
public static class ClientInstallTexts
{
    // The most entries that the details name, and the longest name in them.
    internal const int MaxNamed = 20;
    internal const int MaxNameLength = 200;

    // Stands before the entries that refuse a pinned build when a candidate was unpacked without them.
    internal const string LeftOutOfTry = "Left out of this try. A build that is pinned is refused for each of these:";

    /// <summary>Describes a refusal.</summary>
    /// <param name="refusal">The refusal.</param>
    /// <returns>A sentence.</returns>
    public static string Describe(ClientInstallRefusal refusal) => refusal switch
    {
        ClientInstallRefusal.NoSupportedBuild => "No supported Steam client build: this app version pins none.",
        ClientInstallRefusal.UnknownBuild => "This Steam client build is not supported: it is not pinned.",
        ClientInstallRefusal.NotAPrefix => "The folder is not one of the app's Windows environments.",
        ClientInstallRefusal.PrefixNotManaged => "The Windows environment does not exist yet, or the app did not make it.",
        ClientInstallRefusal.DriveElsewhere => "Drive C: of the Windows environment leads to another folder.",
        ClientInstallRefusal.AmbiguousFolder => "Two folders on the way to the Steam client differ only in upper and lower case.",
        ClientInstallRefusal.NotUnpacked => "The Steam client build is not unpacked in this Windows environment.",
        ClientInstallRefusal.LinkInTheWay => "A link lies among the Steam client's files or on the way to them.",
        ClientInstallRefusal.PlaceTaken => "Something else lies where a file or folder of the Steam client belongs.",
        ClientInstallRefusal.PackageMissing => "A package of the Steam client build is not downloaded.",
        ClientInstallRefusal.PackageMismatch => "A package of the Steam client build does not match its pin.",
        ClientInstallRefusal.PackageUnreadable => "A package of the Steam client build cannot be read as a zip file.",
        ClientInstallRefusal.UnsafeName => "A package holds a file name that is not allowed.",
        ClientInstallRefusal.NameClash => "Two files of the packages have the same name.",
        ClientInstallRefusal.SpecialFile => "A package holds a link or another special file.",
        ClientInstallRefusal.EntryUnreadable => "A package holds a file that is encrypted or packed in a way that cannot be read.",
        ClientInstallRefusal.DamagedEntry => "A file in a package does not match what the package says about it.",
        ClientInstallRefusal.TooLarge => "The packages hold more than the app allows.",
        ClientInstallRefusal.LibraryMissing => "The packages do not hold the Steam client library where it belongs.",
        ClientInstallRefusal.LibraryMismatch => "The unpacked Steam client library does not match its pin.",
        ClientInstallRefusal.ListMismatch => "The files of the Steam client build do not match their pinned list.",
        ClientInstallRefusal.StorageFailed => "A file could not be read or written.",
        _ => "The Steam client build was refused.",
    };

    // A line for each entry that refuses the build, and one for how many more there are.
    internal static IReadOnlyList<string> DescribeEntries(IReadOnlyList<ClientEntryProblem> problems)
    {
        var lines = problems.Take(MaxNamed)
            .Select(problem => $"- {WhatIsWrong(problem.Refusal)}, in {problem.Package}: {Printable(problem.Entry)}")
            .ToList();
        if (problems.Count > MaxNamed)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"- and {problems.Count - MaxNamed} more"));
        }

        return lines;
    }

    // A line for each file that has the library's name.
    internal static IEnumerable<string> DescribeLibraries(IEnumerable<(string Package, string Path)> files) =>
        files.Take(MaxNamed).Select(file => $"- a file with the library's name, in {file.Package}: {Printable(file.Path)}");

    private static string WhatIsWrong(ClientInstallRefusal refusal) => refusal switch
    {
        ClientInstallRefusal.UnsafeName => "a name that is not allowed",
        ClientInstallRefusal.NameClash => "another file or folder has this name",
        ClientInstallRefusal.SpecialFile => "a link or another special file",
        ClientInstallRefusal.EntryUnreadable => "encrypted, or packed in a way that cannot be read",
        ClientInstallRefusal.DamagedEntry => "damaged",
        ClientInstallRefusal.TooLarge => "too large, or in too many folders",
        _ => "refused",
    };

    // The name on one line, whatever the package holds.
    private static string Printable(string name)
    {
        var text = string.Concat(name.Take(MaxNameLength).Select(character =>
            char.IsControl(character) || char.IsSurrogate(character) || character is '\u2028' or '\u2029' ? '?' : character));
        return name.Length > MaxNameLength ? text + "..." : text;
    }
}
