// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest;

// The test programs of tests/win32 that the flavor bundles as test-programs/ with their list of
// SHA-256 hashes (C-0009 section 4). The ios job checks that the list is the one of the files that
// the runtime job ran, and this check, made once for each launch, that the installed files still
// match the list. A program that does not match makes the whole list unusable.
internal sealed record TestPrograms(IReadOnlyList<GuestProgram> Programs, string? Problem)
{
    public const string SumsFile = "SHA256SUMS";
    public const string SampleFile = "console.exe";

    private const int HashLength = 64;

    // What each program is for, in the order of the page's list. A program that the list of hashes
    // names and this table lacks is shown after them, without a description.
    private static readonly (string File, string[] Arguments, string Description)[] s_known =
    [
        (SampleFile, [], "L4's sample program: a greeting, the CPU features, a checksum, exception handling and threads."),
        ("file_io.exe", [], "File operations on drive C:, the user name and the profile folder."),
        ("threads.exe", [], "Threads, events, clocks, and a thread suspended again and again."),
        ("cpu_features.exe", [], "What CPUID reports, compared with Windows."),
        ("checksum.exe", [], "The checksum of a fixed 64 MiB buffer, with its throughput."),
        ("seh.exe", [], "Structured exception handling, with vectored handlers."),
        ("shared_data.exe", [], "The shared user data at its fixed address, 0x7ffe0000."),
        ("pool.exe", ["requests"], "Requests for executable memory that the JIT code pool serves or refuses."),
        ("pool.exe", ["generated"], "40000 functions that the program generates itself, called in two passes."),
        ("memory.exe", [], "The physical memory that each Windows call reports, which the app derives from its memory limit."),
        ("tier.exe", [], "256 MiB committed, filled, read back and freed in blocks of 16 MiB."),
        ("window.exe", [], "The window of the display driver's cases. The console attaches no display, so L4 does not need it."),
        ("tone.exe", [], "The audio endpoints, then a 440 Hz tone of 2 seconds through WASAPI."),
        ("tone.exe", ["--xaudio2"], "The same tone through XAudio2."),
        ("tone.exe", ["--seconds", "30"], "A tone of 30 seconds, for a check of an interruption."),
    ];

    public GuestProgram? Sample => Programs.FirstOrDefault(program => program.File == SampleFile);

    // Reads and checks the folder. It never throws: the app starts with or without its programs.
    public static TestPrograms Read(string folder)
    {
        try
        {
            var sums = Path.Combine(folder, SumsFile);
            if (!File.Exists(sums))
            {
                return Unusable("This build has no Windows test programs.");
            }

            var files = new List<string>();
            foreach (var line in File.ReadAllLines(sums))
            {
                // A line is "<64 lowercase hexadecimal digits>  <name>", as shasum writes it.
                var name = line.Length > HashLength + 2 && line[HashLength] == ' ' && line[HashLength + 1] == ' '
                    ? line[(HashLength + 2)..]
                    : string.Empty;
                if (name.Length == 0 || name != Path.GetFileName(name) || files.Contains(name, StringComparer.Ordinal))
                {
                    return Unusable($"{SumsFile} is malformed.");
                }

                var path = Path.Combine(folder, name);
                if (!File.Exists(path))
                {
                    return Unusable($"{name} is missing.");
                }

                using var stream = File.OpenRead(path);
                if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), line[..HashLength], StringComparison.Ordinal))
                {
                    return Unusable($"{name} differs from its SHA-256 in {SumsFile}.");
                }

                files.Add(name);
            }

            var known = s_known
                .Where(entry => files.Contains(entry.File, StringComparer.Ordinal))
                .Select(entry => new GuestProgram(string.Join(' ', [entry.File, .. entry.Arguments]), entry.File, entry.Arguments, entry.Description));
            var others = files
                .Where(file => !s_known.Any(entry => entry.File == file))
                .Select(file => new GuestProgram(file, file, [], string.Empty));
            return new TestPrograms([.. known, .. others], files.Count == 0 ? $"{SumsFile} names no program." : null);
        }
        catch (Exception exception)
        {
            // Only the type: a message of the file system names the path.
            return Unusable($"The Windows test programs cannot be read ({exception.GetType().Name}).");
        }
    }

    private static TestPrograms Unusable(string problem) => new([], problem);
}
