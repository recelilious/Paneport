// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Steam;

namespace Paneport.Core.Saves;

// What of a prefix's registry and of three places of its drive C an export takes, beside what came with
// the prefix (docs/design/save-export.md section 9.6). The one place with the names of that table. A
// name covers itself and what lies below it, in any case of the letters.
internal static class PrefixSaveRules
{
    private const string Software = "Software";

    // Below Software, what 32-bit programs see as Software.
    private const string SecondView = "Wow6432Node";

    private const string Microsoft = "Microsoft";

    // The keys that stay, below Software.
    private static readonly string[] s_keys =
    [
        // File types and components that installers register.
        "Classes",

        // Lists and rules of Windows.
        "Clients", "Policies", "RegisteredApplications", "Registered Applications",

        // Wine's own settings.
        "Wine",

        // Names the account (C-0007 section 3).
        @"Valve\Steam",

        // What the installers of .NET, Visual C++, DirectX and XNA write.
        "dotnet", @"Microsoft\.NETFramework", @"Microsoft\NET Framework Setup", @"Microsoft\ASP.NET",
        @"Microsoft\Fusion", @"Microsoft\MSBuild", @"Microsoft\VisualStudio", @"Microsoft\DevDiv",
        @"Microsoft\DirectX", @"Microsoft\XNA", @"Microsoft\Updates",

        // What Wine writes for a program that keeps nothing: the list of DirectShow filters, what an
        // installer puts on record for the user, and the programs that want no error reports.
        @"Microsoft\ActiveMovie", @"Microsoft\Installer", @"Microsoft\PCHealth", @"Microsoft\Windows Error Reporting",

        // DXMT makes a key there whenever a 64-bit program draws, and NVIDIA's installers write there.
        "NVIDIA Corporation",

        // The certificates that Windows trusts. An import must never add one to another computer, so they
        // stand here although the template has both names.
        @"Microsoft\SystemCertificates", @"Microsoft\EnterpriseCertificates",

        // Windows' own branches, with the lists of installed programs and the data of installers.
        @"Microsoft\Windows", @"Microsoft\Windows NT",
    ];

    // The folders of ProgramData that stay.
    private static readonly string[] s_programData =
    [
        // Can hold a sign-in (C-0007 section 3).
        "Steam",

        // Copies of installers, the Start menu and data of .NET.
        "Package Cache", "Microsoft/Windows", "Microsoft/NetFramework",
    ];

    // The kinds of settings and saves that are taken of the files directly in C:\windows. Everything else
    // there is Windows' own.
    private static readonly string[] s_windowsKinds = [".ini", ".cfg", ".sav", ".dat"];

    // The folders of the user folder in which Windows keeps files by itself, such as the index of its
    // internet cache and the list of recent documents. The one for temporary files is not among them: some
    // games keep all their saves there.
    private static readonly string[] s_windowsInUserFolder =
        ["AppData/Local/Microsoft/Windows", "AppData/Roaming/Microsoft/Windows"];

    // The names that stand directly below Microsoft in the template's registry, in every file and both
    // views. Games of Microsoft keep keys there too, under names that the template lacks.
    internal static IReadOnlySet<string> WindowsNames(IEnumerable<RegistryAdditions?> templates)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in templates.SelectMany(template => template?.Sections ?? []))
        {
            if (BelowSoftware(section.Key) is { } key && Below(key, Microsoft, '\\') is { Length: > 0 } below)
            {
                names.Add(below.Split('\\')[0]);
            }
        }

        return names;
    }

    // Whether a key, as the registry file gives it, is one that an export takes.
    internal static bool TakesKey(string key, IReadOnlySet<string> windowsNames) =>
        BelowSoftware(key) is { } rest
        && !s_keys.Any(name => Below(rest, name, '\\') is not null)
        && (Below(rest, Microsoft, '\\') is not { Length: > 0 } below || !windowsNames.Contains(below.Split('\\')[0]));

    // Whether an export takes a file with this path relative to drive C, with '/' between its names.
    internal static bool TakesFile(string path)
    {
        if (Below(path, "windows", '/') is { } inWindows)
        {
            return !inWindows.Contains('/', StringComparison.Ordinal)
                && s_windowsKinds.Any(kind => inWindows.EndsWith(kind, StringComparison.OrdinalIgnoreCase));
        }

        if (Below(path, "ProgramData", '/') is { Length: > 0 } data)
        {
            return !s_programData.Any(folder => Below(data, folder, '/') is not null);
        }

        return Below(path, "users/Public", '/') is { Length: > 0 } shared && !ValveCacheTable.IsUserData(shared);
    }

    // Whether a program can have kept a file of the user folder, given with its path in that folder. The
    // others are copied with the folder, but a folder with nothing else holds no save.
    internal static bool CanBeKept(string path) =>
        !s_windowsInUserFolder.Any(folder => Below(path, folder, '/') is not null);

    // The key below Software, in either view, or null where it is not at or below Software.
    private static string? BelowSoftware(string key) =>
        Below(key, Software, '\\') is { } rest ? Below(rest, SecondView, '\\') ?? rest : null;

    // What follows a name in a path: empty for the name itself, null where the path is neither the name
    // nor below it.
    private static string? Below(string path, string name, char separator)
    {
        if (!path.StartsWith(name, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (path.Length == name.Length)
        {
            return string.Empty;
        }

        return path[name.Length] == separator ? path[(name.Length + 1)..] : null;
    }
}
