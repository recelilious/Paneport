// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Diagnostics;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S2.4.1: the record of an unhandled managed exception, built from a thrown exception, written
// as JSON within its limits and read back strictly.
public sealed partial class ManagedExceptionRecordFileTests
{
    private static readonly BuildStamp s_build = new("53c36ae", "0.1.0 (12)", "Debug", "CoreCLR", "JIT", "off", "static");
    private static readonly DateTimeOffset s_time = new(2026, 11, 26, 14, 19, 37, 123, TimeSpan.Zero);

    // The JSON escape of a lone high surrogate: a backslash, then ud800. It parses, but reading it
    // as a string throws. It is put together from two parts, so that the source never holds the
    // escape, which some editors and tools turn into the character itself.
    private static readonly string s_loneSurrogate = "\\" + "ud800";
    private static int s_sink;

    [Fact]
    public void ARecordWithTwoInnerExceptionsRoundTrips()
    {
        var exception = ThrowChain();
        var record = ManagedExceptionRecordFile.Describe(
            exception, ManagedExceptionEntry.NativeBoundary, onMainThread: true, s_build, s_time.AddTicks(9999));

        var reading = ManagedExceptionRecordFile.Parse(ManagedExceptionRecordFile.Serialize(record));

        Assert.Equal(CrashRecordStatus.Valid, reading.Status);
        var read = reading.Record!;
        Assert.Equal(s_time, read.Time);
        Assert.Equal("53c36ae, 0.1.0 (12)", read.Build);
        Assert.Equal(ManagedExceptionEntry.NativeBoundary, read.Entry);
        Assert.True(read.OnMainThread);
        Assert.Equal(
            ["System.IO.IOException", "System.InvalidOperationException", "System.ArgumentException"],
            read.Exceptions.Select(info => info.Type));
        Assert.Equal(record.Exceptions.Select(info => info.Frames), read.Exceptions.Select(info => info.Frames));
        Assert.All(read.Exceptions, info => Assert.Equal(0, info.FramesLeftOut));
        Assert.Equal(typeof(ManagedExceptionRecordFileTests).FullName + ".ThrowInnermost", read.Exceptions[2].Frames[0]);
        Assert.Equal(typeof(ManagedExceptionRecordFileTests).FullName + ".ThrowChain", read.Exceptions[0].Frames[0]);
    }

