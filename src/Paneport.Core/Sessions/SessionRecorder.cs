// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;

namespace Paneport.Core.Sessions;

/// <summary>What the first line of a session record says.</summary>
/// <param name="StartedUtc">When the session started.</param>
/// <param name="TitleId">The title.</param>
/// <param name="GameBuild">The title's build: the SHA-256 of a local title's program, or null.</param>
/// <param name="PaneportVersion">Paneport's version.</param>
/// <param name="Commit">The commit that Paneport was built from.</param>
/// <param name="Configuration">The build configuration.</param>
/// <param name="Device">The device's model identifier.</param>
/// <param name="IosVersion">The system's version.</param>
/// <param name="IosBuild">The system's build.</param>
/// <param name="Entitlements">The entitlements of C-0009 section 4; null where a value is unknown.</param>
/// <param name="GameMode">Whether the memory limit had reached the Game Mode level, or null when unknown.</param>
/// <param name="MemoryLimitMiB">The memory limit, or null when unknown.</param>
/// <param name="JitPoolMiB">The size of the JIT pool, or null when unknown.</param>
/// <param name="Locale">The locale that the game got.</param>
/// <param name="Graphics">The graphics settings that the session applies.</param>
/// <param name="TouchMode">How a finger on the picture moved the mouse when the session started.</param>
/// <param name="ScanCost">What the scan of a Steam title's install folder cost, or null for another title.</param>
/// <param name="LastDownload">When a Steam title was downloaded, or null when no download of it ended in this run of the app.</param>
/// <param name="ShaderCache">The title's shader cache folder as it was before the session, or null when it cannot be read.</param>
public sealed record SessionHeader(
    DateTimeOffset StartedUtc,
    string TitleId,
    string? GameBuild,
    string PaneportVersion,
    string Commit,
    string Configuration,
    string Device,
    string IosVersion,
    string IosBuild,
    IReadOnlyList<KeyValuePair<string, bool?>> Entitlements,
    bool? GameMode,
    ulong? MemoryLimitMiB,
    ulong? JitPoolMiB,
    string? Locale,
    GameGraphics Graphics,
    MouseMovement TouchMode,
    SteamScanCost? ScanCost,
    DownloadTimes? LastDownload,
    ShaderCacheSize? ShaderCache = null)
{
    /// <summary>
    /// Gets the heat preset that the user chose for the session. A measurement runs under Balanced
    /// whatever it is.
    /// </summary>
    public HeatPreset HeatPreset { get; init; } = HeatPreset.Balanced;
}

/// <summary>
/// Writes the record of one session (docs/design/session-flow.md section 8): one JSON object per
/// line. What is added reaches the file at the next <see cref="Flush"/>. A write that fails stops the
/// record, which the log says, and never the game.
/// </summary>
public sealed class SessionRecorder : IDisposable
{
    /// <summary>The version of the record's format.</summary>
    public const int Format = 1;

    /// <summary>
    /// How many log lines a record keeps. The first lines count, since they say how the game started;
    /// past them only warnings and errors are kept, up to <see cref="MaxLogProblems"/> more.
    /// </summary>
    public const int MaxLogLines = 4000;

    /// <summary>
    /// How many of them may be what the game's programs print; later ones are left out. The rest stays for
    /// the lines of the host and the runtime, however much a game prints.
    /// </summary>
    public const int MaxGuestLines = 3000;

    /// <summary>How many warnings and errors a record keeps past <see cref="MaxLogLines"/>.</summary>
    public const int MaxLogProblems = 1000;

    private const int MaxFramesPerLine = 600;

    // While one line goes on coming, the record says so this often, in seconds.
    private const double RepeatInterval = 10;
    private const string LogSource = nameof(SessionRecorder);

    private readonly ILog _log;
    private readonly StringBuilder _pending = new();
    private StreamWriter? _writer;
    private int _logLines;
    private int _guestLines;
    private int _logProblems;
    private long _logLeftOut;

    // The last log line in the record, and how often it has come again since the record last said so.
    private HostLogEntry? _lastLine;
    private long _repeats;
    private double _repeatsFrom;
    private double _repeatsUntil;
    private bool _ended;
    private bool _markDue;

