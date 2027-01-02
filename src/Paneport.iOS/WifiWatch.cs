// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Network;
using Paneport.Core.Logging;
using Paneport.Core.Receiving;

namespace Paneport.IOS;

// Tells the source of the phone's address which interface the Wi-Fi is, and when the Wi-Fi changed
// (docs/design/receiving.md section 3). iOS's monitor of the Wi-Fi alone names it also while a VPN is on, over whose
// own interface every other path leads. It asks for no permission.
// Not yet verified on device.
internal sealed class WifiWatch : IDisposable
{
    private readonly PhoneAddressSource _addresses;
    private readonly ILog _log;
    private readonly DispatchQueue _queue = new("paneport.wifi-watch");
    private readonly NWPathMonitor _monitor = new(NWInterfaceType.Wifi);

    public WifiWatch(PhoneAddressSource addresses, ILog log)
    {
        _addresses = addresses;
        _log = log;
        _monitor.SetQueue(_queue);
        _monitor.SnapshotHandler = Note;
        _monitor.Start();
    }

    public void Dispose()
    {
        _monitor.Cancel();
        _monitor.Dispose();
        _queue.Dispose();
    }

    // Called on the queue. An exception that left a system's callback would end the app.
    private void Note(NWPath path)
    {
        try
        {
            string? wifi = null;
            path.EnumerateInterfaces((NWInterface found) =>
            {
                wifi = found.InterfaceType == NWInterfaceType.Wifi ? found.Name : null;
                return wifi is null;
            });
            _addresses.NoteWifi(wifi);
        }
        catch (Exception exception)
        {
            _log.Write(
                LogLevel.Warning, nameof(WifiWatch), $"Reading the Wi-Fi failed with {exception.GetType().Name}.");
        }
    }
}
