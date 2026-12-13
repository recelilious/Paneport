// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Jit;

/// <summary>
/// Tells how long ago the debugger detached, which the phase 1 gate counts from (C-0012 section 3).
/// </summary>
/// <remarks>
/// The host enters <see cref="JitState.Verifying"/> once the debugger has left, so in
/// <see cref="JitState.Ready"/> the detach lies the verification's time and the time in the state
/// back. The moment is fixed at the first such reading and compared with the wall clock from then
/// on, because the host's monotonic clock may stop while the phone sleeps in the background. UI thread.
/// </remarks>
public sealed class DetachClock
{
    private readonly JitFlow _jit;
    private readonly TimeProvider _time;

    /// <summary>Creates the clock and starts to follow the JIT flow.</summary>
    /// <param name="jit">The app's JIT flow.</param>
    /// <param name="time">The wall clock.</param>
    public DetachClock(JitFlow jit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(jit);
        ArgumentNullException.ThrowIfNull(time);
        _jit = jit;
        _time = time;
        _jit.Changed += (_, _) => Observe();
        Observe();
    }

    /// <summary>Gets when the debugger detached, in UTC, or null while the pool is not ready.</summary>
    public DateTimeOffset? DetachedAt { get; private set; }

    /// <summary>Gets the time since the debugger detached, or null while the pool is not ready.</summary>
    public TimeSpan? SinceDetach => DetachedAt is { } at ? _time.GetUtcNow() - at : null;

    /// <summary>Writes a time since the detach as <c>mm:ss.f</c>, with more digits for the minutes when needed.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The text.</returns>
    public static string Text(TimeSpan time) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(long)time.TotalMinutes:00}:{time.Seconds:00}.{time.Milliseconds / 100}");

    private void Observe()
    {
        if (DetachedAt is null && _jit.Status is { State: JitState.Ready } status)
        {
            DetachedAt = _time.GetUtcNow() - TimeSpan.FromMilliseconds(status.InStateMilliseconds + status.VerifyingMilliseconds);
        }
    }
}
