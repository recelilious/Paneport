// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Steam.Tests.Fakes;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// The developer mode's pages stay English also where their texts come from the service, whose sentences
// a player's pages show in Chinese (app-shell.md section 5.1).
public sealed class ChineseDeveloperPageTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheSteamGatePageStaysEnglishOnAChinesePhone()
    {
        using var chinese = EnglishTexts.Chinese();
        using var kit = new SteamTestKit();
        var steps = new FakeSteamGateSteps { Failure = SteamStepException.Of(() => SteamTexts.NoAnswer) };
        var dispatcher = new FakeUiDispatcher();
        var build = new BuildStamp("0", "0.1.0", "Release", "Mono", "Full ahead-of-time", "Off", "Framework");
        var shown = new List<string>();

        // A sign-in that Steam refuses.
        kit.Authenticator.RefuseStart = SteamResult.InvalidPassword;
        var page = gatePage(resumedAtStart: null);
        page.AccountName = kit.Samples.AccountName;
        page.Password = kit.Samples.Password;
        var signIn = page.SignInCommand.ExecuteAsync(null);
        await kit.UntilRequested(FakeConnection.Connect, 1);
        kit.Connection.Listener.OnConnected();
        await signIn.WaitAsync(SteamTestKit.Patience, Token);
        dispatcher.RunPending();
        Collect(page, shown);

        // A saved sign-in whose logon Steam refuses.
        kit.Store.SignIn = kit.SampleSignIn();
        var resume = kit.Service.ResumeAsync(Token);
        await kit.UntilRequested(FakeConnection.LogOn, 1);
        kit.Connection.Listener.OnLoggedOn(SteamResult.AccessDenied);
        var refused = await resume.WaitAsync(SteamTestKit.Patience, Token);
        Assert.Equal(SignInOutcome.Failed, refused.Outcome);
        page = gatePage(Task.FromResult<SignInResult?>(refused));

        // A step that cannot run, after which the page reads the session's status.
        await page.CountLicensesCommand.ExecuteAsync(null);
        dispatcher.RunPending();
        Collect(page, shown);

        Assert.NotNull(page.StepProblem);
        Assert.NotNull(page.SessionProblem);
        var chineseTexts = shown.Where(text => text.Any(character => character is >= '　')).ToList();
        Assert.True(chineseTexts.Count == 0, "Chinese on the Steam gate page:\n" + string.Join('\n', chineseTexts));
        Assert.Contains(shown, text => text.Contains("The account name or the password is wrong.", StringComparison.Ordinal));

        SteamGateViewModel gatePage(Task<SignInResult?>? resumedAtStart) => new(
            kit.Service, steps, "Keychain", build, new FakeDeviceInfo(), memory: null, new PersonalDataRedactor([]), dispatcher, kit.AppLog, resumedAtStart);
    }

    // Every text that the page's view can bind to.
    private static void Collect(SteamGateViewModel page, List<string> texts) =>
        texts.AddRange(page.GetType().GetProperties()
            .Where(property => property.PropertyType == typeof(string) && property.Name is not (nameof(page.AccountName) or nameof(page.Password)))
            .Select(property => (string?)property.GetValue(page))
            .OfType<string>());
}
