// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.DeviceTest;

// One row of the Vulkan probe: its name in the report, its number at the host, and whether it runs with
// the driver's library without asserts.
internal sealed record VulkanProbeRow(string Id, uint Number, bool Fast);

// One run as the report file holds it: the results of the rows that ended, and the row that started and
// has none.
internal sealed record VulkanProbeRun(string Header, IReadOnlyDictionary<string, string> Results, string? Pending);

// The text side of the Vulkan probe's report: the file's format, which row comes next, and the verdict.
// Nothing here needs the device, so that the unit tests can run it.
internal static class VulkanProbeReport
{
    public const string HeaderStart = "Vulkan probe run, ";
    public const string Start = "start";
    public const string Ended = "ended the app";

    // The app went to the background or was closed by hand while the row ran. iOS refuses GPU work there,
    // so what the row says then means nothing, and it runs again.
    public const string Left = "left the front";
    public const string UpperLimit =
        "fps is an upper limit: one pass, one texture per draw and no blending; a real game asks for more.";
    public const string NotRepresentative =
        "This run says nothing about Wine, the translator, the window or a real game.";

    // Bit 0 of the host's flags: read memory through imported pages.
    private const uint NoPlainMap = 1;

    // Bit 1: start the row with a new device.
    public const uint NewDevice = 2;

    private const string Red = "red";
    private const string RedButDisturbed = "red while the phone was hot or in Low Power Mode";

    private static readonly string[] s_deviceRows = ["K1", "K3"];
    private static readonly string[] s_readingRows = ["K5", "K6"];
    private static readonly string[] s_rowsForGo = ["K0", "K1", "K2", "K3", "K4", "K5", "K6", "K7"];

    // K9 comes right after K4, whose failure it answers. The rows with the fast library come before the
    // same rows with the other one: memory that an earlier row gave back would be used again and make
    // a pipeline look smaller than it is. K8 breaks a rule of Vulkan, so it is last.
    public static IReadOnlyList<VulkanProbeRow> Rows { get; } =
    [
        new("M1", 1, false), new("M2", 2, false), new("M3", 3, false), new("K0", 10, false),
        new("K1", 11, false), new("K2", 12, false), new("K3", 13, false), new("K4", 14, false),
        new("K9", 19, false), new("K5", 15, false), new("K6", 16, false), new("K7", 17, false),
        new("K10f", 20, true), new("K11f", 21, true), new("K10", 20, false), new("K11", 21, false),
        new("K8", 18, false),
    ];

    public static string Header(
        DateTimeOffset time,
        string commit,
        string systemVersion,
        string systemBuild,
        string model) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{HeaderStart}{time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC, commit {Short(commit)}, " +
            $"iOS {systemVersion} ({systemBuild}), {model}");

    // Whether the run was made by this build; one of another build is not continued.
    public static bool IsFrom(VulkanProbeRun run, string commit) =>
        run.Header.Contains($", commit {Short(commit)}, ", StringComparison.Ordinal);

    // The last run of the file, or null when it has none. The driver's messages lie between the lines and
    // are passed over.
    public static VulkanProbeRun? ParseLast(string text)
    {
        string? header = null;
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        string? pending = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith(HeaderStart, StringComparison.Ordinal))
            {
                header = line;
                results.Clear();
                pending = null;
                continue;
            }

            var space = line.IndexOf(' ', StringComparison.Ordinal);
            if (header is null || space <= 0)
            {
                continue;
            }

            var id = line[..space];
            if (!Rows.Any(row => row.Id == id))
            {
                continue;
            }

