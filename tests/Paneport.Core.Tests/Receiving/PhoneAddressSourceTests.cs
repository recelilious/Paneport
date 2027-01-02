// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Paneport.Core.Receiving;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

/// <summary>Which of the phone's addresses a computer gets (<c>docs/design/receiving.md</c> section 3).</summary>
public sealed class PhoneAddressSourceTests
{
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]

    // The VPN that JIT needs is on, and the phone has mobile data, which also has a private address.
    [InlineData("pdp_ip0=10,96,4,7/32 en0=192,168,1,23/24 utun4=10,7,0,2/24", "en0", "192,168,1,23/24")]
    [InlineData("pdp_ip0=10,96,4,7/32 utun4=10,7,0,2/24", null, null)]

    // The phone shares its own connection. A Wi-Fi comes first.
    [InlineData("pdp_ip0=10,96,4,7/32 bridge100=172,20,10,1/28 utun4=10,7,0,2/24", null, "172,20,10,1/28")]
    [InlineData("bridge100=172,20,10,1/28 en0=192,168,1,23/24", "en0", "192,168,1,23/24")]

    // iOS says which interface the Wi-Fi is. Until it does, it is the usual one.
    [InlineData("en0=169,254,9,9/16 en1=192,168,1,23/24", "en1", "192,168,1,23/24")]
    [InlineData("en2=10,0,0,5/24 en0=192,168,1,23/24", null, "192,168,1,23/24")]

    // Nobody gave the Wi-Fi an address: the one that the phone made for itself is better than none.
    [InlineData("en0=169,254,9,9/16 bridge100=172,20,10,1/28", "en0", "172,20,10,1/28")]
    [InlineData("en0=169,254,9,9/16", "en0", "169,254,9,9/16")]
    [InlineData("lo0=127,0,0,1/8 en0=0,0,0,0/24 en0=192,168,1,23/0", "en0", null)]
    [InlineData("", "en0", null)]
    public void TheWifiComesFirstThenTheHotspotAndNeverAnythingElse(string phone, string? wifi, string? expected) =>
        Assert.Equal(
            expected is null ? null : Parse("x=" + expected),
            PhoneAddressSource.Choose(Addresses(phone), wifi) is { } found
                ? new InterfaceAddress("x", found.Address, found.PrefixLength)
                : null);

    // It is asked on the UI thread, and the system may take its time.
    [Fact]
    public async Task ItAnswersWithTheLastLookAndLooksElsewhere()
    {
        using var answered = new SemaphoreSlim(0);
        var asking = Environment.CurrentManagedThreadId;
        var phone = "en0=192,168,1,23/24";
        var threads = new ConcurrentQueue<int>();
        var source = new PhoneAddressSource(_log, () =>
        {
            threads.Enqueue(Environment.CurrentManagedThreadId);
            var seen = Addresses(Volatile.Read(ref phone));
            Assert.True(answered.Wait(TimeSpan.FromSeconds(20), Token));
            return seen;
        });
        Assert.True(SpinWait.SpinUntil(() => !threads.IsEmpty, TimeSpan.FromSeconds(20)));
        Assert.NotEqual(asking, threads.First());

        // Asked while it looks, it says nothing yet and looks once more.
        Assert.Null(source.Current);
        answered.Release(2);
        await source.Looking.WaitAsync(Token);
        Assert.Equal(2, threads.Count);

        Volatile.Write(ref phone, "en0=10,0,0,8/24");
        Assert.Equal(new LocalAddress(new IPAddress([192, 168, 1, 23]), 24), source.Current);
        answered.Release();
        await source.Looking.WaitAsync(Token);
        answered.Release();
        Assert.Equal(new LocalAddress(new IPAddress([10, 0, 0, 8]), 24), source.Current);

        await source.Looking.WaitAsync(Token);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task TheNameOfTheWifiCountsAtOnce()
    {
        var source = new PhoneAddressSource(_log, () => Addresses("en0=192,168,1,23/24 en1=10,0,0,8/24"));
        await source.Looking.WaitAsync(Token);

        source.NoteWifi("en1");
        await source.Looking.WaitAsync(Token);

        Assert.Equal(new IPAddress([10, 0, 0, 8]), source.Current!.Address);
        await source.Looking.WaitAsync(Token);
    }

    [Fact]
    public async Task AFailureIsNoAddressAndIsLoggedOnceWithoutOne()
    {
        var fails = false;
        var source = new PhoneAddressSource(_log, () => Volatile.Read(ref fails)
            ? throw new InvalidOperationException("en0 192,168,1,23")
            : Addresses("en0=192,168,1,23/24"));
        await source.Looking.WaitAsync(Token);
        Assert.NotNull(source.Current);
        await source.Looking.WaitAsync(Token);

        Volatile.Write(ref fails, true);
        for (var times = 0; times < 3; times++)
        {
            source.NoteWifi("en0");
            await source.Looking.WaitAsync(Token);
        }

        Assert.Null(source.Current);
        await source.Looking.WaitAsync(Token);
        Assert.Equal(
            "Reading the phone's addresses failed with InvalidOperationException.",
            Assert.Single(_log.Lines).Message);
    }

    // The same code reads the addresses of this machine, whatever they are.
    [Fact]
    public async Task TheSystemsListIsRead()
    {
        var source = new PhoneAddressSource(_log);

        await source.Looking.WaitAsync(Token);

        Assert.Empty(_log.Lines);
    }

    private static IReadOnlyList<InterfaceAddress> Addresses(string phone) =>
        [.. phone.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse)];

    // "en0=10,0,0,8/24": the interface, the address, and how many of its bits name the network.
    private static InterfaceAddress Parse(string text)
    {
        var parts = text.Split('=', '/');
        return new InterfaceAddress(
            parts[0], IPAddress.Parse(parts[1].Replace(',', '.')), int.Parse(parts[2], CultureInfo.InvariantCulture));
    }
}
