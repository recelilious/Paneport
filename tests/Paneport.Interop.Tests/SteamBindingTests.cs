// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Text;
using Xunit;

namespace Paneport.Interop.Tests;

// The Steam group of version 1.19 against the host test library: a synthetic token crosses as bytes,
// is taken once and leaves the host's storage zero. The host of these tests never runs a session, so
// a test export takes the token in the Dock host's place. The CTest suite
// (tests/native/test_steam_token.c) checks the session's part.
public sealed class SteamBindingTests(HostFixture host)
{
    private const int WaitMilliseconds = 10000;

    private static byte[] Token => "synthetic-token-of-the-binding-tests"u8.ToArray();

    [Fact]
    public void ATokenCrossesAndIsTakenOnce()
    {
        HostSteam.SetToken(Token);
        Assert.False(HostTestExports.IsSteamTokenZeroed());

        var buffer = new byte[HostSteam.MaxTokenBytes];
        var size = HostTestExports.TakeSteamToken(buffer);
        Assert.Equal(Token, buffer[..size]);
        Assert.True(HostTestExports.IsSteamTokenZeroed());
        Assert.Equal(0, HostTestExports.TakeSteamToken(buffer));
    }

    [Fact]
    public void ClearingWorksWithAndWithoutAToken()
    {
        HostSteam.SetToken(Token);
        HostSteam.ClearToken();
        Assert.True(HostTestExports.IsSteamTokenZeroed());
        HostSteam.ClearToken();
        Assert.Equal(0, HostTestExports.TakeSteamToken(new byte[HostSteam.MaxTokenBytes]));
    }

    [Fact]
    public void TheBoundsAreTheHosts()
    {
        var longest = new byte[HostSteam.MaxTokenBytes];
        Array.Fill(longest, (byte)'x');
        HostSteam.SetToken(longest);

        // Each refusal leaves the token that was there.
        Assert.Throws<ArgumentException>(() => HostSteam.SetToken([]));
        var refused = Assert.Throws<HostException>(() => HostSteam.SetToken(new byte[HostSteam.MaxTokenBytes + 1]));
        Assert.Equal(HostStatus.InvalidArgument, refused.Status);
        var small = Assert.Throws<HostException>(() => HostTestExports.TakeSteamToken(new byte[16]));
        Assert.Equal(HostStatus.InvalidArgument, small.Status);

        var buffer = new byte[HostSteam.MaxTokenBytes];
        Assert.Equal(longest.Length, HostTestExports.TakeSteamToken(buffer));
        Assert.Equal(longest, buffer);
    }

    // A start that fails before any session leaves no token for a later one.
    [Fact]
    public void AFailedStartDropsTheToken()
    {
        HostSteam.SetToken(Token);
        Assert.Throws<HostException>(() => host.Main.Run(() => HostSession.Start(new HostSessionOptions
        {
            PrefixFolder = "/nonexistent-paneport-prefix",
            RuntimeFolder = "/nonexistent-paneport-runtime",
        })));
        Assert.True(HostTestExports.IsSteamTokenZeroed());
    }

    [Fact]
    public void NoLineAndNoErrorTellsOfTheToken()
    {
        const string End = "the end of the Steam token's lines";
        var text = Encoding.UTF8.GetString(Token);
        using var lines = new BlockingCollection<string>();
        host.Main.Run(() => NativeHost.SetLogHandler(line => lines.Add(line.Text)));
        try
        {
            HostSteam.SetToken(Token);
            var tooLong = new byte[HostSteam.MaxTokenBytes + 1];
            Token.CopyTo(tooLong, 0);
            var refused = Assert.Throws<HostException>(() => HostSteam.SetToken(tooLong));
            Assert.DoesNotContain(text, refused.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("16385", refused.ToString(), StringComparison.Ordinal);
            HostTestExports.TakeSteamToken(new byte[HostSteam.MaxTokenBytes]);
            HostSteam.SetToken(Token);
            HostSteam.ClearToken();
            HostTestExports.Log(HostLogLevel.Information, End);

            // Lines of the other tests may come between.
            string? line;
            do
            {
                Assert.True(lines.TryTake(out line, WaitMilliseconds, TestContext.Current.CancellationToken));
                Assert.DoesNotContain(text, line, StringComparison.Ordinal);
            }
            while (line != End);
        }
        finally
        {
            host.Main.Run(() => NativeHost.SetLogHandler(null));
        }
    }
}
