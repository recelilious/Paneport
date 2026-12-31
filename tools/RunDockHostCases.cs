#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Runs the Dock host's cases of tests/runtime/cases (dockhost*.json) natively on Windows, without
// Wine, over the programs that eng/mac/build-dockhost.sh built, and compares their output and exit
// codes as the harness of tests/runtime does. It adds what the harness cannot say: that no output
// holds the name, the tokens or the made-up account's ID of the tests, that the program that ships
// writes nothing to either stream, how a run ends when the client's library faults, what overwrites
// the token then, and that every line of the reports of --try, --second-round and --third-round has
// the form of docs/design/dock-host.md sections 7.5 to 7.7. Of the faults that --try and
// --second-round report it plays the ones that end a process, and more of them than a report takes.
// src/guest/dockhost/README.md describes it.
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
string[] secrets = [.. Regex.Matches(header, "#define PP_STUB_(?:NAME|TOKEN) \"([^\"]+)\"").Select(match => match.Groups[1].Value)];
if (secrets.Length != 2)
{
    Console.Error.WriteLine("stub_scenario.h does not name both a name and a token.");
    return 2;
}

// The token of the third round is a made-up one, which tests/win32/dockhost/stub_token.h builds at run time so
// that neither it nor its ID stands in the source. The same rule gives what no output may hold: the ID, also
// as hexadecimal digits, and each part of the token.
var accountNumber = Regex.Match(File.ReadAllText("tests/win32/dockhost/stub_token.h"), "#define PP_STUB_ACCOUNT_NUMBER 0x([0-9A-F]{8})U").Groups[1].Value;
if (accountNumber.Length == 0)
{
    Console.Error.WriteLine("stub_token.h does not name the number of the made-up account.");
    return 2;
}
var account = (0x01100001UL << 32) | Convert.ToUInt64(accountNumber, 16);
secrets = [.. secrets, $"{account}", accountNumber, .. new[] { "{\"typ\":\"none\"}", $"{{\"sub\":\"{account}\"}}", "paneport-test-signature" }.Select(base64UrlOf)];

// The three grammars of the reports, from the one place that also the app's side is built from.
Dictionary<string, Form> forms = [];
foreach (Match match in Regex.Matches(File.ReadAllText("docs/design/dock-host.md"), @"^\^dock-try: \((version [0-9]+)\|.*\$(?=\r?$)", RegexOptions.Multiline))
{
    var (facts, maxLines) = match.Groups[1].Value switch
    {
        "version 1" => (factsOfFirstRound(), 160),
        "version 2" => (factsOfSecondRound(), 240),
        _ => (factsOfThirdRound(), 320),
    };
    forms.Add(match.Groups[1].Value, new(new Regex(match.Value[..^1] + @"\z", RegexOptions.CultureInvariant), facts, maxLines));
}

