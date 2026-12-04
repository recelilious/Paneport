// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Paneport.Core.Diagnostics;

/// <summary>
/// Builds, writes and reads the managed exception record, <c>managed-exception.json</c>
/// (docs/design/managed-exception-record.md sections 5, 6 and 8). The record holds type and
/// method names only, so it holds no message, no path and no personal data (C-0010 section 2).
/// </summary>
public static class ManagedExceptionRecordFile
{
    /// <summary>The record's file name, in the crash record folder.</summary>
    public const string FileName = "managed-exception.json";

    /// <summary>The name of the file that the recorder writes first and renames over <see cref="FileName"/>.</summary>
    public const string TemporaryFileName = "managed-exception.tmp";

    /// <summary>The format of the JSON.</summary>
    public const int Format = 1;

    /// <summary>The most bytes that a record holds, and that a reader accepts.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>The most exceptions of one record: the exception and three inner exceptions.</summary>
    public const int MaxExceptions = 4;

    /// <summary>The most frames of one exception.</summary>
    public const int MaxFrames = 32;

    /// <summary>The most characters of a type or frame name.</summary>
    public const int MaxNameLength = 200;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    /// <summary>
    /// Names an exception type by its full name; a generic type by its generic definition's full
    /// name, so the name holds no type arguments and no assembly names.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name, or the type's short name when it has no full name.</returns>
    public static string TypeName(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var definition = type.IsGenericType && !type.IsGenericTypeDefinition ? type.GetGenericTypeDefinition() : type;
        return definition.FullName ?? definition.Name;
    }

    /// <summary>Builds the record of an exception, within the limits on counts and names.</summary>
    /// <param name="exception">The exception, whose <see cref="Exception.InnerException"/> chain follows it.</param>
    /// <param name="entry">The entry point that saw it.</param>
    /// <param name="onMainThread">Whether the entry point ran on the main thread.</param>
    /// <param name="build">The build stamp.</param>
    /// <param name="time">The time to record; the record keeps milliseconds.</param>
    /// <returns>The record.</returns>
    public static ManagedExceptionRecord Describe(
        Exception exception, ManagedExceptionEntry entry, bool onMainThread, BuildStamp build, DateTimeOffset time)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(build);
        var exceptions = new List<ManagedExceptionInfo>(MaxExceptions);
        for (var current = exception; current is not null && exceptions.Count < MaxExceptions; current = current.InnerException)
        {
            exceptions.Add(DescribeOne(current));
        }

