// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Session;
using Paneport.Steam.SteamKit;
using Paneport.Steam.Tests.Fakes;
using SteamKit2;
using Xunit;
using static Paneport.Steam.Tests.Fakes.LibrarySamples;

namespace Paneport.Steam.Tests;

// S7.1.1: which licenses count, how the adapter maps SteamKit2's flags, and how the session keeps
// the last list, raises its change, forgets it at logoff and still serves the gate
// (library-and-downloads.md section 3).
public sealed class SteamLicenseTests : IDisposable
{
    private const uint Me = 1234;

    private readonly SteamTestKit _kit = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _kit.Dispose();

    [Theory]
    [InlineData(ELicenseFlags.RenewalFailed)]
    [InlineData(ELicenseFlags.Pending)]
    [InlineData(ELicenseFlags.Expired)]
    [InlineData(ELicenseFlags.CancelledByUser)]
    [InlineData(ELicenseFlags.CancelledByAdmin)]
    [InlineData(ELicenseFlags.CancelledByFriendlyFraudLock)]
    [InlineData(ELicenseFlags.NotActivated)]
    [InlineData(ELicenseFlags.PendingRefund)]
    [InlineData(ELicenseFlags.CancelledByPartner)]
    public void EachFlagThatEndsALicenseMakesItUnusable(ELicenseFlags flag)
    {
        Assert.Equal(SteamLicenseFlags.Unusable, SteamKitLicenses.Map(flag));
        Assert.Equal(SteamLicenseFlags.Unusable, SteamKitLicenses.Map(flag | ELicenseFlags.Renew));
        Assert.False(License(1, flags: SteamKitLicenses.Map(flag)).Counts(Me));
    }

    [Fact]
    public void ABorrowedLicenseIsMarkedAndNeverCounts()
    {
        var flags = SteamKitLicenses.Map(ELicenseFlags.Borrowed);

        Assert.Equal(SteamLicenseFlags.Borrowed, flags);
        Assert.False(License(1, flags: flags).Counts(Me));
    }

    [Theory]
    [InlineData(ELicenseFlags.None)]
    [InlineData(ELicenseFlags.Renew)]
    [InlineData(ELicenseFlags.LowViolenceContent)]
    [InlineData(ELicenseFlags.ImportedFromSteam2)]
    [InlineData(ELicenseFlags.ForceRunRestriction)]
    [InlineData(ELicenseFlags.RegionRestrictionExpired)]
    [InlineData(ELicenseFlags.ReleaseStateOverride)]
    [InlineData(ELicenseFlags.NonPermanent)]
    [InlineData(ELicenseFlags.PreferredOwner)]
    public void OtherFlagsLeaveALicenseUsable(ELicenseFlags flag)
    {
        Assert.Equal(SteamLicenseFlags.None, SteamKitLicenses.Map(flag));
        Assert.True(License(1, flags: SteamKitLicenses.Map(flag)).Counts(Me));
    }

    [Fact]
    public void TheSummaryOfAListSaysHowManyCountAndWhyTheOthersDoNot()
    {
        var text = SteamKitLicenses.Summarize(
            [
                (ELicenseFlags.None, 0),
                (ELicenseFlags.None, Me),
                (ELicenseFlags.Expired | ELicenseFlags.Renew, Me),
                (ELicenseFlags.Expired, 0),
                ((ELicenseFlags)0x10000, Me),
                (ELicenseFlags.Borrowed, Me + 1),
            ],
            Me);

        Assert.Equal(
            "Of 6 licenses 3 count, 1 belong to another account, and 2 of the account's own are ruled out by a flag. Flags of its own: Renew 1, Expired 2, 0x10000 1.",
            text);
    }

    [Fact]
    public void TheSummaryOfAListWithoutFlagsSaysSo() =>
        Assert.Equal(
            "Of 1 licenses 1 count, 0 belong to another account, and 0 of the account's own are ruled out by a flag. Flags of its own: none.",
            SteamKitLicenses.Summarize([(ELicenseFlags.None, Me)], Me));

    [Fact]
    public void ALicenseOfAnotherAccountDoesNotCount()
    {
        Assert.True(License(1, owner: 0).Counts(Me));
        Assert.True(License(1, owner: Me).Counts(Me));
        Assert.False(License(1, owner: Me + 1).Counts(Me));
    }

    [Fact]
    public void TheListGivesOnlyTheLicensesThatCount()
    {
        var list = new SteamLicenseList(Me, [License(1), License(2, owner: Me + 1), License(3, flags: SteamLicenseFlags.Unusable), License(4, owner: Me)]);

        Assert.Equal(4, list.Count);
        Assert.Equal([1u, 4u], list.Counting().Select(license => license.PackageId));
    }

