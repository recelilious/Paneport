#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Runs the Dock host's cases of tests/runtime/cases (dockhost*.json) natively on Windows, without
// Wine, over the programs that eng/mac/build-dockhost.sh built, and compares their output and exit
// codes as the harness of tests/runtime does. It adds what the harness cannot say: that no output
// holds the token of the tests, that the program that ships writes nothing to either stream, how a
// run ends when the client's library faults, and what overwrites the token then. src/guest/dockhost/README.md describes it.
//
//   dotnet run tools/RunDockHostCases.cs                    every case
//   dotnet run tools/RunDockHostCases.cs -- <case> ...      the cases with these names
//   dotnet run tools/RunDockHostCases.cs -- --write         writes the expected outputs anew, for
//                                                           a review of the difference
//
// Each run gets a new folder below the system's temporary folder in place of C:\paneport-tests.
// Exit codes: 0 every case passed, 1 a case failed, 2 the cases could not run.

#:property PublishAot=false

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

const string HarnessFolder = @"C:\paneport-tests";

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("The cases run natively on Windows only; the runtime job runs them under Wine.");
    return 2;
}

var write = args.Contains("--write");
var names = args.Where(argument => argument != "--write").ToHashSet(StringComparer.Ordinal);
var wanted = names.ToHashSet(StringComparer.Ordinal);
if (names.Any(name => name.StartsWith('-')))
{
    Console.Error.WriteLine("usage: dotnet run tools/RunDockHostCases.cs [-- [--write] [<case> ...]]");
    return 2;
}

var programs = Path.GetFullPath("build/dockhost/x86_64");
var cases = Path.GetFullPath("tests/runtime/cases");
var expectedFolder = Path.GetFullPath("tests/runtime/expected");
if (!File.Exists(Path.Combine(programs, "dockhost_test.exe")) || !Directory.Exists(cases))
{
    Console.Error.WriteLine("Run eng/mac/build-dockhost.sh first, and this tool from the repository's root.");
    return 2;
}

var header = File.ReadAllText("tests/win32/dockhost/stub_scenario.h");
var token = Regex.Match(header, "#define PP_STUB_TOKEN \"([^\"]+)\"").Groups[1].Value;
if (token.Length == 0)
{
    Console.Error.WriteLine("stub_scenario.h names no token.");
    return 2;
}

var failures = 0;
var ran = 0;
var skipped = 0;

foreach (var file in Directory.EnumerateFiles(cases, "dockhost*.json").Order(StringComparer.Ordinal))
{
    var name = Path.GetFileNameWithoutExtension(file);
    if (wanted.Count > 0 && !wanted.Contains(name))
    {
        continue;
    }
    _ = names.Remove(name);

    using var document = JsonDocument.Parse(File.ReadAllText(file));
    var test = document.RootElement;
    if (test.TryGetProperty("steam_token", out _))
    {
        // Only the Wine fork's ntdll has the export that such a case is about.
        Console.WriteLine($"SKIP {name}: it needs a session of the native host");
        skipped++;
        continue;
    }

    var arguments = test.TryGetProperty("arguments", out var list)
        ? list.EnumerateArray().Select(item => item.GetString()!).ToArray()
        : [];
    var environment = test.TryGetProperty("environment", out var variables)
        ? variables.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.GetString()!)
        : [];
    var program = test.GetProperty("program").GetString()!;
    var run = runProgram(program, arguments, environment, test.GetProperty("timeout_seconds").GetInt32());

    var path = Path.Combine(expectedFolder, test.GetProperty("expected").GetString()!);
    var lines = linesOf(run.Output);
    if (write)
    {
        File.WriteAllText(path, string.Concat(lines.Select(line => $"= {line}\n")));
    }

    var problems = new List<string>();
    var expected = File.Exists(path) ? File.ReadAllLines(path) : ["the expected output does not exist"];
    if (!lines.Select(line => $"= {line}").SequenceEqual(expected, StringComparer.Ordinal))
    {
        problems.Add("the output differs");
    }
    if (run.ExitCode != test.GetProperty("exit_code").GetInt32())
    {
        problems.Add($"the exit code is {run.ExitCode}");
    }
    if (run.Errors.Length > 0)
    {
        problems.Add("something was written to the standard error");
    }
    report(name, run, problems);
}

if (names.Count > 0)
{
    Console.Error.WriteLine($"There is no case {string.Join(", ", names)}.");
    return 2;
}