        var utc = time.ToUniversalTime();
        var milliseconds = new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
        return new ManagedExceptionRecord(milliseconds, $"{build.Commit}, {build.Version}", entry, onMainThread, exceptions);
    }

    /// <summary>
    /// Writes the record as UTF-8 JSON of format 1. While the bytes exceed <see cref="MaxBytes"/>,
    /// it drops the outermost frame of the exception with the most frames, and counts it in that
    /// exception's <c>framesLeftOut</c>.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Serialize(ManagedExceptionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var document = new ManagedExceptionDocument
        {
            Format = Format,
            Time = record.Time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture),
            Build = record.Build,
            Entry = EntryName(record.Entry),
            Thread = record.OnMainThread ? "main" : "other",
            Exceptions = [.. record.Exceptions.Select(info => new ManagedExceptionItem
            {
                Type = info.Type,
                Frames = [.. info.Frames],
                FramesLeftOut = info.FramesLeftOut,
            })],
        };

        while (true)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, ManagedExceptionJsonContext.Default.ManagedExceptionDocument);
            if (bytes.Length <= MaxBytes)
            {
                return bytes;
            }

            ManagedExceptionItem? longest = null;
            foreach (var item in document.Exceptions)
            {
                if (item.Frames.Count > 0 && (longest is null || item.Frames.Count > longest.Frames.Count))
                {
                    longest = item;
                }
            }

            if (longest is null)
            {
                // Only types are left, and a record of four exceptions without frames always fits.
                return bytes;
            }

            longest.Frames.RemoveAt(longest.Frames.Count - 1);
            longest.FramesLeftOut++;
        }
    }

    /// <summary>Reads the bytes of a managed exception record file, strictly.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The record, or why the file is not one.</returns>
    public static ManagedExceptionReading Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxBytes)
        {
            return ManagedExceptionReading.Malformed($"The file is larger than {MaxBytes / 1024} KiB.");
        }

        try
        {
            var reader = new Utf8JsonReader(bytes);
            using var document = JsonDocument.ParseValue(ref reader);

            // Anything after the value, other than white space, throws.
            reader.Read();
            return Read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // A JsonException comes from text that is not JSON. An InvalidOperationException comes
            // from a string that parses but cannot be read: one with a lone surrogate escape, in a
            // value or in a field's name, or with bytes that are not UTF-8.
            return ManagedExceptionReading.Malformed("The file is not valid JSON.");
        }
    }

    // The JSON value of an entry point.
    internal static string EntryName(ManagedExceptionEntry entry) => entry switch
    {
        ManagedExceptionEntry.Dispatcher => "dispatcher",
        ManagedExceptionEntry.NativeBoundary => "native-boundary",
        _ => "thread",
    };

    private static ManagedExceptionReading Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return ManagedExceptionReading.Malformed("The record is not a JSON object.");
        }

        if (!TryGetInt(root, "format", out var format) || format != Format)
        {
            return ManagedExceptionReading.Malformed($"The record's format is not {Format}.");
        }

        if (!TryGetString(root, "time", out var timeText) || !TryParseTime(timeText, out var time))
        {
            return ManagedExceptionReading.Malformed("The record's time is missing or is not ISO 8601 UTC with milliseconds.");
        }

        if (!TryGetString(root, "build", out var build))
        {
            return ManagedExceptionReading.Malformed("The record has no build.");
        }

        if (!TryGetString(root, "entry", out var entryText))
        {
            return ManagedExceptionReading.Malformed("The record has no entry point.");
        }

        ManagedExceptionEntry entry;
        switch (entryText)
        {
            case "dispatcher":
                entry = ManagedExceptionEntry.Dispatcher;
                break;
            case "native-boundary":
                entry = ManagedExceptionEntry.NativeBoundary;
                break;
            case "thread":
                entry = ManagedExceptionEntry.Thread;
                break;
            default:
                return ManagedExceptionReading.Malformed("The record's entry point is not one that this app knows.");
        }

        if (!TryGetString(root, "thread", out var threadText))
        {
            return ManagedExceptionReading.Malformed("The record has no thread.");
        }

        if (threadText is not ("main" or "other"))
        {
            return ManagedExceptionReading.Malformed("The record's thread is not main or other.");
        }

        if (!root.TryGetProperty("exceptions", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return ManagedExceptionReading.Malformed("The record has no list of exceptions.");
        }

        var count = list.GetArrayLength();
        if (count == 0)
        {
            return ManagedExceptionReading.Malformed("The record holds no exception.");
        }

        if (count > MaxExceptions)
        {
            return ManagedExceptionReading.Malformed($"The record holds more than {MaxExceptions} exceptions.");
        }

        var exceptions = new List<ManagedExceptionInfo>(count);
        foreach (var item in list.EnumerateArray())
        {
            var problem = ReadException(item, out var info);
            if (problem is not null)
            {
                return ManagedExceptionReading.Malformed(problem);
            }

            exceptions.Add(info!);
        }

        return ManagedExceptionReading.Valid(new ManagedExceptionRecord(time, build!, entry, threadText == "main", exceptions));
    }

    private static string? ReadException(JsonElement item, out ManagedExceptionInfo? info)
    {
        info = null;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return "An exception of the record is not a JSON object.";
        }

        if (!TryGetString(item, "type", out var type))
        {
            return "An exception of the record has no type.";
        }

        if (type!.Length > MaxNameLength)
        {
            return $"An exception type has more than {MaxNameLength} characters.";
        }

        if (!TryGetInt(item, "framesLeftOut", out var leftOut) || leftOut < 0)
        {
            return "An exception of the record has no valid count of frames left out.";
        }

        if (!item.TryGetProperty("frames", out var frameList) || frameList.ValueKind != JsonValueKind.Array)
        {
            return "An exception of the record has no list of frames.";
        }

        if (frameList.GetArrayLength() > MaxFrames)
        {
            return $"An exception of the record holds more than {MaxFrames} frames.";
        }

        var frames = new List<string>(frameList.GetArrayLength());
        foreach (var frame in frameList.EnumerateArray())
        {
            if (frame.ValueKind != JsonValueKind.String)
            {
                return "A frame of the record is not a string.";
            }

            var name = frame.GetString()!;
            if (name.Length > MaxNameLength)
            {
                return $"A frame name has more than {MaxNameLength} characters.";
            }

            frames.Add(name);
        }

        info = new ManagedExceptionInfo(type, frames, leftOut);
        return null;
    }

    private static bool TryGetString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return value is not null;
    }

    private static bool TryGetInt(JsonElement element, string name, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }

    private static bool TryParseTime(string? text, out DateTimeOffset time)
    {
        time = default;
        if (text is null
            || !DateTime.TryParseExact(
                text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            return false;
        }

        time = new DateTimeOffset(parsed, TimeSpan.Zero);
        return true;
    }

    private static ManagedExceptionInfo DescribeOne(Exception exception)
    {
        var type = Cut(TypeName(exception.GetType()));
        var trace = new StackTrace(exception, fNeedFileInfo: false);
        var total = trace.FrameCount;
        var frames = new List<string>(Math.Min(total, MaxFrames));
        for (var index = 0; index < total && frames.Count < MaxFrames; index++)
        {
            frames.Add(Cut(FrameName(trace.GetFrame(index))));
        }

        return new ManagedExceptionInfo(type, frames, total - frames.Count);
    }

    private static string FrameName(StackFrame? frame)
    {
        if (frame is null || DiagnosticMethodInfo.Create(frame) is not { } method)
        {
            return "?";
        }

        var name = method.Name;
        if (string.IsNullOrEmpty(name))
        {
            return "?";
        }

        return string.IsNullOrEmpty(method.DeclaringTypeName) ? name : method.DeclaringTypeName + "." + name;
    }

    // Cuts a name to the limit at a character boundary: never between the halves of a surrogate pair.
    internal static string Cut(string name)
    {
        if (name.Length <= MaxNameLength)
        {
            return name;
        }

        var length = MaxNameLength;
        if (char.IsHighSurrogate(name[length - 1]) && char.IsLowSurrogate(name[length]))
        {
            length--;
        }

        return name[..length];
    }
}