if (!forms.Keys.Order(StringComparer.Ordinal).SequenceEqual(["version 1", "version 2", "version 3"], StringComparer.Ordinal))
{
    Console.Error.WriteLine("dock-host.md sections 7.5 to 7.7 do not hold one expression each for the lines of a report.");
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
    if (test.TryGetProperty("steam_token", out _) || test.TryGetProperty("dock_host", out _))
    {
        // Only the Wine fork's ntdll has the token's export and the event of the session's end, and only the
        // harness has a session with a Dock host.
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
        File.WriteAllText(path, string.Concat(lines.Select(line => expectationOf(line) + "\n")));
    }

    var problems = new List<string>();
    var expected = File.Exists(path) ? File.ReadAllLines(path) : ["the expected output does not exist"];
    if (lines.Length != expected.Length || !lines.Zip(expected).All(pair => matches(pair.First, pair.Second)))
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

    // A file that is what --library says goes to Windows, which refuses it, since it is no library. The
    // device test build never asks for the token: without the export it would end with 77.
    const string NoLibrary = "no library";
    var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(NoLibrary)));
    var otherHash = Convert.ToHexStringLower(SHA256.HashData([]));
    string[] seen = [$"dock-try: library-size {NoLibrary.Length}", $"dock-try: library-sha256 {hash}"];
    tryNoLibrary("the device test build hands a checked file to Windows and names the modules", hash, 68,
        [.. seen, "dock-try: module dockhost_try.exe", "dock-try: module ntdll.dll", "dock-try: export-x1 unknown"]);
    tryNoLibrary("the device test build says what an unknown library is", otherHash, 67,
        [.. seen, "dock-try: modules unknown", "dock-try: threads-after unknown"]);

    void tryNoLibrary(string what, string expectedHash, int code, string[] wantedLines)
    {
        var tried = runProgram("dockhost_try.exe",
            ["--try", "--client", HarnessFolder + @"\client", "--library", $"{NoLibrary.Length}:{expectedHash}"], [], 120, NoLibrary);
        var found = linesOf(tried.Output);
        var problems = wantedLines.Append($"dock-try: exit {code}").Where(line => !found.Contains(line)).Select(line => $"no line \"{line}\"").ToList();
        if (tried.ExitCode != code || tried.Errors.Length > 0)
        {
            problems.Add($"code {tried.ExitCode}, or something on the standard error");
        }
        if (found.Any(line => !line.StartsWith("dock-try: ", StringComparison.Ordinal)))
        {
            problems.Add("a line without the mark");
        }
        report("native: " + what, tried, problems);
    }

    const int Fault = unchecked((int)0xC0000005);
    string[] overwritten =
    [
        "test: the token is there when a fault arrives: pass",
        "test: the guard overwrites it and passes the fault on: pass",
    ];
    playNatively("a fault in the sign-in call", "sign_in_faults", Fault, overwritten);
    playNatively("a fault in another thread during the sign-in call", "sign_in_faults_in_thread", Fault, overwritten);
    playNatively("a fault after the sign-in", "license_crashes", Fault, overwritten[1..]);
    // The stub raises these itself, so the report has the function that raised them and not what was wanted.
    const string Raised = @"~ dock-try: fault 3221225477 other KERNELBASE\.dll [0-9]+";
    string[] first = ["--try", "--library", "stub"];
    playNatively("a fault in the last call of --try keeps the lines before it", "close_faults", Fault,
        ["dock-try: step close", "dock-try: guard passed", "stub: close, on the object: pass, with zeros: pass",
            Raised, "test: the token is there when a fault arrives: fail", overwritten[1]], first);
    // The last lines of a report without an end are what was called last and the fault of it.
    string[] second = ["--second-round", "--library", "stub", "--build", "1700000001"];
    playNatively("a fault in a call of the second round keeps the lines before it", "u22_faults", Fault,
        ["dock-try: call u22", "stub: u22, on the object: pass, with zeros: pass",
            Raised, "test: the token is there when a fault arrives: fail", overwritten[1]], second);
    playNatively("a fault in X2 of the second round", "x2_faults", Fault,
        ["dock-try: call x2", "stub: x2, on the object: pass, with zeros: pass",
            Raised, "test: the token is there when a fault arrives: fail", overwritten[1]], second);
    const string CallOfNothing = @"~ dock-try: fault 3221225477 run-low dock_stub\.dll [0-9]+";
    playNatively("a call through a null pointer in --try names the library that made it", "close_calls_nothing", Fault,
        ["stub: close, on the object: pass, with zeros: pass",
            CallOfNothing, "test: the token is there when a fault arrives: fail", overwritten[1]], first);
    playNatively("a call through a null pointer in the second round", "close_calls_nothing", Fault,
        ["dock-try: call c1", "stub: close, on the object: pass, with zeros: pass",
            CallOfNothing, "test: the token is there when a fault arrives: fail", overwritten[1]], second);
    // The library's function jumps away at once, so the address on the stack is the program's own.
    playNatively("a call that ends nowhere names the program that made it", "close_jumps_nowhere", Fault,
        ["dock-try: guard passed", @"~ dock-try: fault 3221225477 run-low dockhost_test\.exe [0-9]+",
            "test: the token is there when a fault arrives: fail", overwritten[1]], first);
    const int Overflow = unchecked((int)0xC00000FD);
    playNatively("a stack overflow is reported on what is left of the stack", "close_overflows", Overflow,
        ["stub: close, on the object: pass, with zeros: pass", @"~ dock-try: fault 3221225725 other dock_stub\.dll [0-9]+",
            "test: the token is there when a fault arrives: fail", overwritten[1]], first);
    // The stub handles ten faults itself, among exceptions that are none. The report takes the first eight, and one
    // line for the first of them, which happens nine times.
    playHandled("a report takes eight faults that the library handles, and the round goes on", "close_faults_handled",
        [
            @"3221225477 write-low dock_stub\.dll [0-9]+",
            @"3221225477 read dock_stub\.dll [0-9]+",
            @"3221225477 write dock_stub\.dll [0-9]+",
            @"3221225477 run dock_stub\.dll [0-9]+",
            @"3221225477 run-low dock_stub\.dll [0-9]+",
            "3221225477 read-low none 0",
            @"2147483651 other dock_stub\.dll [0-9]+",
            @"2147483904 other KERNELBASE\.dll [0-9]+",
        ], first);
    // The third round. Its hanging calls are cases, but a fault's status is none of their exit codes. The token is
    // in the buffer while U1 and U2 run, unless it was to be overwritten right after U1, and it is gone before U10
    // and U19.
    string[] signIn = ["--third-round", "sign-in", "--library", "stub", "--build", "1700000001"];
    string[] licenses = ["--third-round", "licenses", "--wipe", "after-u1", "--library", "stub", "--build", "1700000001"];
    playFault("u1", signIn, "pass");
    playFault("u2", signIn, "pass");
    playFault("u2", licenses, "fail");
    playFault("u10", licenses, "fail");
    playFault("u19", signIn, "fail");

    void playFault(string id, string[] mode, string tokenIsThere)
    {
        playNatively($"a fault in {id.ToUpperInvariant()} of the third round in the mode {mode[1]} keeps the lines before it", id + "_faults", Fault,
            [$"dock-try: call {id}", $"stub: {id}, on the object: pass, with zeros: pass",
                $"test: the token is there when a fault arrives: {tokenIsThere}", overwritten[1]], mode);
    }

    // The harness always reads, so only here does nobody. The limit is 4 s and the end may take 3 s more.
    playUnread("a library that hangs in a write that nobody reads", "output_filled");
    playUnread("a report that hangs in a line that nobody reads", "output_filled_aside");
    playNatively("the loader's last call after an ExitProcess in the sign-in call", "sign_in_exits_late", 9,
        ["test: the loader's last call overwrites the token: pass"]);
}

