// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;

namespace Paneport.UI.Tests;

// Helpers for the tests of the Steam pages: the shell over the Steam fakes at a phone's size, and
// the controls of a page by name. Not a test.
internal static class SteamPageKit
{
    // A phone held upright, 402 by 874 points.
    public const double PhoneWidth = 402;
    public const double PhoneHeight = 874;

    public static FakeServices Fakes(bool signedIn = false)
    {
        var fakes = new FakeServices { UseSteamLibrary = true };
        if (signedIn)
        {
            SignIn(fakes);
        }

        return fakes;
    }

    public static void SignIn(FakeServices fakes)
    {
        fakes.Steam.SignInState = SteamSignInState.SignedIn;
        fakes.Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, SignInSaved: true, SteamTransport.None, Problem: null);
    }

    public static ShellHarness Show(FakeServices fakes, double width = PhoneWidth, double height = PhoneHeight) =>
        ShellHarness.Show(fakes, width, height);

    // The control of a page by its name; throws when the page has none.
    public static T Named<T>(Visual page, string name)
        where T : Control =>
        page.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    public static Button Button(Visual page, string name) => Named<Button>(page, name);

    // Whether the control is shown: visible itself and in every parent.
    public static bool IsShown(Visual page, string name) =>
        page.GetVisualDescendants().OfType<Control>().Any(control => control.Name == name && control.IsEffectivelyVisible);

    public static IEnumerable<Button> Rows(Visual page) =>
        page.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("title"));

    // A tap on a control that may lie below the screen: the page scrolls to it first.
    public static void Tap(ShellHarness harness, Control control)
    {
        control.BringIntoView();
        harness.Settle();
        harness.Click(control);
    }

    // Opens a page on the shell the way the page that opens it does.
    public static async Task PushAsync(ShellHarness harness, PageViewModel page)
    {
        await harness.Shell.PushAsync(page, CancellationToken.None);
        harness.Flush();
        Dispatcher.UIThread.RunJobs();
    }
}

// Small helpers on controls that the tests of the Steam pages share.
internal static class SteamPageControlExtensions
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Visual root)
        where T : Visual =>
        root.GetVisualDescendants().OfType<T>();
}
