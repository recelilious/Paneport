// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Core.Launch;

// Makes one program of the launch options that Steam names, or none with the reason (C-0008
// section 5). It never picks among several by itself and passes no argument. It is pure: the files
// that are installed come in as a list.
internal static class SteamProgramRule
{
    private const string DefaultType = "default";
    private const string OrdinaryType = "none";
    private const string Wide = "64";
    private const string Narrow = "32";

    // Without installed, the program and its folder are judged by their words alone and keep the
    // option's spelling.
    internal static SteamProgramChoice Choose(IReadOnlyList<SteamLaunchOption> options, SteamInstalledPaths? installed)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Count == 0)
        {
            return None(SteamProgramProblem.NoLaunchOption);
        }

        var counting = options.Where(Counts).ToList();
        if (counting.Count == 0)
        {
            return None(SteamProgramProblem.NoOptionCounts);
        }

        if (counting.Any(static option => option.OtherConditions.Count > 0
            || !(string.IsNullOrEmpty(option.Architecture) || option.Architecture is Wide or Narrow)))
        {
            return None(SteamProgramProblem.UnknownCondition);
        }

        if (counting.Any(static option => option.Architecture == Wide))
        {
            counting.RemoveAll(static option => option.Architecture == Narrow);
        }

        // Options that start the same count once, and are the default when one of them says so.
        var distinct = counting
            .GroupBy(static option => (Fold(option.Executable), option.Arguments?.Trim() ?? string.Empty, Fold(option.WorkingDirectory?.TrimEnd('\\', '/'))))
            .Select(static same => (Option: same.First(), IsDefault: same.Any(static option => Is(option.Type, DefaultType))))
            .ToList();
        var defaults = distinct.Where(static one => one.IsDefault).ToList();
        return defaults.Count == 1 ? Check(defaults[0].Option, installed)
            : distinct.Count == 1 ? Check(distinct[0].Option, installed)
            : None(SteamProgramProblem.SeveralOptions);
    }

    // The path that the text of an option names, with '/' between the parts, when it is a plain
    // relative one by the rules that a manifest's paths follow.
    internal static bool TryPath(string? text, out string path)
    {
        path = string.Empty;
        return text is not null && InstallPath.TryParse(text, out path);
    }

    // Two paths are one when they differ only in the separator, the letter case or the Unicode
    // form, as in an install (library-and-downloads.md section 9).
    internal static string Fold(string? path)
    {
        if (path is null)
        {
            return string.Empty;
        }

        var joined = path.Replace('\\', '/');
        try
        {
            return joined.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            // A lone surrogate, which no installed file has in its name.
            return joined.ToUpperInvariant();
        }
    }

    // For Windows or for every system, of the ordinary type, and not for a beta or a DLC.
    private static bool Counts(SteamLaunchOption option) =>
        (string.IsNullOrWhiteSpace(option.OsList)
            || option.OsList.Split(',', StringSplitOptions.TrimEntries).Contains("windows", StringComparer.OrdinalIgnoreCase))
        && (string.IsNullOrEmpty(option.Type) || Is(option.Type, DefaultType) || Is(option.Type, OrdinaryType))
        && string.IsNullOrEmpty(option.BetaKey)
        && string.IsNullOrEmpty(option.OwnsDlc);

    private static SteamProgramChoice Check(SteamLaunchOption option, SteamInstalledPaths? installed)
    {
        if (!string.IsNullOrWhiteSpace(option.Arguments))
        {
            return None(SteamProgramProblem.HasArguments);
        }

        if (string.IsNullOrWhiteSpace(option.Executable))
        {
            return None(SteamProgramProblem.NoExecutable);
        }

        if (!TryPath(option.Executable, out var program))
        {
            return None(SteamProgramProblem.NotAPlainPath);
        }

        if (!program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return None(SteamProgramProblem.NotAnExe);
        }

        if (installed is not null)
        {
            var fitting = installed.Files.Where(file => Fold(file) == Fold(program)).Take(2).ToList();
            if (fitting.Count != 1)
            {
                return None(fitting.Count == 0 ? SteamProgramProblem.NotInstalled : SteamProgramProblem.SeveralFiles);
            }

            program = fitting[0];
        }

        // Without a working folder the program starts in its own.
        if (string.IsNullOrEmpty(option.WorkingDirectory))
        {
            var cut = program.LastIndexOf('/');
            return new SteamProgramChoice(new SteamProgram(program, cut < 0 ? string.Empty : program[..cut]), null);
        }

        if (!TryPath(option.WorkingDirectory.TrimEnd('\\', '/'), out var folder))
        {
            return None(SteamProgramProblem.BadWorkingFolder);
        }

        if (installed is not null)
        {
            var fitting = installed.Folders.Where(one => Fold(one) == Fold(folder)).Take(2).ToList();
            if (fitting.Count != 1)
            {
                return None(SteamProgramProblem.BadWorkingFolder);
            }

            folder = fitting[0];
        }

        return new SteamProgramChoice(new SteamProgram(program, folder), null);
    }

    private static bool Is(string? value, string word) => string.Equals(value, word, StringComparison.OrdinalIgnoreCase);

    private static SteamProgramChoice None(SteamProgramProblem problem) => new(null, problem);
}