Console.WriteLine($"{ran - failures} of {ran} cases passed, {skipped} skipped.");
return failures == 0 ? 0 : 1;

// Plays a scenario that no case of the harness can: a fault's status does not fit into its exit
// codes, and Wine does not make the loader's last call. The run has to end with these lines.
void playNatively(string what, string scenario, int code, string[] last, params string[] arguments)
{
    string[] mode = arguments.Length > 0 ? arguments : ["--app", "4000000000"];
    var run = runProgram("dockhost_test.exe", [.. mode, "--client", HarnessFolder + @"\client"],
        new() { ["PANEPORT_DOCK_SCENARIO"] = scenario }, 120);
    var problems = new List<string>();
    if (run.ExitCode != code)
    {
        problems.Add($"the exit code is {run.ExitCode}");
    }
    var end = linesOf(run.Output).TakeLast(last.Length).ToArray();
    if (end.Length != last.Length || !end.Zip(last).All(pair => matches(pair.First, pair.Second.StartsWith("~ ", StringComparison.Ordinal) ? pair.Second : "= " + pair.Second)))
    {
        problems.Add("the last lines differ");
    }
    report("native: " + what, run, problems);
}

// Plays a scenario whose faults the library handles itself, so that the round goes on to its end. The report
// has to hold these faults in this order and no other one.
void playHandled(string what, string scenario, string[] faults, string[] mode)
{
    var run = runProgram("dockhost_test.exe", [.. mode, "--client", HarnessFolder + @"\client"],
        new() { ["PANEPORT_DOCK_SCENARIO"] = scenario }, 120);
    var problems = new List<string>();
    if (run.ExitCode != 81)
    {
        problems.Add($"the exit code is {run.ExitCode}");
    }
    var lines = linesOf(run.Output);
    var found = lines.Where(line => line.StartsWith("dock-try: fault ", StringComparison.Ordinal)).ToArray();
    if (found.Length != faults.Length || !found.Zip(faults).All(pair => matches(pair.First, "~ dock-try: fault " + pair.Second)))
    {
        problems.Add("the faults differ");
    }
    if (!lines.Contains("dock-try: exit 81"))
    {
        problems.Add("the report has no end");
    }
    report("native: " + what, run, problems);
}

