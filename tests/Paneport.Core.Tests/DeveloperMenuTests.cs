// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// The device test flavor's menu, compiled into this project because the flavor itself builds only
// with the iOS workload.
public sealed class DeveloperMenuTests
{
    // On 2026-12-03 the Steam gate page could not be made on the device, and the exception ended the
    // app with nothing to report.
    [Fact]
    public async Task APageThatCannotBeMadeShowsWhyInsteadOfEndingTheApp()
    {
        var navigator = new FakeNavigator();
        var log = new RecordingLog();
        var menu = new DeveloperMenuViewModel(navigator, [new DeveloperEntry("Steam gate", "A page.", Fail)], log);

        await menu.OpenCommand.ExecuteAsync(menu.Entries[0]);

        var page = Assert.IsType<DeveloperToolViewModel>(Assert.Single(navigator.Pushed));
        Assert.Equal("Steam gate", page.Header);
        Assert.StartsWith("FAIL: System.InvalidOperationException\n", page.Result, StringComparison.Ordinal);
        Assert.Contains($"{nameof(DeveloperMenuTests)}.{nameof(Fail)}", page.Result, StringComparison.Ordinal);
        Assert.Contains("Caused by System.PlatformNotSupportedException: no such API", page.Result, StringComparison.Ordinal);
        Assert.Contains("System.PlatformNotSupportedException", Assert.Single(log.Lines).Message, StringComparison.Ordinal);

        // Any other exception's message can hold a path or an account name.
        Assert.DoesNotContain("a message", page.Result + log.Lines[0].Message, StringComparison.Ordinal);
    }

    private static PageViewModel Fail() =>
        throw new InvalidOperationException("a message", new PlatformNotSupportedException("no such API"));
}