    [Fact]
    public async Task TheSessionKeepsTheLastListAndRaisesAChangeForEachListAfterTheLogonsOwn()
    {
        await _kit.LogOnAsync();
        var changes = 0;
        _kit.Session.LicensesChanged += (_, _) => Interlocked.Increment(ref changes);
        Assert.Null(_kit.Session.LastLicenses);

        // The session's queue takes one list after the other, so a change for the first one would
        // have been counted before the second one's.
        _kit.SendLicenses(SteamTestKit.Own(1));
        _kit.SendLicenses(SteamTestKit.Own(1), SteamTestKit.Own(2));
        await SteamTestKit.Until(() => Volatile.Read(ref changes) > 0, "the second list");

        Assert.Equal(1, Volatile.Read(ref changes));
        Assert.Equal(2, _kit.Session.LastLicenses!.Count);
        Assert.Equal(2, (await _kit.Session.GetLicensesAsync(Token)).Count);
        Assert.Equal(_kit.Samples.AccountNumber, _kit.Session.LastLicenses.OwnAccountId);
    }

    // Each connection's first list belongs to its logon, also after a drop.
    [Fact]
    public async Task TheFirstListAfterAReconnectRaisesNoChange()
    {
        await _kit.LogOnAsync();
        _kit.SendLicenses(SteamTestKit.Own(1));
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is not null, "the first list");
        var changes = 0;
        _kit.Session.LicensesChanged += (_, _) => Interlocked.Increment(ref changes);

        _kit.Connection.Listener.OnDisconnected(userInitiated: false);
        await SteamTestKit.Until(() => _kit.Delays.Pending.Count == 1, "the wait before the next connection");
        var waiting = _kit.Session.GetLicensesAsync(Token);
        _kit.Delays.Release(Assert.Single(_kit.Delays.Pending));
        _kit.Connection.Listener.OnConnected();
        _kit.Connection.Listener.OnLoggedOn(SteamResult.OK);
        _kit.SendLicenses(SteamTestKit.Own(1), SteamTestKit.Own(2));

        Assert.Equal(2, (await waiting.WaitAsync(SteamTestKit.Patience, Token)).Count);
        _kit.SendLicenses(SteamTestKit.Own(3));
        await SteamTestKit.Until(() => Volatile.Read(ref changes) > 0, "the change");
        Assert.Equal(1, _kit.Session.LastLicenses!.Count);
        Assert.Equal(1, Volatile.Read(ref changes));
    }

    [Fact]
    public async Task AListThatCameWithAFailureIsIgnored()
    {
        await _kit.LogOnAsync();

        _kit.Connection.Listener.OnLicenseList(SteamResult.Fail, new SteamLicenseList(Me, [License(1)]));
        _kit.SendLicenses(SteamTestKit.Own(2));
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is not null, "the good list");

        Assert.Equal([2u], _kit.Session.LastLicenses!.Licenses.Select(license => license.PackageId));
    }

    [Fact]
    public async Task TheSessionForgetsTheListAtLogoff()
    {
        await _kit.LogOnAsync();
        _kit.SendLicenses(SteamTestKit.Own(1));
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is not null, "the list");

        _kit.Connection.Listener.OnLoggedOff(SteamResult.LoggedInElsewhere);

        await SteamTestKit.Until(() => _kit.Session.LastLicenses is null, "the logoff");
    }

    [Fact]
    public async Task TheSessionForgetsTheListAtSignOut()
    {
        await _kit.LogOnAsync();
        _kit.SendLicenses(SteamTestKit.Own(1));
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is not null, "the list");

        var signOff = _kit.Session.SignOffAsync(Token);
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is null, "the sign-off");
        _kit.Connection.Listener.OnLoggedOff(SteamResult.OK);
        _kit.Connection.Listener.OnDisconnected(userInitiated: true);
        await signOff.WaitAsync(SteamTestKit.Patience, Token);

        Assert.Null(_kit.Session.LastLicenses);
    }

    [Fact]
    public async Task TheGateStillCountsEveryLicenseThatSteamSent()
    {
        await _kit.LogOnAsync();
        _kit.SendLicenses(SteamTestKit.Own(1), License(2, flags: SteamLicenseFlags.Unusable), License(3, owner: Me + 1));

        Assert.Equal(3, await _kit.Gate.CountLicensesAsync(Token));
    }
}