    // A test passes a file whose writes can fail.
    internal SessionRecorder(string path, SessionHeader header, ILog log, Stream? file = null)
    {
        Path = path;
        _log = log;
        _writer = new StreamWriter(file ?? new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false))
        {
            NewLine = "\n",
        };
        WriteHeader(header);
        Flush();
    }

    /// <summary>Gets the record's full path.</summary>
    public string Path { get; }

    /// <summary>Adds the times between presents.</summary>
    /// <param name="seconds">
    /// The seconds since the session started at which the first of the times begins: the present before the
    /// first interval.
    /// </param>
    /// <param name="milliseconds">The times, in their order.</param>
    /// <returns>The seconds of the last line that was made, or <paramref name="seconds"/> without one.</returns>
    public double Frames(double seconds, IReadOnlyList<double> milliseconds)
    {
        ArgumentNullException.ThrowIfNull(milliseconds);
        var begins = seconds;
        var next = seconds;
        for (var start = 0; start < milliseconds.Count; start += MaxFramesPerLine)
        {
            var from = start;
            var to = Math.Min(from + MaxFramesPerLine, milliseconds.Count);
            begins = next;
            Line("frames", writer =>
            {
                WriteSeconds(writer, begins);
                writer.WriteStartArray("ms");
                for (var index = from; index < to; index++)
                {
                    writer.WriteNumberValue(Math.Round(milliseconds[index], 3));
                }

                writer.WriteEndArray();
            });
            for (var index = from; index < to; index++)
            {
                next += milliseconds[index] / 1000;
            }
        }

        return begins;
    }

    /// <summary>Notes that the launched program runs, or that the session's first picture was presented.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="what"><c>program</c> or <c>picture</c>.</param>
    /// <param name="sincePlay">The time since the player tapped Play, or null when it is not known.</param>
    public void Started(double seconds, string what, TimeSpan? sincePlay) => Line("started", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteString("what", what);
        if (sincePlay is { } time)
        {
            writer.WriteNumber("sincePlayMs", (long)Math.Round(time.TotalMilliseconds));
        }
    });

    /// <summary>Adds what reached the game during the session, which goes before the cause and the end.</summary>
    /// <param name="input">The session's own counts; its controller is null when none was used.</param>
    public void Input(InputUse input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Line("input", writer =>
        {
            if (input.Controller is { } controller)
            {
                writer.WriteString("controller", controller);
            }

            writer.WriteStartObject("events");
            foreach (var kind in Enum.GetValues<InputEventKind>())
            {
                writer.WriteNumber(NameOf(kind), input.Events.GetValueOrDefault(kind));
            }

            writer.WriteEndObject();
            writer.WriteNumber("onScreenSeconds", Math.Round(input.OnScreen.TotalSeconds, 3));
        });
    }

    /// <summary>Adds a reading of the memory and the thermal state.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="status">The reading.</param>
    /// <param name="graphicsBytes">
    /// What Metal has allocated for the app, or null when it is not known.
    /// </param>
    public void Memory(double seconds, MemoryStatus status, ulong? graphicsBytes = null) => Line("memory", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteNumber("footprintMiB", Mebibytes(status.Budget.FootprintBytes));
        writer.WriteNumber("peakFootprintMiB", Mebibytes(status.PeakFootprintBytes));
        if (graphicsBytes is { } graphics)
        {
            writer.WriteNumber("graphicsMiB", Mebibytes(graphics));
        }

        writer.WriteNumber("availableMiB", Mebibytes(status.Budget.AvailableBytes));
        writer.WriteNumber("limitMiB", Mebibytes(status.Budget.LimitBytes));
        writer.WriteString("thermal", NameOf(status.Thermal));
        writer.WriteString("pressure", NameOf(status.Pressure));
        writer.WriteBoolean("gameMode", status.Budget.GameModeLevelReached);
    });

    /// <summary>Adds what the groups of threads and the busiest guest threads used of the processor over an interval.</summary>
    /// <param name="seconds">The seconds since the session started, at the interval's end.</param>
    /// <param name="length">The interval's length in seconds.</param>
    /// <param name="frames">How many presents there were in the interval.</param>
    /// <param name="use">The time of each group.</param>
    public void Cpu(double seconds, double length, long frames, ThreadTimeUse use) => Line("cpu", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteNumber("seconds", Math.Round(length, 3));
        writer.WriteNumber("frames", frames);
        writer.WriteStartObject("ms");
        time("server", use.Server);
        time("encode", use.Encode);
        time("finish", use.Finish);
        time("guestHighest", use.GuestHighest);
        time("guest", use.Guest);
        time("busiest", use.Busiest);
        time("main", use.Main);
        time("host", use.Host);
        time("other", use.Other);
        writer.WriteEndObject();
        writer.WriteStartArray("top");
        foreach (var thread in use.Top)
        {
            writer.WriteStartObject();
            writer.WriteNumber("n", thread.Number);
            writer.WriteString("name", string.IsNullOrEmpty(thread.Name) ? "game" : thread.Name);
            time("ms", thread.CpuNs);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        void time(string name, ulong nanoseconds) => writer.WriteNumber(name, Math.Round(nanoseconds / 1e6, 1));
    });

    /// <summary>Marks the start or the end of a measurement of the frame rates.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="started">True at the start.</param>
    public void Measurement(double seconds, bool started) => Line("measurement", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteString("state", started ? "start" : "end");
    });

    /// <summary>Notes that the app left the front or came back to it, and how the session began.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="presence">Where the app is from now on.</param>
    /// <param name="awaySeconds">At a return, how long the app was away; otherwise null.</param>
    public void App(double seconds, AppPresence presence, double? awaySeconds)
    {
        MarkStopped();
        WriteRepeats();
        Line("app", writer =>
        {
            WriteSeconds(writer, seconds);
            writer.WriteString("state", NameOf(presence));
            if (awaySeconds is { } away)
            {
                writer.WriteNumber("awaySeconds", Math.Round(away, 3));
            }
        });
    }

    /// <summary>
    /// Adds log lines of the host, up to the record's limits. A line that is the last one again is counted
    /// and not written: a game can print the same line with every frame, and would fill the record with it.
    /// </summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="entries">The lines.</param>
    public void Log(double seconds, IReadOnlyList<HostLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (var entry in entries)
        {
            if (IsLastLineAgain(entry))
            {
                if (seconds - _repeatsFrom >= RepeatInterval)
                {
                    WriteRepeats();
                }

                _repeatsFrom = _repeats++ == 0 ? seconds : _repeatsFrom;
                _repeatsUntil = seconds;
                continue;
            }

            var guest = entry.Source is HostLineSource.GuestOutput or HostLineSource.GuestErrors;
            if (guest && _guestLines >= MaxGuestLines)
            {
                // A report of lines that the host dropped stands for all of them.
                _logLeftOut += (long)Math.Max(1UL, entry.DroppedLines);
                continue;
            }

            if (_logLines >= MaxLogLines)
            {
                if (entry.Level < LogLevel.Warning || _logProblems >= MaxLogProblems)
                {
                    _logLeftOut++;
                    continue;
                }

                _logProblems++;
            }

            WriteRepeats();
            _lastLine = entry;
            _logLines++;
            _guestLines += guest ? 1 : 0;
            Line("log", writer =>
            {
                WriteSeconds(writer, seconds);
                writer.WriteString("level", NameOf(entry.Level));
                writer.WriteString("from", NameOf(entry.Source));
                writer.WriteString("text", entry.Text);
                if (entry.IsContinuation)
                {
                    writer.WriteBoolean("continuation", true);
                }

                if (entry.DroppedLines > 0)
                {
                    writer.WriteNumber("dropped", entry.DroppedLines);
                }
            });
        }
    }

    /// <summary>Notes that no present has come for some time after the game began to run.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    public void Picture(double seconds) => Line("picture", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteString("state", "none");
    });

    /// <summary>Notes the frame rate that the game holds by itself.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="rate">The rate, in frames per second.</param>
    /// <param name="remembered">Whether an earlier session found it, or this one did now.</param>
    public void OwnRate(double seconds, int rate, bool remembered) => Line("ownRate", writer =>
    {
        WriteSeconds(writer, seconds);
        writer.WriteNumber("fps", rate);
        writer.WriteBoolean("remembered", remembered);
    });

    /// <summary>Adds why the game ended; it comes before <see cref="End"/>.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="cause">The cause.</param>
    public void Cause(double seconds, EndReason cause)
    {
        ArgumentNullException.ThrowIfNull(cause);
        WriteRepeats();
        Line("cause", writer =>
        {
            WriteSeconds(writer, seconds);
            writer.WriteString("kind", NameOf(cause.Cause));
            if (cause.ExitCode is { } code)
            {
                writer.WriteNumber("exitCode", code);
            }

            WriteOptional(writer, "name", cause.Name);
        });
    }

    /// <summary>Writes how the session ended and closes the record.</summary>
    /// <param name="seconds">The seconds since the session started.</param>
    /// <param name="reason">What the app told the user.</param>
    /// <param name="exitCode">The exit code of the game's program, or null when it is unknown.</param>
    /// <param name="quit">How a game that the player quit ended, or null.</param>
    public void End(double seconds, string reason, long? exitCode, GameQuit? quit = null)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (_ended)
        {
            return;
        }

        _ended = true;
        MarkStopped();
        WriteRepeats();
        Line("end", writer =>
        {
            WriteSeconds(writer, seconds);
            writer.WriteString("reason", reason);
            if (exitCode is { } code)
            {
                writer.WriteNumber("exitCode", code);
            }

            if (quit is { } ending)
            {
                writer.WriteString("quit", NameOf(ending));
            }

            if (_logLeftOut > 0)
            {
                writer.WriteNumber("logLinesLeftOut", _logLeftOut);
            }
        });
        Dispose();
    }

    /// <summary>Writes what was added to the file.</summary>
    public void Flush()
    {
        if (_writer is null || _pending.Length == 0)
        {
            return;
        }

        try
        {
            _writer.Write(_pending.ToString());
            _writer.Flush();
            _pending.Clear();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Writing the session record failed with {exception.GetType().Name}; it stops here.");
            Close();
            _markDue = true;
            MarkStopped();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        WriteRepeats();
        Flush();
        Close();
    }

    private static ulong Mebibytes(ulong bytes) => bytes / (1024 * 1024);

    private static string NameOf<T>(T value)
        where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static void WriteSeconds(Utf8JsonWriter writer, double seconds) =>
        writer.WriteNumber("s", Math.Round(seconds, 3));

    private void WriteHeader(SessionHeader header) => Line("session", writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("startedUtc", Utc(header.StartedUtc));
        writer.WriteString("titleId", header.TitleId);
        WriteOptional(writer, "gameBuild", header.GameBuild);
        writer.WriteString("paneportVersion", header.PaneportVersion);
        writer.WriteString("commit", header.Commit);
        writer.WriteString("configuration", header.Configuration);
        writer.WriteString("device", header.Device);
        writer.WriteString("iosVersion", header.IosVersion);
        writer.WriteString("iosBuild", header.IosBuild);
        writer.WriteStartObject("entitlements");
        foreach (var (name, value) in header.Entitlements)
        {
            if (value is { } known)
            {
                writer.WriteBoolean(name, known);
            }
            else
            {
                writer.WriteNull(name);
            }
        }

        writer.WriteEndObject();
        if (header.GameMode is { } gameMode)
        {
            writer.WriteBoolean("gameMode", gameMode);
        }

        if (header.MemoryLimitMiB is { } limit)
        {
            writer.WriteNumber("memoryLimitMiB", limit);
        }

        if (header.JitPoolMiB is { } pool)
        {
            writer.WriteNumber("jitPoolMiB", pool);
        }

        if (header.ShaderCache is { } cache)
        {
            writer.WriteStartObject("shaderCache");
            writer.WriteNumber("files", cache.Files);
            writer.WriteNumber("bytes", cache.Bytes);
            writer.WriteEndObject();
        }

        WriteOptional(writer, "locale", header.Locale);
        writer.WriteStartObject("graphics");
        writer.WriteNumber("renderScale", header.Graphics.RenderScale);
        writer.WriteString("metalFx", NameOf(header.Graphics.MetalFx));
        writer.WriteString("aspectRatio", CompatNames.AspectRatio.NameOf(header.Graphics.AspectRatio));
        writer.WriteString("heatPreset", HeatPresetNames.NameOf(header.HeatPreset));
        if (header.Graphics.FrameRateCap is { } cap)
        {
            writer.WriteNumber("frameRateCap", cap);
        }

        writer.WriteEndObject();
        writer.WriteString("touchMode", NameOf(header.TouchMode));
        if (header.ScanCost is { } scan)
        {
            writer.WriteStartObject("scan");
            writer.WriteNumber("ms", scan.Milliseconds);
            writer.WriteNumber("files", scan.Files);
            writer.WriteNumber("bytes", scan.BytesRead);
            writer.WriteEndObject();
        }

        if (header.LastDownload is { } download)
        {
            writer.WriteStartObject("download");
            writer.WriteString("startedUtc", Utc(download.StartedUtc));
            writer.WriteString("finishedUtc", Utc(download.FinishedUtc));
            writer.WriteEndObject();
        }
    });

    private static string Utc(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    // A line that the host cut into parts is written each time, because its parts differ.
    private bool IsLastLineAgain(HostLogEntry entry) =>
        _lastLine is { IsContinuation: false } last
        && entry is { IsContinuation: false, DroppedLines: 0 }
        && entry.Level == last.Level
        && entry.Source == last.Source
        && entry.Text == last.Text;

    private void WriteRepeats()
    {
        if (_repeats == 0)
        {
            return;
        }

        var (times, until) = (_repeats, _repeatsUntil);
        _repeats = 0;
        Line("logRepeat", writer =>
        {
            WriteSeconds(writer, until);
            writer.WriteNumber("times", times);
        });
    }

    private void Line(string type, Action<Utf8JsonWriter> members)
    {
        if (_writer is null)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", type);
            members(writer);
            writer.WriteEndObject();
        }

        _pending.Append(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length)).Append('\n');
    }

    // A record that a failed write stopped looks like one of a session that was cut off, however the
    // session goes on. So the next start must not tell of it. What stopped the record, such as a full
    // storage, can stop this note too, so it is tried again when the app leaves and when the session ends.
    private void MarkStopped()
    {
        if (_markDue)
        {
            _markDue = !SessionRecordStore.TryMarkNoticed(Path, _log);
        }
    }

    private void Close()
    {
        var writer = _writer;
        _writer = null;
        _pending.Clear();
        try
        {
            writer?.Dispose();
        }
        catch (IOException)
        {
            // The write that failed is already in the log.
        }
    }
}