            var rest = line[(space + 1)..];
            if (rest == Start)
            {
                pending = id;
            }
            else if (rest == Left)
            {
                pending = null;
            }
            else if (rest == Ended || IsResult(rest))
            {
                results[id] = rest;
                pending = null;
            }
        }

        return header is null ? null : new VulkanProbeRun(header, results, pending);
    }

    // The first row without a result, null when the run is finished.
    public static VulkanProbeRow? Next(VulkanProbeRun run) =>
        Rows.FirstOrDefault(row => !run.Results.ContainsKey(row.Id));

    // After a plain map that failed or ended the app, the later rows read through imported memory.
    public static uint Flags(IReadOnlyDictionary<string, string> results) =>
        results.TryGetValue("K4", out var k4) && !k4.StartsWith("PASS", StringComparison.Ordinal) ? NoPlainMap : 0;

    // The state of the phone while a row ran, for the end of its line: a hot phone and Low Power Mode make
    // the GPU slow, which is not the driver's fault.
    public static string Conditions(bool hot, bool lowPower) =>
        $" hot={(hot ? "yes" : "no")} low_power={(lowPower ? "yes" : "no")}";

    // The verdict, by the table of the test's plan: the outcome first, then one line for each number, K2's
    // gaps, the rows of the library with asserts and the limit of what the run says.
    public static IReadOnlyList<string> Verdict(VulkanProbeRun run)
    {
        var numbers = new[]
        {
            Measure(run, "K10f", "median_ms", true, value => value <= 20, value => value > 80),
            Measure(run, "K10f", "kb_each", false, value => value <= 250, value => value > 1024),
            Measure(run, "K11f", "fps", true, value => value >= 120, value => value < 60),

            // 4 KB in each frame are 800 MB in an hour at 60 frames a second. Never red: the cause would be
            // one that can be repaired, command memory that the driver does not give back.
            Measure(run, "K11f", "kb_per_frame", false, value => value <= 4, _ => false),
        };
        var lines = new List<string> { "Verdict: " + Outcome(run, numbers) };
        lines.AddRange(numbers.Select(number => number.Colour is null
            ? $"{number.Name} ({number.Row}): missing"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{number.Name} ({number.Row}): {number.Value}, {number.Colour}")));
        lines.Add(!run.Results.TryGetValue("K2", out var k2)
            ? "K2: not run."
            : Passed(run, "K2")
                ? "K2: nothing is missing beyond fillModeNonSolid and VK_KHR_swapchain."
                : "K2: " + k2);
        lines.Add("With asserts: K10 " + Status(run, "K10") + "; K11 " + Status(run, "K11") + ".");
        lines.Add(UpperLimit);
        lines.Add(NotRepresentative);
        return lines;
    }

    private static string Outcome(VulkanProbeRun run, (string Name, string Row, double Value, string? Colour)[] numbers)
    {
        if (!run.Results.TryGetValue("K0", out var k0))
        {
            return "No verdict: the run is not finished.";
        }

        if (!Passed(run, "K0"))
        {
            return "No verdict: the library did not load: " + k0;
        }

        var stops = new List<string>();
        if (!Passed(run, "M1") || !run.Results["M1"].Contains("metal4=yes", StringComparison.Ordinal))
        {
            stops.Add("M1 shows no Metal 4");
        }

        stops.AddRange(s_deviceRows.Where(id => !Passed(run, id)).Select(id => id + " failed"));
        if (Passed(run, "K4") || Passed(run, "K9"))
        {
            stops.AddRange(s_readingRows.Where(id => !Passed(run, id)).Select(id => id + " failed"));
        }

        if (stops.Count > 0)
        {
            return "STOP: " + string.Join(", ", stops) + ".";
        }

        if (!Passed(run, "K7") && !Passed(run, "K9"))
        {
            var crash = Passed(run, "M3") && run.Results.GetValueOrDefault("K9") == Ended
                ? " K9 ended the app although Metal takes our memory (M3), so the crash may be the driver's."
                : string.Empty;
            return "STOP: no map at a chosen address (K7) and no import (K9)." + crash;
        }

        // No repair of the maps makes the driver faster or smaller, so a red number comes first.
        if (run.Results.GetValueOrDefault("K11f") is { } scene && scene.StartsWith("FAIL", StringComparison.Ordinal))
        {
            if (scene.Contains("stopped=time", StringComparison.Ordinal) && !Disturbed(scene))
            {
                return "STOP: too slow: K11f did not end within two minutes.";
            }

            if (scene.Contains("_wanted_", StringComparison.Ordinal))
            {
                return "STOP: K11f drew a wrong picture.";
            }
        }

        var red = numbers.Where(number => number.Colour == Red).Select(number => number.Name).ToList();
        if (red.Count > 0)
        {
            return "STOP: too slow or too big: " + string.Join(", ", red) + ".";
        }

        // The same driver function serves K4 and K7. K4 alone failing is something else.
        if (!Passed(run, "K4") && !Passed(run, "K7") && Passed(run, "M3") && Passed(run, "K9"))
        {
            return "REPAIR (1): hand out Metal's own pointer, no placed map, add a second memory type.";
        }

        if (Passed(run, "K4") && !Passed(run, "K7") && Passed(run, "K9"))
        {
            return "REPAIR (2): no placed map, add a second memory type.";
        }

        if (s_rowsForGo.All(id => Passed(run, id)))
        {
            var missing = numbers.Where(number => number.Colour is null)
                .Select(number => number.Row)
                .Distinct()
                .Select(id => id + " " + Status(run, id))
                .ToList();
            if (missing.Count > 0)
            {
                return "No verdict: no numbers: " + string.Join("; ", missing) + ".";
            }

            var disturbed = numbers.Where(number => number.Colour == RedButDisturbed)
                .Select(number => number.Name)
                .ToList();
            if (disturbed.Count > 0)
            {
                return "No verdict: " + string.Join(", ", disturbed) +
                    " is red, but the phone was hot or in Low Power Mode. Run again when it is cool.";
            }

            var yellow = numbers.Where(number => number.Colour == "yellow").Select(number => number.Name).ToList();
            return yellow.Count > 0
                ? "OPEN: yellow: " + string.Join(", ", yellow) + ". Go on only as far as one DXVK game."
                : "GO: all rows up to K7 pass and every number is green.";
        }

        var failed = Rows.Where(row => !Passed(run, row.Id)).Select(row => row.Id);
        return "No verdict: these rows did not pass: " + string.Join(", ", failed) + ".";
    }

    // A number counts only from a row that passed: a failed one may have drawn the wrong picture.
    private static (string Name, string Row, double Value, string? Colour) Measure(
        VulkanProbeRun run,
        string row,
        string name,
        bool time,
        Func<double, bool> green,
        Func<double, bool> red)
    {
        if (!Passed(run, row) || Number(run.Results[row], name) is not { } value)
        {
            return (name, row, 0, null);
        }

        var colour = green(value) ? "green"
            : !red(value) ? "yellow"
            : time && Disturbed(run.Results[row]) ? RedButDisturbed
            : Red;
        return (name, row, value, colour);
    }

    private static bool Disturbed(string result) =>
        result.Contains("hot=yes", StringComparison.Ordinal) ||
        result.Contains("low_power=yes", StringComparison.Ordinal);

    // PASS alone, and of any other result all that it says.
    private static string Status(VulkanProbeRun run, string id) =>
        Passed(run, id) ? "PASS" : run.Results.GetValueOrDefault(id) ?? "not run";

    private static double? Number(string result, string name)
    {
        var word = result.Split(' ').FirstOrDefault(part => part.StartsWith(name + "=", StringComparison.Ordinal));
        return word is not null && double.TryParse(
            word.AsSpan(name.Length + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static bool Passed(VulkanProbeRun run, string id) =>
        run.Results.TryGetValue(id, out var result) && result.StartsWith("PASS", StringComparison.Ordinal);

    private static bool IsResult(string rest) =>
        rest.Split(' ')[0] is "PASS" or "FAIL" or "SKIP";

    private static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;
}
