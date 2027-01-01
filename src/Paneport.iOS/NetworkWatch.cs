// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Network;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// Follows the system's network path (NWPathMonitor) and writes what it is into the log, when it
// starts and at each change of what the line says, so that a connection that fails can be told from
// a network that was away (steam-service.md section 8). The line names no interface and no address.
// It also says when the network came back or became another one, so that the Steam session tries
// again at once (section 4). It asks for no permission.
// Not yet verified on device.
internal sealed class NetworkWatch : IDisposable
{
    private const string LogSource = nameof(NetworkWatch);

    private readonly ILog _log;
    private readonly DispatchQueue _queue = new("paneport.network-watch");
    private readonly NWPathMonitor _monitor = new();

    // Read and written on the queue only.
    private string? _last;

    public NetworkWatch(ILog log)
    {
        _log = log;
        _monitor.SetQueue(_queue);
        _monitor.SnapshotHandler = Note;
        _monitor.Start();
    }

    // The network came back, or became another one. Raised on the queue.
    public event EventHandler? Changed;

    public void Dispose()
    {
        _monitor.Cancel();
        _monitor.Dispose();
        _queue.Dispose();
    }

    // Called on the queue, which is serial, with the first path right after the start. An exception
    // that left a system's callback would end the app.
    private void Note(NWPath path)
    {
        try
        {
            var status = StatusOf(path.Status);
            var line = NetworkPathText.Describe(
                status,
                wifi: path.UsesInterfaceType(NWInterfaceType.Wifi),
                cellular: path.UsesInterfaceType(NWInterfaceType.Cellular),
                wired: path.UsesInterfaceType(NWInterfaceType.Wired),
                loopback: path.UsesInterfaceType(NWInterfaceType.Loopback),
                other: path.UsesInterfaceType(NWInterfaceType.Other),
                dns: path.HasDns,
                ipv4: path.HasIPV4,
                ipv6: path.HasIPV6,
                constrained: path.IsConstrained);
            if (line != _last)
            {
                var worthATry = NetworkPathText.IsWorthATry(_last, line, status);
                _last = line;
                _log.Write(LogLevel.Information, LogSource, line);
                if (worthATry)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the network path failed with {exception.GetType().Name}.");
        }
    }

    private static NetworkPathStatus StatusOf(NWPathStatus status) => status switch
    {
        NWPathStatus.Satisfied => NetworkPathStatus.Satisfied,
        NWPathStatus.Unsatisfied => NetworkPathStatus.Unsatisfied,
        NWPathStatus.Satisfiable => NetworkPathStatus.Satisfiable,
        _ => NetworkPathStatus.Unknown,
    };
}