if (ran > 1)
{
    // Windows' ntdll has no export for the token, so here the program that ships ends right after its
    // arguments. In a session of the app it would go on to the library.
    var silent = runProgram("dockhost.exe", ["--app", "4000000000", "--client", HarnessFolder + @"\client"], [], 120);
    report("native: the program that ships ends without the token's export", silent,
        silent is { ExitCode: 77, Output.Length: 0, Errors.Length: 0 } ? [] : [$"code {silent.ExitCode}, or it wrote text"]);

    // The device test build has no candidate yet, so it refuses also a library that is what --library
    // says, and it never asks for the token: without the export it would end with 77.
    const string NoLibrary = "no library";
    var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(NoLibrary)));
    var tried = runProgram("dockhost_try.exe",
        ["--try", "--client", HarnessFolder + @"\client", "--library", $"{NoLibrary.Length}:{hash}"], [], 120, NoLibrary);
    report("native: the device test build refuses a library without asking for the token", tried,
        tried is { ExitCode: 67, Output.Length: 0, Errors.Length: 0 } ? [] : [$"code {tried.ExitCode}, or it wrote text"]);

    const int Fault = unchecked((int)0xC0000005);
    string[] overwritten =
    [
        "test: the token is there when a fault arrives: pass",
        "test: the guard overwrites it and passes the fault on: pass",
    ];
    playNatively("a fault in the sign-in call", "sign_in_faults", Fault, overwritten);
    playNatively("a fault in another thread during the sign-in call", "sign_in_faults_in_thread", Fault, overwritten);
    playNatively("a fault after the sign-in", "license_crashes", Fault, overwritten[1..]);
    playNatively("the loader's last call after an ExitProcess in the sign-in call", "sign_in_exits_late", 9,
        ["test: the loader's last call overwrites the token: pass"]);
}

Console.WriteLine($"{ran - failures} of {ran} cases passed, {skipped} skipped.");
return failures == 0 ? 0 : 1;

// Plays a scenario that no case of the harness can: a fault's status does not fit into its exit
// codes, and Wine does not make the loader's last call. The run has to end with these lines.
void playNatively(string what, string scenario, int code, string[] last)
{
    var run = runProgram("dockhost_test.exe", ["--app", "4000000000", "--client", HarnessFolder + @"\client"],
        new() { ["PANEPORT_DOCK_SCENARIO"] = scenario }, 120);
    var problems = new List<string>();
    if (run.ExitCode != code)
    {
        problems.Add($"the exit code is {run.ExitCode}");
    }
    if (!linesOf(run.Output).TakeLast(last.Length).SequenceEqual(last, StringComparer.Ordinal))
    {
        problems.Add("the last lines differ");
    }
    report("native: " + what, run, problems);
}

void report(string name, Result run, List<string> problems)
{
    ran++;
    if (run.TimedOut)
    {
        problems.Add("the run timed out");
    }
    if (run.Output.Contains(token, StringComparison.Ordinal) || run.Errors.Contains(token, StringComparison.Ordinal))
    {
        problems.Add("an output holds the token");
    }
    if (problems.Count == 0)
    {
        Console.WriteLine($"PASS {name} (code {run.ExitCode}, {run.Milliseconds} ms)");
        return;
    }

    failures++;
    Console.WriteLine($"FAIL {name}: {string.Join("; ", problems)}");
    foreach (var line in linesOf(run.Output))
    {
        Console.WriteLine($"    {line}");
    }
}

static string[] linesOf(string output) => output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

Result runProgram(string program, string[] arguments, Dictionary<string, string> environment, int seconds, string? library = null)
{
    var folder = Directory.CreateTempSubdirectory("paneport-dockhost-").FullName;
    try
    {
        var copy = Path.Combine(folder, program);
        File.Copy(Path.Combine(programs, program), copy);
        if (library is not null)
        {
            Directory.CreateDirectory(Path.Combine(folder, "client"));
            File.WriteAllText(Path.Combine(folder, "client", "steamclient64.dll"), library);
        }
        var start = new ProcessStartInfo(copy)
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument.Replace(HarnessFolder, folder, StringComparison.Ordinal));
        }
        start.Environment.Remove("PANEPORT_DOCK_SCENARIO");
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        var watch = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        var ended = process.WaitForExit(TimeSpan.FromSeconds(seconds));
        if (!ended)
        {
            process.Kill();
        }
        process.WaitForExit();
        return new Result(process.ExitCode, output.Result, errors.Result, !ended, watch.ElapsedMilliseconds);
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

internal sealed record Result(int ExitCode, string Output, string Errors, bool TimedOut, long Milliseconds);