// Plays a scenario of --try and reads its output only when the process is gone. The library fills the
// output, so no line follows, and the limit has to end the process all the same.
void playUnread(string what, string scenario)
{
    var run = runProgram("dockhost_test.exe", ["--try", "--library", "stub", "--client", HarnessFolder + @"\client"],
        new() { ["PANEPORT_DOCK_SCENARIO"] = scenario }, 30, read: false);
    var problems = new List<string>();
    if (run.ExitCode != 82)
    {
        problems.Add($"the exit code is {run.ExitCode}");
    }
    var lines = linesOf(run.Output);
    if (!lines.Contains("dock-try: guard passed") || !lines[^1].StartsWith("....", StringComparison.Ordinal))
    {
        problems.Add("the output does not hold the lines before the library filled it, or it holds later ones");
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
    if (secrets.Any(secret => run.Output.Contains(secret, StringComparison.Ordinal) || run.Errors.Contains(secret, StringComparison.Ordinal)))
    {
        problems.Add("an output holds the name, a token or the account's ID");
    }
    problems.AddRange(problemsOfReport(linesOf(run.Output), run.Arguments));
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

// A line as an expected output holds it: values that differ from run to run or from build to build
// become patterns of the harness.
static string expectationOf(string line)
{
    // The error of the loader is the system's, and the offset of a fault the build's.
    var reason = Regex.Match(line, "^(dock-try: (?:loader-error|fault [0-9]+ [a-z-]+ ([A-Za-z0-9._+-]+))) ([0-9]+)$");
    if (reason.Success && reason.Groups[2].Value != "none")
    {
        return $"~ {reason.Groups[1].Value.Replace(".", @"\.", StringComparison.Ordinal)} [0-9]+";
    }

    var match = Regex.Match(line, "^(dock-try: (?:library-size|library-sha256|time-[a-z-]+|threads-[a-z]+|modules)) [0-9a-f]+$");
    if (!match.Success)
    {
        return "= " + line;
    }

    var start = match.Groups[1].Value;
    var value = start.EndsWith("sha256", StringComparison.Ordinal) ? "[0-9a-f]{64}"
        // The test build waits for 200 ms.
        : start.EndsWith("time-wait", StringComparison.Ordinal) ? "[0-9]{3,}"
        : "[0-9]+";
    return $"~ {start} {value}";
}

static bool matches(string line, string expected) => expected.StartsWith("~ ", StringComparison.Ordinal)
    ? Regex.IsMatch(line, $"^(?:{expected[2..]})\\z", RegexOptions.CultureInvariant)
    : "= " + line == expected;

static string[] factsOfFirstRound() =>
[
    "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code", "guard", "close-byte",
    "time-library", "time-exports", "time-object", "time-close", "time-wait", "threads-before", "threads-after", "modules",
];

static string[] factsOfSecondRound() =>
[
    "library-size", "library-sha256", "export-x1", "export-x2", "export-x3", "object", "failure-code",
    "guard-x1", "guard-c3", "guard-c4", "guard-c5", "guard-c6", "guard-c7",
    "answer-c2", "answer-c10", "answer-c11", "answer-c1-open", "answer-c3", "answer-c4", "answer-c5", "answer-c6", "answer-c7",
    "answer-x2", "answer-b1", "answer-sizes", "answer-h4", "answer-h5", "answer-u3", "answer-u4", "answer-u15", "answer-u16",
    "answer-u20", "answer-u22", "answer-a2", "answer-a3", "answer-c13", "answer-c1-closed",
    "value-h5", "value-u4", "value-u5", "value-u16", "value-a2", "length-a3",
    "events", "events-known", "events-own-user", "events-e1", "events-e2", "events-e3", "size-event", "ended-at", "shutdown",
    "time-library", "time-exports", "time-object", "time-session", "time-interfaces", "time-events", "time-answers", "time-shutdown",
    "threads-before", "threads-after", "modules",
];

// Everything of the second round, and what comes after the sign-in.
static string[] factsOfThirdRound() =>
[
    .. factsOfSecondRound(), "mode", "token", "token-wiped", "events-dropped",
    "answer-x2-in", "answer-b1-in", "answer-sizes-in", "size-event-in", "answer-u2", "value-u2",
    "refusal", "refusal-result", "refusal-retries", "e5-seen", "answer-e5", "value-u6",
    "answer-u3-in", "answer-u4-in", "value-u4-in", "value-u5-in", "value-u7", "value-a13", "later-end",
    "licenses-rest", "answer-i2", "answer-u10-known", "answer-u10-other", "answer-u11", "answer-u11-known", "answer-u10-list",
    "answer-a1", "layout-a1", "sign-off", "answer-u3-off", "answer-u4-off", "value-u4-off",
    "time-token", "time-sign-in", "time-signed-in", "time-licenses", "time-sign-off",
];

static string base64UrlOf(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

// Checks the lines of a report against its grammar in docs/design/dock-host.md sections 7.5 to 7.7: the form
// of each, the limits, every fact once and in front of the exit code, which comes last. The first line has
// to name the version of the mode.
List<string> problemsOfReport(string[] output, string[] arguments)
{
    const string Mark = "dock-try: ";
    var problems = new List<string>();
    string[] lines = [.. output.Where(line => line.StartsWith(Mark, StringComparison.Ordinal))];
    if (lines.Length == 0)
    {
        return problems;
    }

    var version = arguments.Contains("--try") || !arguments.Any(argument => argument is "--second-round" or "--third-round") ? "version 1"
        : arguments.Contains("--second-round") ? "version 2" : "version 3";
    var form = forms[version];
    problems.AddRange(lines.Where(line => !form.Grammar.IsMatch(line)).Select(line => $"no form for \"{line}\""));
    if (lines[0] != Mark + version || lines.Length > form.MaxLines || lines.Any(line => line.Length + 1 > 128))
    {
        problems.Add("the report's first line or its limits");
    }

    // The two kinds of lines that are no facts: how often each may stand, and the ranges of its numbers.
    var errors = lines.Where(line => line.StartsWith(Mark + "loader-error ", StringComparison.Ordinal)).ToArray();
    var faults = lines.Where(line => line.StartsWith(Mark + "fault ", StringComparison.Ordinal)).ToArray();
    if (errors.Length > 1 || faults.Length > 8)
    {
        problems.Add("too many errors of the loader or faults");
    }
    problems.AddRange(errors.Where(line => !isNumber(line.Split(' ')[^1])).Select(line => $"no number of 32 bits in \"{line}\""));
    problems.AddRange(faults
        .Where(line => line.Split(' ') is var words && words.Length == 6 &&
            (!isNumber(words[2]) || !isNumber(words[5]) || (words[4] == "none" && words[5] != "0")))
        .Select(line => $"a number out of its range in \"{line}\""));

    // A run that the library ended has no exit code and only the facts of before.
    var ended = lines[^1].StartsWith(Mark + "exit ", StringComparison.Ordinal);
    foreach (var fact in form.Facts)
    {
        var count = lines.Count(line => line.StartsWith($"{Mark}{fact} ", StringComparison.Ordinal));
        if (count > 1 || (ended && count == 0))
        {
            problems.Add($"the fact {fact} is there {count} times");
        }
    }

    return problems;
}

// A number of 32 bits without a sign or a leading zero.
static bool isNumber(string text) => uint.TryParse(text, out var number) && $"{number}" == text;

static string[] linesOf(string output) => output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

Result runProgram(string program, string[] arguments, Dictionary<string, string> environment, int seconds, string? library = null, bool read = true)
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
        var output = read ? process.StandardOutput.ReadToEndAsync() : null;
        var errors = process.StandardError.ReadToEndAsync();
        var ended = process.WaitForExit(TimeSpan.FromSeconds(seconds));
        if (!ended)
        {
            process.Kill();
        }
        process.WaitForExit();
        output ??= process.StandardOutput.ReadToEndAsync();
        return new Result(arguments, process.ExitCode, output.Result, errors.Result, !ended, watch.ElapsedMilliseconds);
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

internal sealed record Form(Regex Grammar, string[] Facts, int MaxLines);

internal sealed record Result(string[] Arguments, int ExitCode, string Output, string Errors, bool TimedOut, long Milliseconds);
