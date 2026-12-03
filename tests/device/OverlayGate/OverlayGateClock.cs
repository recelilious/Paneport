// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;

namespace Paneport.DeviceTest;

// One monotonic clock for the gate's own times (the age of a trail dot, the length of a run), so
// that no time of UIKit's or Core Animation's is compared with another base.
internal static class OverlayGateClock
{
    public static double Seconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}
