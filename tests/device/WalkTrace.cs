// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;

namespace Paneport.DeviceTest;

// Breadcrumbs of the simulator walk from code that the walk does not own, such as the developer
// menu's read of the build and the device. The walk sets the sink, which writes to its own file
// without a buffer (PageWalk), so that a line is on disk before the next step runs even if that step
// blocks the UI thread for good. No sink is set in a normal launch, so a normal sitting gets no line
// and the steps cost one read of a field. Pure, which Paneport.Core.Tests compiles too.
internal static class WalkTrace
{
    private static volatile Action<string>? s_sink;

    // Set by the walk at its start; null takes the sink away.
    public static void SetSink(Action<string>? sink) => s_sink = sink;

    // Runs a step and, when a sink is set, writes a line before it, and one after it with the elapsed
    // milliseconds, or one with the type of the exception that it threw, which goes on.
    public static T Step<T>(string what, Func<T> work)
    {
        var sink = s_sink;
        if (sink is null)
        {
            return work();
        }

        sink($"{what}: begin");
        var clock = Stopwatch.StartNew();
        try
        {
            var result = work();
            sink(string.Create(CultureInfo.InvariantCulture, $"{what}: done in {clock.ElapsedMilliseconds} ms"));
            return result;
        }
        catch (Exception exception)
        {
            sink(string.Create(CultureInfo.InvariantCulture, $"{what}: failed after {clock.ElapsedMilliseconds} ms with {exception.GetType().Name}"));
            throw;
        }
    }
}
