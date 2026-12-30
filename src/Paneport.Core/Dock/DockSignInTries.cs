// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Downloads;
using Paneport.Core.Storage;

namespace Paneport.Core.Dock;

// When the third round may run again (docs/design/dock-host.md section 10). The limits are all
// ours, since Steam publishes none. They are kept in runtime/dock-try/sign-in-tries.txt, one line
// for each try:
//
//   <UTC time> <step> <exit code | begun | none> <result number | none | unknown> <build>
//
// The step is sign-in, licenses-u1 or licenses-answer. The line is written before Paneport signs
// off, with "begun", so that a crash counts as a try, and settled after the program ended. No value
// of the account is in it. A Windows program can write to the file and the clock can be turned
// back, so this is no lock: it keeps the person who holds the phone from repeating a sign-in by
// mistake.
internal sealed partial class DockSignInTries(string containerRoot, TimeProvider time)
{
    public const string SignIn = "sign-in";
    public const string LicensesAfterU1 = "licenses-u1";
    public const string LicensesAfterAnswer = "licenses-answer";

    public const string Begun = "begun";
    public const string None = "none";
    private const string Unknown = "unknown";

    internal const int MaxLines = 20;
    internal const int MaxBytes = 4096;

    private const int MaxInADay = 3;
    private const int CountedInARowThatStop = 2;

    public static readonly TimeSpan Between = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan AfterSteamsNo = TimeSpan.FromHours(1);
    public static readonly TimeSpan AfterTooMany = TimeSpan.FromHours(24);
    public static readonly TimeSpan Day = TimeSpan.FromHours(24);

    public string Path { get; } =
        System.IO.Path.Combine(StorageLayout.PathOf(containerRoot, StorageLayout.Runtime), "dock-try", "sign-in-tries.txt");

    // What the tries say of the next one of this candidate. signInPassed says that step "sign-in"
    // has passed with it, after which a "licenses" that failed with the token overwritten early
    // says nothing of the token.
    public DockTriesAllowed Allowed(string build, bool signInPassed)
    {
        var now = time.GetUtcNow();
        var tries = Read(build, now);
        var next = DateTimeOffset.MinValue;
        void wait(DateTimeOffset from, TimeSpan pause) => next = from + pause > next ? from + pause : next;

        var lookFirst = false;
        if (tries is [.., var last])
        {
            wait(last.Time, Between);
            var kind = DockSteamResult.KindOf(last.ResultNumber);
            var saidNo = last.Result != None || last.Code == Number((int)DockExitCode.SignIn);
            if (saidNo && kind is not (DockSteamResultKind.Connection or DockSteamResultKind.Elsewhere))
            {
                wait(last.Time, AfterSteamsNo);
            }

            // A try that did not end as planned can have left the client signed in.
            if (EndedBadly(last))
            {
                wait(last.Time, AfterSteamsNo);
                lookFirst = true;
            }
        }

        var today = tries.Where(one => one.Time > now - Day).ToList();
        if (today.Count >= MaxInADay)
        {
            wait(today[^MaxInADay].Time, Day);
        }

        foreach (var one in tries.Where(one => DockSteamResult.KindOf(one.ResultNumber) == DockSteamResultKind.TooMany))
        {
            wait(one.Time, AfterTooMany);
        }

        return new DockTriesAllowed(next > now ? next : null, CountedInARow(tries, build, signInPassed) >= CountedInARowThatStop, lookFirst);
    }

    // T7 overwrites the token right after U1 until such a try of this candidate failed at the
    // sign-in, since a library that only keeps the texts' addresses fails every time that way.
    public bool OverwritesAfterTheAnswer(string build) =>
        Read(build, time.GetUtcNow()).Any(one => one.Build == build && one.Step == LicensesAfterU1
            && (one.Code == Number((int)DockExitCode.SignIn) || one.Code == Number((int)DockExitCode.SignInTimeout)));

    // Notes a try that is about to sign in. False when it could not be written, after which nothing
    // may sign in.
    public bool Begin(string step, string build)
    {
        var now = time.GetUtcNow();
        return Write([.. Read(build, now), new Try(now, step, Begun, None, build)]);
    }

