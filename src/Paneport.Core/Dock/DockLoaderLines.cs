// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;
using Paneport.Core.Hosting;

namespace Paneport.Core.Dock;

// What Wine's loader says on the app's descriptor 2 while the program of round 1 or 2 runs, for the record:
// which library is missing, whose start failed, which function is not there, and which library was loaded
// last. Its lines name files with their folders, which can hold the name of a person or a machine, so of a
// path only the file's name is kept, and only a plain one. UI thread.
internal sealed partial class DockLoaderLines
{
    internal const int MostKept = 40;

    private const string Unknown = "unknown";

    // A path as Wine writes it, such as L"C:\\folder\\name.dll", and the dots that say that Wine cut it.
    private const string WinePath = @"L""(?<path>(?:[^""\\]|\\.)*)""(?<cut>\.\.\.)?";

    // Each thing is kept once. All are remembered, so that the rest can be counted.
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<(string Said, bool WasAsked)> _kept = [];
    private string? _last;

    // Takes the lines of the host, of which only the captured ones count.
    public void OnLines(object? sender, IReadOnlyList<HostLogEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.IsCaptured)
            {
                Take(entry.Text[HostLogEntry.CapturedPrefix.Length..]);
            }
        }
    }

    // The lines of the record.
    public IEnumerable<string> Describe()
    {
        if (_seen.Count == 0 && _last is null)
        {
            yield return "What Wine's loader said: nothing";
            yield break;
        }

        yield return "What Wine's loader said:";
        foreach (var (said, _) in _kept)
        {
            yield return said;
        }

        if (_seen.Count > _kept.Count)
        {
            yield return FormattableString.Invariant($"- more of these: {_seen.Count - _kept.Count}");
        }

        if (_last is not null)
        {
            yield return "- last library loaded: " + _last;
        }
    }

    private void Take(string line)
    {
        // The one line without a thread's number.
        if (UnimplementedCall().Match(line) is { Success: true } call)
        {
            Keep($"- a function that is not there was called: {FunctionOf(call.Groups["function"].Value)}");
            return;
        }

        if (Message().Match(line) is not { Success: true } message)
        {
            return;
        }

        var text = message.Groups["text"].Value;
        if (NotFound().Match(text) is { Success: true } missing)
        {
            Keep($"- not found: {NameOf(missing.Groups["library"].Value)}, needed by {FileOf(missing)}");
        }
        else if (ImportNotLoaded().Match(text) is { Success: true } refused)
        {
            Keep($"- not loaded: {NameOf(refused.Groups["library"].Value)}, needed by {FileOf(refused)} (status {refused.Groups["status"].Value})");
        }
        else if (NotLoaded().Match(text) is { Success: true } failed)
        {
            Keep($"- not loaded: {FileOf(failed)} (status {failed.Groups["status"].Value})");
        }
        else if (StartFailed().Match(text) is { Success: true } start)
        {
            Keep($"- its start failed: {FileOf(start)}");
        }
        else if (NotImplemented().Match(text) is { Success: true } import)
        {
            Keep($"- function not there: {FunctionOf(import.Groups["function"].Value)}, needed by {FileOf(import)}");
        }
        else if (NoAddress().Match(text) is { Success: true } asked)
        {
            // Without a name the function was asked for by its ordinal.
            var function = asked.Groups["function"] is { Success: true } name
                ? "." + Plain(name.Value, PlainFunction())
                : $", ordinal {asked.Groups["ordinal"].Value}";
            Keep($"- function not there: {FileOf(asked)}{function}", wasAsked: true);
        }
        else if (Loaded().Match(text) is { Success: true } loaded)
        {
            _last = FileOf(loaded);
        }
    }

    // A program may ask for many functions that it can do without. When the places are full, the oldest of
    // those gives way to a line of another kind, which can say why a load failed.
    private void Keep(string said, bool wasAsked = false)
    {
        if (!_seen.Add(said))
        {
            return;
        }

        if (_kept.Count == MostKept)
        {
            var at = wasAsked ? -1 : _kept.FindIndex(kept => kept.WasAsked);
            if (at < 0)
            {
                return;
            }

            _kept.RemoveAt(at);
        }

        _kept.Add((said, wasAsked));
    }

    private static string Plain(string name, Regex form) => form.IsMatch(name) ? name : Unknown;

    // A library's name as an import table writes it, which should have no folder.
    private static string NameOf(string written) => Plain(written[(written.LastIndexOfAny(['\\', '/']) + 1)..], PlainName());

    // "x.dll.Function", whose last dot ends the library's name.
    private static string FunctionOf(string written)
    {
        var dot = written.LastIndexOf('.');
        return dot < 0 ? Unknown : $"{NameOf(written[..dot])}.{Plain(written[(dot + 1)..], PlainFunction())}";
    }

    // The name of the file of a path. In it "\\" is a backslash, and any other backslash begins the escape of a
    // character, which makes a name that is not plain. A path that Wine cut can end in a folder.
    private static string FileOf(Match match)
    {
        if (match.Groups["cut"].Success)
        {
            return Unknown;
        }

        var path = match.Groups["path"].Value;
        var start = 0;
        for (var at = 0; at < path.Length; at++)
        {
            if (path[at] == '/')
            {
                start = at + 1;
            }
            else if (path[at] == '\\')
            {
                at++;
                start = path[at] == '\\' ? at + 1 : start;
            }
        }

        return Plain(path[start..], PlainName());
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._+-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();

    // A function's name can be a decorated one of C++.
    [GeneratedRegex(@"\A[A-Za-z0-9._+?@$-]{1,128}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainFunction();

    // A thread's number, the class and channel of the message, and the function that wrote it, whose name can
    // differ from one Wine to the next.
    [GeneratedRegex(
        @"\A(?:[0-9a-f]{4,8}:)+(?:(?:err|warn):module|trace:loaddll):[A-Za-z0-9_]+ (?<text>.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Message();

    [GeneratedRegex(@"\Awine: Call from [0-9A-Fa-f]+ to unimplemented function (?<function>.+?), aborting", RegexOptions.CultureInvariant)]
    private static partial Regex UnimplementedCall();

    [GeneratedRegex(@"\ALibrary (?<library>.+?) \(which is needed by " + WinePath + @"\) not found", RegexOptions.CultureInvariant)]
    private static partial Regex NotFound();

    [GeneratedRegex(
        @"\ALoading library (?<library>.+?) \(which is needed by " + WinePath + @"\) failed \(error (?<status>[0-9A-Fa-f]{1,8})\)",
        RegexOptions.CultureInvariant)]
    private static partial Regex ImportNotLoaded();

    [GeneratedRegex(@"\ANo implementation for (?<function>.+?) imported from " + WinePath + ", setting to ", RegexOptions.CultureInvariant)]
    private static partial Regex NotImplemented();

    [GeneratedRegex(@"\AInitialization of " + WinePath + " failed", RegexOptions.CultureInvariant)]
    private static partial Regex StartFailed();

    [GeneratedRegex(@"\AFailed to load module " + WinePath + "; status=(?<status>[0-9A-Fa-f]{1,8})", RegexOptions.CultureInvariant)]
    private static partial Regex NotLoaded();

    [GeneratedRegex(
        @"\A(?:""(?<function>(?:[^""\\]|\\.)*)""|\(null\)) \(ordinal (?<ordinal>[0-9]{1,10})\) not found in " + WinePath,
        RegexOptions.CultureInvariant)]
    private static partial Regex NoAddress();

    [GeneratedRegex(@"\ALoaded " + WinePath + " at [0-9A-Fa-f]+: ", RegexOptions.CultureInvariant)]
    private static partial Regex Loaded();
}
