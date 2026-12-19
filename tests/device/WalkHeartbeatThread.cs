// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text;
using Avalonia.Threading;

namespace Paneport.DeviceTest;

// The iOS-only part of the walk's heartbeat: the thread, the file and the post to the UI thread. The
// line and the ping are WalkHeartbeat's. It starts only in a launch that runs the walk (PageWalk), and
// writes Library/Caches/Paneport/walk-heartbeat.txt next to page-walk.txt, one line each second,
// through a stream without a buffer as the walk writes its own file, so that the last line is on disk
// when the runner reads it after the app is stuck. The thread is its own, not the pool's and not a
// timer's, so that a starved pool or a blocked UI thread cannot stop it. It takes no lock, calls no
// host and no memory sampler, and ends no app: a failure only costs the line.
internal static class WalkHeartbeatThread
{
    private const string FileName = "walk-heartbeat.txt";
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(1);

    public static void Start(string cachesFolder)
    {
        var path = Path.Combine(cachesFolder, FileName);
        var thread = new Thread(() => Run(path)) { IsBackground = true, Name = "walk-heartbeat" };
        thread.Start();
    }

    private static void Run(string path)
    {
        FileStream? stream = null;
        var heartbeat = new WalkHeartbeat(
            () => DateTimeOffset.UtcNow,
            line =>
            {
                if (stream is null)
                {
                    _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, bufferSize: 0);
                }

                stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
            },
            () => new WalkHeartbeatReading(
                GC.CollectionCount(0),
                GC.CollectionCount(1),
                GC.CollectionCount(2),
                GC.GetTotalMemory(forceFullCollection: false),
                Environment.WorkingSet),
            ping => Dispatcher.UIThread.Post(ping),
            WalkMarks.Shared);
        var clock = Stopwatch.StartNew();
        var beat = 0L;
        while (true)
        {
            try
            {
                heartbeat.Tick();
            }
            catch (Exception)
            {
                // Tick keeps its own failures; nothing may end the app.
            }

            // Beats on the clock, not drifting by the time each one takes.
            beat++;
            var wait = (s_interval * beat) - clock.Elapsed;

            // After a stall of more than a beat the missed beats are skipped, not written at once.
            if (wait < -s_interval)
            {
                beat = (long)(clock.Elapsed / s_interval);
                wait = (s_interval * beat) - clock.Elapsed;
            }

            Thread.Sleep(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
        }
    }
}
