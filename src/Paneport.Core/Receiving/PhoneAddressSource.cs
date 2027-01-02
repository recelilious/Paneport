// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Paneport.Core.Logging;

namespace Paneport.Core.Receiving;

/// <summary>An address of one of the phone's network interfaces.</summary>
/// <param name="Interface">The interface's name, such as <c>en0</c>.</param>
/// <param name="Address">The address.</param>
/// <param name="PrefixLength">How many of its bits name the network.</param>
public sealed record InterfaceAddress(string Interface, IPAddress Address, int PrefixLength);

/// <summary>
/// Finds the address at which a computer in the same network reaches an iPhone: that of the Wi-Fi,
/// else that of the phone's own hotspot. It looks on a worker thread, whenever it is asked and
/// whenever the head says that the Wi-Fi changed, and gives what the last look found.
/// </summary>
public sealed class PhoneAddressSource : ILocalAddressSource
{
    // The Wi-Fi of every iPhone so far, for the time in which iOS has not named it.
    private const string UsualWifi = "en0";

    // The interfaces over which an iPhone shares its own connection are named bridge100 and so on.
    private const string Hotspot = "bridge";

    private readonly Func<IReadOnlyList<InterfaceAddress>> _read;
    private readonly ILog _log;
    private volatile LocalAddress? _found;
    private volatile string? _wifi;

    // How many looks were asked for since the one that runs began.
    private int _wanted;
    private bool _hasFailed;

    /// <summary>Creates the source, which looks for the first time at once.</summary>
    /// <param name="log">The log. It gets no address.</param>
    public PhoneAddressSource(ILog log)
        : this(log, ReadAll)
    {
    }

    internal PhoneAddressSource(ILog log, Func<IReadOnlyList<InterfaceAddress>> read)
    {
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
        _read = read;
        Look();
    }

    /// <inheritdoc/>
    public LocalAddress? Current
    {
        get
        {
            Look();
            return _found;
        }
    }

    // Ends once the look that runs is over. It never fails.
    internal Task Looking { get; private set; } = Task.CompletedTask;

    /// <summary>Takes the name that iOS gives the Wi-Fi now, and looks again. Any thread.</summary>
    /// <param name="wifi">The interface's name, or null without a Wi-Fi.</param>
    public void NoteWifi(string? wifi)
    {
        _wifi = wifi;
        Look();
    }

    // Mobile data (pdp_ip0), which also has private addresses, and a VPN (utun3), which JIT needs, are never
    // chosen: no computer reaches the phone there. An address that the phone gave itself, because nobody else
    // did, comes last.
    internal static LocalAddress? Choose(IEnumerable<InterfaceAddress> addresses, string? wifi)
    {
        var name = wifi ?? UsualWifi;
        var usable = addresses.Where(IsUsable).ToList();
        var found = usable.Find(address => address.Interface == name && !IsOwnMaking(address.Address))
            ?? usable.Find(address => address.Interface.StartsWith(Hotspot, StringComparison.Ordinal))
            ?? usable.Find(address => address.Interface == name);
        return found is null ? null : new LocalAddress(found.Address, found.PrefixLength);
    }

    private static bool IsUsable(InterfaceAddress address) =>
        address.Address.AddressFamily == AddressFamily.InterNetwork
        && !IPAddress.IsLoopback(address.Address)
        && !address.Address.Equals(IPAddress.Any)
        && address.PrefixLength > 0;

    // The range of RFC 3927.
    private static bool IsOwnMaking(IPAddress address) => address.GetAddressBytes() is [169, 254, ..];

    private static IReadOnlyList<InterfaceAddress> ReadAll() =>
    [
        .. from network in NetworkInterface.GetAllNetworkInterfaces()
           from address in network.GetIPProperties().UnicastAddresses
           where address.Address.AddressFamily == AddressFamily.InterNetwork
           select new InterfaceAddress(network.Name, address.Address, address.PrefixLength),
    ];

    private void Look()
    {
        if (Interlocked.Increment(ref _wanted) == 1)
        {
            Looking = Task.Run(LookNow);
        }
    }

    // What was asked for during a look may have changed after it read, so it looks once more.
    private void LookNow()
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref _wanted);
            LocalAddress? found = null;
            try
            {
                found = Choose(_read(), _wifi);
            }
            catch (Exception exception)
            {
                // It is asked every second, so the log gets this once.
                if (!_hasFailed)
                {
                    _hasFailed = true;
                    _log.Write(
                        LogLevel.Warning,
                        nameof(PhoneAddressSource),
                        $"Reading the phone's addresses failed with {exception.GetType().Name}.");
                }
            }

            // The same object for the same address costs its readers nothing.
            if (found != _found)
            {
                _found = found;
            }
        }
        while (Interlocked.Add(ref _wanted, -seen) > 0);
    }
}
