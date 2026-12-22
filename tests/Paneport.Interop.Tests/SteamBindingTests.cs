// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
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

    // The token repeats a short piece, so that a line with a part of it shows too, and its length is a
    // number that no other line of the host holds.
    [Fact]
    public void NoLineAndNoErrorTellsOfTheToken()
    {
        const string End = "the end of the Steam token's lines";
        const string Piece = "s1lent-b1nding-";
        const int Length = 13579;
        var token = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(Piece, (Length / Piece.Length) + 1)))[..Length];
        var tooLong = new byte[HostSteam.MaxTokenBytes + 1];
        token.CopyTo(tooLong, 0);

        // A length counts as told when it is a number of its own, not a part of an address.
        var telling = new Regex($"{Piece}|(?<![0-9A-Za-z])({Length}|{tooLong.Length})(?![0-9A-Za-z])", RegexOptions.CultureInvariant);
        Assert.Matches(telling, $"a token of {Length} bytes");
        Assert.DoesNotMatch(telling, $"at 0x1{Length}000");
        using var lines = new BlockingCollection<string>();
        host.Main.Run(() => NativeHost.SetLogHandler(line => lines.Add(line.Text)));
        try
        {
            HostSteam.SetToken(token);
            var refused = Assert.Throws<HostException>(() => HostSteam.SetToken(tooLong));
            Assert.DoesNotMatch(telling, refused.ToString());
            var small = Assert.Throws<HostException>(() => HostTestExports.TakeSteamToken(new byte[16]));
            Assert.DoesNotMatch(telling, small.ToString());
            Assert.Equal(Length, HostTestExports.TakeSteamToken(new byte[HostSteam.MaxTokenBytes]));
            HostSteam.SetToken(token);
            HostSteam.ClearToken();
            HostTestExports.Log(HostLogLevel.Information, End);

            // Lines of the other tests may come between.
            string? line;
            do
            {
                Assert.True(lines.TryTake(out line, WaitMilliseconds, TestContext.Current.CancellationToken));
                Assert.DoesNotMatch(telling, line);
            }
            while (line != End);
        }
        finally
        {
            host.Main.Run(() => NativeHost.SetLogHandler(null));
        }
    }
}
