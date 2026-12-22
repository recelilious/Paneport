// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;

namespace Paneport.Core.Memory;

/// <summary>
/// The launch check of the governor policy (docs/design/memory.md section 6): a title is refused
/// when what the launch needs exceeds the memory limit. It runs before JIT is set up, so it counts
/// the pool that the launch will request.
/// </summary>
public static class LaunchMemoryCheck
{
    /// <summary>
    /// What a session adds to the footprint before the game's first process starts. Not yet
    /// measured on the device: M6.6 measures it with the test title and corrects it.
    /// </summary>
    public const ulong SessionStartBytes = 512 * MemoryLimitCheck.BytesPerMegabyte;

    /// <summary>The safety margin: a choice without a measured basis yet (docs/design/memory.md section 11).</summary>
    public const ulong MarginBytes = 384 * MemoryLimitCheck.BytesPerMegabyte;

    /// <summary>The limit that Game Mode gives, about 8,192 MB (C-0005 section 2).</summary>
    public const ulong GameModeLimitBytes = 8_192 * MemoryLimitCheck.BytesPerMegabyte;

    /// <summary>How long the check waits for Game Mode when a title fits only at its level.</summary>
    public static readonly TimeSpan GameModeWait = TimeSpan.FromSeconds(10);

    /// <summary>How often the check reads the limit while it waits.</summary>
    public static readonly TimeSpan GameModePollInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>Checks one reading, without waiting.</summary>
    /// <param name="status">The reading.</param>
    /// <param name="memoryEstimateMiB">The title's estimate, or null when it has none.</param>
    /// <param name="jitPoolMiB">The title's pool size, or null for the default (C-0006 section 4).</param>
    /// <returns>The result.</returns>
    public static LaunchMemoryResult Evaluate(MemoryStatus status, int? memoryEstimateMiB, int? jitPoolMiB)
    {
        var budget = status.Budget;
        if (memoryEstimateMiB is not { } estimate)
        {
            return new(LaunchMemoryVerdict.NoEstimate, null, budget.LimitBytes, budget.GameModeLevelReached);
        }

        // Without available memory the limit would be the footprint alone: the system gives no
        // figure to a process that is not an app (process_and_memory_model.md Q5).
        if (budget.AvailableBytes == 0)
        {
            return new(LaunchMemoryVerdict.LimitUnknown, null, budget.LimitBytes, budget.GameModeLevelReached);
        }

        var needs = new LaunchMemoryNeeds(
            budget.FootprintBytes,
            status.JitPoolBytes == 0 ? PoolBytes(jitPoolMiB, budget.LimitBytes) : 0,
            SessionStartBytes,
            (ulong)Math.Max(estimate, 0) * MemoryLimitCheck.BytesPerMegabyte,
            MarginBytes);
        var verdict = needs.TotalBytes <= budget.LimitBytes ? LaunchMemoryVerdict.Fits : LaunchMemoryVerdict.DoesNotFit;
        return new(verdict, needs, budget.LimitBytes, budget.GameModeLevelReached);
    }

    /// <summary>
    /// Checks the host's reading now, and waits for up to <see cref="GameModeWait"/> when the title
    /// does not fit but would at the Game Mode level, which iOS may grant a few seconds after the
    /// app comes to the front.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="memoryEstimateMiB">The title's estimate, or null when it has none.</param>
    /// <param name="jitPoolMiB">The title's pool size, or null for the default.</param>
    /// <param name="time">The clock.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The result of the last reading.</returns>
    /// <exception cref="NativeHostException">The host did not give a reading.</exception>
    public static async Task<LaunchMemoryResult> CheckAsync(
        IRuntimeHost host, int? memoryEstimateMiB, int? jitPoolMiB, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(time);

        var began = time.GetTimestamp();
        var result = Evaluate(host.GetMemoryStatus(), memoryEstimateMiB, jitPoolMiB);
        while (CouldFitInGameMode(result) && time.GetElapsedTime(began) < GameModeWait)
        {
            await Task.Delay(GameModePollInterval, time, cancellationToken).ConfigureAwait(false);
            result = Evaluate(host.GetMemoryStatus(), memoryEstimateMiB, jitPoolMiB);
        }

        return result;
    }

    // Only a limit near the one that the entitlement gives can grow to the Game Mode level.
    private static bool CouldFitInGameMode(LaunchMemoryResult result) =>
        result is { Verdict: LaunchMemoryVerdict.DoesNotFit, GameModeLevelReached: false, Needs: { } needs }
        && !MemoryLimitCheck.IsFarBelowExpected(result.LimitBytes)
        && needs.TotalBytes <= GameModeLimitBytes;

    /// <summary>
    /// Gives the size of the pool request of C-0006 section 4 in MiB: the title's or the default, within the
    /// minimum and the maximum, and never more than one eighth of the limit.
    /// </summary>
    /// <param name="jitPoolMiB">The title's pool size, or null for the default.</param>
    /// <param name="limitBytes">The memory limit.</param>
    /// <returns>The size that the request gets, in MiB.</returns>
    public static uint PoolMiB(int? jitPoolMiB, ulong limitBytes) =>
        (uint)(PoolBytes(jitPoolMiB, limitBytes) / MemoryLimitCheck.BytesPerMegabyte);

    // The size of the request of C-0006 section 4 in bytes.
    private static ulong PoolBytes(int? jitPoolMiB, ulong limitBytes)
    {
        var requested = Math.Clamp(jitPoolMiB ?? (int)JitPool.DefaultMiB, (int)JitPool.MinimumMiB, (int)JitPool.MaximumMiB);
        var bytes = Math.Min((ulong)requested * MemoryLimitCheck.BytesPerMegabyte, limitBytes / 8);
        return Math.Max(bytes, JitPool.MinimumMiB * MemoryLimitCheck.BytesPerMegabyte);
    }
}
