// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Steam.SignIn;
using Paneport.Steam.Tests.Fakes;
using Paneport.Tests.Shared;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// With Chinese texts, the sign-in's problem is Chinese and the log stays English (app-shell.md
// section 5.1).
public sealed class ChineseSteamLogTests
{
    [Fact]
    public async Task AFailedSignInIsSaidInChineseAndLoggedInEnglish()
    {
        using var chinese = EnglishTexts.Chinese();
        using var kit = new SteamTestKit();
        kit.Authenticator.RefuseStart = SteamResult.InvalidPassword;
        var attempt = (SignInFlow)kit.Service.StartPasswordSignIn(
            kit.Samples.AccountName, kit.Samples.Password, SignInConfirmation.ApproveInSteamApp);
        await kit.UntilRequested(FakeConnection.Connect, 1);
        kit.Connection.Listener.OnConnected();

        var result = await attempt.Completion.WaitAsync(SteamTestKit.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SignInTexts.WrongPassword, result.Problem);
        Assert.Contains(result.Problem!, character => character is >= '一' and <= '鿿');
        Assert.Contains(kit.AppLog.Lines, line => line.Message.Contains("The account name or the password is wrong.", StringComparison.Ordinal));
        Assert.All(kit.AppLog.Lines, line => Assert.DoesNotContain(line.Message, character => character is >= '　'));
    }
}