    [Theory]
    [InlineData(ManagedExceptionEntry.Dispatcher, "dispatcher", true, "main")]
    [InlineData(ManagedExceptionEntry.NativeBoundary, "native-boundary", false, "other")]
    [InlineData(ManagedExceptionEntry.Thread, "thread", false, "other")]
    public void TheFileNamesTheEntryAndTheThread(ManagedExceptionEntry entry, string entryName, bool main, string threadName)
    {
        var record = ManagedExceptionRecordFile.Describe(new InvalidOperationException(), entry, main, s_build, s_time);

        var json = Encoding.UTF8.GetString(ManagedExceptionRecordFile.Serialize(record));

        Assert.Contains($"\"entry\":\"{entryName}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"thread\":\"{threadName}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"time\":\"2026-11-26T14:19:37.123Z\"", json, StringComparison.Ordinal);
        Assert.Contains("\"format\":1", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ThirtyThreeFramesGiveThirtyTwoAndOneLeftOut()
    {
        var exception = ThrowWithFrames(33);

        var info = Assert.Single(Describe(exception).Exceptions);

        Assert.Equal(32, info.Frames.Count);
        Assert.Equal(1, info.FramesLeftOut);
        Assert.Equal(typeof(ManagedExceptionRecordFileTests).FullName + ".ThrowDeep", info.Frames[0]);
    }

    [Fact]
    public void AnExceptionWithFewerFramesLeavesNoneOut()
    {
        var info = Assert.Single(Describe(ThrowWithFrames(32)).Exceptions);

        Assert.Equal(32, info.Frames.Count);
        Assert.Equal(0, info.FramesLeftOut);
    }

    [Fact]
    public void FiveExceptionsGiveFour()
    {
        Exception exception = new InvalidOperationException("five");
        for (var depth = 4; depth >= 1; depth--)
        {
            exception = new InvalidOperationException("outer " + depth, exception);
        }

        var record = Describe(exception);

        Assert.Equal(4, record.Exceptions.Count);
        Assert.All(record.Exceptions, info => Assert.Empty(info.Frames));
    }

    [Fact]
    public void ANameOfThreeHundredCharactersIsCutAtTwoHundred()
    {
        var cut = ManagedExceptionRecordFile.Cut(new string('a', 300));

        Assert.Equal(200, cut.Length);
        Assert.Equal("a", ManagedExceptionRecordFile.Cut("a"));
        Assert.Equal(new string('a', 200), ManagedExceptionRecordFile.Cut(new string('a', 200)));
    }

    [Fact]
    public void ANameIsNeverCutBetweenTheHalvesOfASurrogatePair()
    {
        // A pair at characters 199 and 200 would be split by a cut at 200.
        var name = new string('a', 199) + char.ConvertFromUtf32(0x1F600) + new string('b', 50);
        var cut = ManagedExceptionRecordFile.Cut(name);

        Assert.Equal(199, cut.Length);

        // A pair that ends at the limit stays whole.
        var whole = ManagedExceptionRecordFile.Cut(new string('a', 198) + char.ConvertFromUtf32(0x1F600) + new string('b', 50));
        Assert.Equal(200, whole.Length);
        Assert.True(char.IsLowSurrogate(whole[^1]));
    }

    [Fact]
    public void ARecordAtTheLimitsIsCutToSixtyFourKibByDroppingFrames()
    {
        // Every character of these names is one that the default encoder writes as six bytes.
        const string Dense = "<>+`";
        var name = string.Concat(Enumerable.Repeat(Dense, 50));
        var frames = Enumerable.Range(0, ManagedExceptionRecordFile.MaxFrames).Select(index => index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + name[2..]).ToList();
        var record = new ManagedExceptionRecord(
            s_time,
            "53c36ae, 0.1.0 (12)",
            ManagedExceptionEntry.Dispatcher,
            OnMainThread: true,
            [.. Enumerable.Range(0, ManagedExceptionRecordFile.MaxExceptions).Select(_ => new ManagedExceptionInfo(name, frames, 0))]);

        var bytes = ManagedExceptionRecordFile.Serialize(record);

        Assert.True(bytes.Length <= ManagedExceptionRecordFile.MaxBytes);
        var read = ManagedExceptionRecordFile.Parse(bytes).Record!;
        Assert.Equal(4, read.Exceptions.Count);
        Assert.Equal(4 * 32, read.Exceptions.Sum(info => info.Frames.Count + info.FramesLeftOut));
        Assert.True(read.Exceptions.Sum(info => info.FramesLeftOut) > 0);
        Assert.All(read.Exceptions, info => Assert.Equal(name, info.Type));

        // The exception with the most frames loses its outermost one first, so the counts stay level.
        var counts = read.Exceptions.Select(info => info.Frames.Count).ToList();
        Assert.True(counts.Max() - counts.Min() <= 1);
        Assert.All(read.Exceptions, info => Assert.Equal(frames.Take(info.Frames.Count), info.Frames));
    }

    [Fact]
    public void ARecordWithinTheLimitsIsNotCut()
    {
        var record = Describe(ThrowWithFrames(10));

        var read = ManagedExceptionRecordFile.Parse(ManagedExceptionRecordFile.Serialize(record)).Record!;

        Assert.Equal(record.Exceptions[0].Frames, read.Exceptions[0].Frames);
        Assert.Equal(0, read.Exceptions[0].FramesLeftOut);
    }

    [Fact]
    public void AGenericTypeIsNamedByItsGenericDefinition()
    {
        var exception = new GenericProbeException<string>();

        var name = ManagedExceptionRecordFile.TypeName(exception.GetType());
        var info = Assert.Single(Describe(exception).Exceptions);

        Assert.Equal("Paneport.Core.Tests.Diagnostics.GenericProbeException`1", name);
        Assert.Equal(name, info.Type);
        Assert.DoesNotContain("[[", name, StringComparison.Ordinal);
        Assert.DoesNotContain("Version=", name, StringComparison.Ordinal);
        Assert.Equal("System.Collections.Generic.List`1", ManagedExceptionRecordFile.TypeName(typeof(List<int>)));
        Assert.Equal("System.String", ManagedExceptionRecordFile.TypeName(typeof(string)));
    }

    [Fact]
    public void TheFileHoldsNeitherTheMessageNorAFileNameNorALineNumber()
    {
        // Made up at run time, so that no source holds a literal of these shapes.
        var path = string.Join('/', "", "Users", "somebody", "Library", "Caches", "secret-" + Guid.NewGuid().ToString("N"));
        var token = "tok" + "-" + Guid.NewGuid().ToString("N");
        var address = "someone" + "@" + "example" + ".invalid";
        var message = $"{path} {token} {address}";
        Exception thrown;
        try
        {
            throw new InvalidOperationException(message, new InvalidDataException(message));
        }
        catch (InvalidOperationException caught)
        {
            thrown = caught;
        }

        var text = Encoding.UTF8.GetString(ManagedExceptionRecordFile.Serialize(Describe(thrown)));

        Assert.DoesNotContain(path, text, StringComparison.Ordinal);
        Assert.DoesNotContain("somebody", text, StringComparison.Ordinal);
        Assert.DoesNotContain(token, text, StringComparison.Ordinal);
        Assert.DoesNotContain(address, text, StringComparison.Ordinal);
        Assert.DoesNotContain("example.invalid", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(SourceFileName(), text);
        Assert.DoesNotContain(":line", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Source", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AValidFileWithExtraWhiteSpaceAndFieldsStillReads()
    {
        var json = "  " + Doc() + "\n";

        Assert.Equal(CrashRecordStatus.Valid, ManagedExceptionRecordFile.Parse(Encoding.UTF8.GetBytes(json)).Status);
    }

    public static TheoryData<string> MalformedFiles() =>
    [
        "not json at all",
        string.Empty,
        "[]",
        "null",
        Doc() + "x",
        Doc(format: "2"),
        Doc(format: "\"1\""),
        Doc(format: null),
        Doc(time: null),
        Doc(build: null),
        Doc(entry: null),
        Doc(thread: null),
        Doc(exceptions: null),
        Doc(entry: "\"fault\""),
        Doc(entry: "1"),
        Doc(thread: "\"background\""),
        Doc(thread: "true"),
        Doc(time: "\"2026-11-26T14:19:37Z\""),
        Doc(time: "\"2026-11-26T14:19:37.123+01:00\""),
        Doc(time: "\"2026-11-26 14:19:37.123Z\""),
        Doc(time: "\"yesterday\""),
        Doc(time: "20261126"),
        Doc(exceptions: "[]"),
        Doc(exceptions: "{}"),
        Doc(exceptions: "[" + string.Join(',', Enumerable.Repeat(Item(), 5)) + "]"),
        Doc(exceptions: "[1]"),
        Doc(exceptions: "[" + Item(frames: Frames(33)) + "]"),
        Doc(exceptions: "[" + Item(type: "\"" + new string('t', 201) + "\"") + "]"),
        Doc(exceptions: "[" + Item(frames: "[\"" + new string('f', 201) + "\"]") + "]"),
        Doc(exceptions: "[" + Item(type: null) + "]"),
        Doc(exceptions: "[" + Item(frames: null) + "]"),
        Doc(exceptions: "[" + Item(frames: "[1]") + "]"),
        Doc(exceptions: "[" + Item(frames: "\"A.B\"") + "]"),
        Doc(exceptions: "[" + Item(left: "-1") + "]"),
        Doc(exceptions: "[" + Item(left: "1.5") + "]"),
        Doc(exceptions: "[" + Item(left: "\"0\"") + "]"),
        Doc(exceptions: "[" + Item(left: null) + "]"),

        // Strings that parse but cannot be read: a lone surrogate in a field of the record, in a
        // type, in a frame, and in the name of a field that every lookup at the top meets first.
        Doc(build: "\"" + s_loneSurrogate + "\""),
        Doc(exceptions: "[" + Item(type: "\"" + s_loneSurrogate + "\"") + "]"),
        Doc(exceptions: "[" + Item(frames: "[\"A." + s_loneSurrogate + "\"]") + "]"),
        Doc()[..^1] + ",\"f" + s_loneSurrogate + "\":0}",
    ];

    [Theory]
    [MemberData(nameof(MalformedFiles))]
    public void AMalformedFileIsRejectedWithAProblem(string json)
    {
        var reading = ManagedExceptionRecordFile.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(CrashRecordStatus.Malformed, reading.Status);
        Assert.Null(reading.Record);
        Assert.False(string.IsNullOrWhiteSpace(reading.Problem));
    }

    [Fact]
    public void AFileOverSixtyFourKibIsRejected()
    {
        var padding = new string(' ', ManagedExceptionRecordFile.MaxBytes);

        var reading = ManagedExceptionRecordFile.Parse(Encoding.UTF8.GetBytes(Doc() + padding));

        Assert.Equal(CrashRecordStatus.Malformed, reading.Status);
        Assert.Contains("64", reading.Problem ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(CrashRecordStatus.Valid, ManagedExceptionRecordFile.Parse(Encoding.UTF8.GetBytes(Doc() + new string(' ', 100))).Status);
    }

    [Fact]
    public void BytesThatAreNotUtf8AreRejected()
    {
        var reading = ManagedExceptionRecordFile.Parse([0x7B, 0xFF, 0xFE, 0x7D]);

        Assert.Equal(CrashRecordStatus.Malformed, reading.Status);
    }

    [Fact]
    public void AStringWhoseBytesAreNotUtf8IsRejected()
    {
        var bytes = Encoding.UTF8.GetBytes(Doc(build: "\"#\""));
        bytes[Array.IndexOf(bytes, (byte)'#')] = 0xFF;

        var reading = ManagedExceptionRecordFile.Parse(bytes);

        Assert.Equal(CrashRecordStatus.Malformed, reading.Status);
        Assert.Null(reading.Record);
    }

    [Fact]
    public void ARecordAtTheLimitsOfTheReaderIsValid()
    {
        var item = Item(type: "\"" + new string('t', 200) + "\"", frames: Frames(32, new string('f', 200)), left: "7");
        var json = Doc(exceptions: "[" + string.Join(',', Enumerable.Repeat(item, 4)) + "]");

        var reading = ManagedExceptionRecordFile.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(CrashRecordStatus.Valid, reading.Status);
        Assert.Equal(7, reading.Record!.Exceptions[3].FramesLeftOut);
    }

    // A document of format 1; a null argument leaves its field out.
    private static string Doc(
        string? format = "1",
        string? time = "\"2026-11-26T14:19:37.123Z\"",
        string? build = "\"53c36ae, 0.1.0 (12)\"",
        string? entry = "\"dispatcher\"",
        string? thread = "\"main\"",
        string? exceptions = "[{\"type\":\"System.NullReferenceException\",\"frames\":[\"A.B.C\"],\"framesLeftOut\":0}]")
    {
        var fields = new List<string>();
        Add(fields, "format", format);
        Add(fields, "time", time);
        Add(fields, "build", build);
        Add(fields, "entry", entry);
        Add(fields, "thread", thread);
        Add(fields, "exceptions", exceptions);
        fields.Add("\"extra\":[1,2]");
        return "{" + string.Join(',', fields) + "}";
    }

    private static string Item(string? type = "\"System.IO.IOException\"", string? frames = "[\"A.B\"]", string? left = "0")
    {
        var fields = new List<string>();
        Add(fields, "type", type);
        Add(fields, "frames", frames);
        Add(fields, "framesLeftOut", left);
        return "{" + string.Join(',', fields) + "}";
    }

    private static string Frames(int count, string? name = null) =>
        "[" + string.Join(',', Enumerable.Range(0, count).Select(index => "\"" + (name ?? "A.B" + index) + "\"")) + "]";

    private static void Add(List<string> fields, string name, string? value)
    {
        if (value is not null)
        {
            fields.Add($"\"{name}\":{value}");
        }
    }

    private static ManagedExceptionRecord Describe(Exception exception) =>
        ManagedExceptionRecordFile.Describe(exception, ManagedExceptionEntry.Dispatcher, onMainThread: true, s_build, s_time);

    private static Exception ThrowChain()
    {
        try
        {
            try
            {
                try
                {
                    ThrowInnermost();
                }
                catch (ArgumentException inner)
                {
                    throw new InvalidOperationException("middle", inner);
                }
            }
            catch (InvalidOperationException middle)
            {
                throw new IOException("outer", middle);
            }
        }
        catch (IOException outer)
        {
            return outer;
        }

        return new UnreachableException();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowInnermost() => throw new ArgumentException("innermost");

    // An exception whose stack trace holds exactly this many frames: the recursion's, and the catching one.
    private static Exception ThrowWithFrames(int frames)
    {
        var baseline = new StackTrace(Capture(10), fNeedFileInfo: false).FrameCount;
        var depth = 10 + (frames - baseline);
        var exception = Capture(depth);
        Assert.Equal(frames, new StackTrace(exception, fNeedFileInfo: false).FrameCount);
        return exception;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception Capture(int depth)
    {
        try
        {
            ThrowDeep(depth);
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }

        return new UnreachableException();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowDeep(int depth)
    {
        if (depth <= 0)
        {
            throw new InvalidOperationException("deep");
        }

        ThrowDeep(depth - 1);
        s_sink++;
    }

    [GeneratedRegex(@"\.cs\b")]
    private static partial Regex SourceFileName();
}

// A made-up generic exception type, whose name must not carry its type argument.
internal sealed class GenericProbeException<T> : Exception;