    // Says how the try that began last ended. code is the program's exit code, or null when it gave
    // none; started says whether the program was started at all.
    public void Settle(string build, long? code, bool started, DockSteamResult steam)
    {
        var tries = Read(build, time.GetUtcNow()).ToList();
        if (tries is not [.., { Code: Begun } last] || last.Build != build)
        {
            return;
        }

        var result = !steam.IsFromSteam ? None
            : steam.Result is { } number ? Number(number)
            : Unknown;

        // A program that started and ended without a code is taken for one that hung or crashed. What Steam said
        // before that stays all the same.
        var ended = code is { } own ? Number(own) : started ? Begun : None;
        tries[^1] = last with { Code = ended, Result = result };
        Write(tries);
    }

    private static bool EndedBadly(Try one) =>
        one.Code is Begun
        || one.Code == Number(DockTryTexts.Timeout)
        || one.Result == Unknown
        || (long.TryParse(one.Code, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var code)
            && code != 0 && code != DockSecondRoundTexts.Answer && !DockTryTexts.IsOwnExit(code));

    // How many of the last tries Steam refused for the account, the token or too many tries. A
    // whole round ends the row, and every other try leaves it as it is.
    private static int CountedInARow(IReadOnlyList<Try> tries, string build, bool signInPassed)
    {
        var count = 0;
        foreach (var one in tries.Reverse().Where(one => one.Build == build))
        {
            if (one.Code == Number(DockTryTexts.Done))
            {
                break;
            }

            if (DockSteamResult.KindOf(one.ResultNumber) is DockSteamResultKind.Refused or DockSteamResultKind.SteamGuard
                    or DockSteamResultKind.TooMany
                && !(signInPassed && one.Step == LicensesAfterU1))
            {
                count++;
            }
        }

        return count;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    // A file that cannot be read counts as one try, just now. It is written anew, so that the pause
    // ends.
    private IReadOnlyList<Try> Read(string build, DateTimeOffset now)
    {
        try
        {
            if (!SafeTree.IsLink(Path) && !Directory.Exists(Path))
            {
                if (!File.Exists(Path))
                {
                    return [];
                }

                if (Parse() is { } tries)
                {
                    return tries;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        IReadOnlyList<Try> instead = [new Try(now, SignIn, None, None, build)];
        Write(instead);
        return instead;
    }

    private List<Try>? Parse()
    {
        using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bytes = new byte[MaxBytes + 1];
        var count = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        var text = Encoding.Latin1.GetString(bytes, 0, count);
        if (count is 0 or > MaxBytes || !text.EndsWith('\n'))
        {
            return null;
        }

        var tries = new List<Try>();
        foreach (var line in text[..^1].Split('\n'))
        {
            if (Form().Match(line) is not { Success: true } match
                || !DateTimeOffset.TryParseExact(
                    match.Groups["time"].Value, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
            {
                return null;
            }

            tries.Add(new Try(at, match.Groups["step"].Value, match.Groups["code"].Value, match.Groups["result"].Value, match.Groups["build"].Value));
        }

        return tries;
    }

    private bool Write(IReadOnlyList<Try> tries)
    {
        var text = new StringBuilder();
        foreach (var one in tries.TakeLast(MaxLines))
        {
            text.Append(CultureInfo.InvariantCulture, $"{one.Time.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'} {one.Step} {one.Code} {one.Result} {one.Build}\n");
        }

        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var unfinished = Path + ".new";

            // Whatever a Windows program may have put under one of the two names goes as itself.
            SafeTree.DeleteTree(unfinished);
            File.WriteAllText(unfinished, text.ToString());
            if (SafeTree.IsLink(Path) || Directory.Exists(Path))
            {
                SafeTree.DeleteTree(Path);
            }

            // In one step, so that the tries are never gone, whenever the app ends.
            File.Move(unfinished, Path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record Try(DateTimeOffset Time, string Step, string Code, string Result, string Build)
    {
        public int? ResultNumber => int.TryParse(Result, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    [GeneratedRegex(
        @"\A(?<time>[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z) (?<step>sign-in|licenses-u1|licenses-answer) (?<code>begun|none|-?[0-9]{1,19}) (?<result>none|unknown|[0-9]{1,3}) (?<build>[A-Za-z0-9._-]{1,128})\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Form();
}

// What the tries allow: null when one may run now, and else the moment from which one may; whether
// none may for this candidate; and whether the last one ended in a way that somebody has to look at
// first.
internal readonly record struct DockTriesAllowed(DateTimeOffset? From, bool IsStopped, bool LookFirst);
