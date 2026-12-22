// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Gates;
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

    // L2 steps 1 and 2: the developer screen gives the build, the device, the memory limit with the
    // Game Mode level and the entitlements, as Diagnostics does, read when the screen is shown and
    // again at each copy.
    [Fact]
    public void TheMenuShowsTheBuildAndTheDevice()
    {
        var services = new FakeServices();
        services.Entitlements =
        [
            new EntitlementReading("com.apple.developer.kernel.increased-memory-limit", true, EntitlementSourceState.Read, true, EntitlementSourceState.Read),
        ];
        var sources = services.ToDiagnosticsSources();
        var redactor = new PersonalDataRedactor(["iPhone"]);
        var menu = new DeveloperMenuViewModel(
            new FakeNavigator(), [], services.Log,
            () => BuildAndDeviceText.Of(new DiagnosticsViewModel(services.Host, sources, services.Log), redactor));

        menu.NotifyShown();

        Assert.Equal(
            [
                "Build",
                "Commit: 0123456789abcdef0123456789abcdef01234567",
                "Version: 0.1.0 (7)",
                "Configuration: Release",
                "Runtime: CoreCLR 11.0.1",
                "Compilation: Composite ReadyToRun",
                "Interpreter: On, for code that is not precompiled",
                "Host import: Framework",
                "Crash chaining: " + CrashChainingState.NotCalled.Description,
                "Device",
                "Model identifier: iPhone18,1",
                "iOS version: 26.1",
                "iOS build: 23B85",
                "Memory limit: 6,144 MB",
                "Game Mode level: Not reached",
                "Entitlements",
                "increased-memory-limit: " + services.Entitlements[0].Description,
            ],
            menu.BuildAndDevice!.Split('\n'));

        services.Host.Budget = new MemoryBudget(
            limitBytes: 8_192 * MemoryLimitCheck.BytesPerMegabyte,
            availableBytes: 7_000 * MemoryLimitCheck.BytesPerMegabyte,
            footprintBytes: 1_024 * MemoryLimitCheck.BytesPerMegabyte,
            gameModeLevelReached: true);
        services.Memory.Sample();
        var copied = menu.RefreshBuildAndDevice()!.Split('\n');

        Assert.Contains("Memory limit: 8,192 MB", copied);
        Assert.Contains("Game Mode level: Reached", copied);
        Assert.Equal(copied, menu.BuildAndDevice!.Split('\n'));
    }

    // S2.0.2: what the menu copies holds no personal data, whatever its parts say.
    [Fact]
    public void TheCopiedBuildAndDeviceHoldNoPersonalData()
    {
        var services = new FakeServices();
        services.Build = services.Build with { HostImport = $"Framework, built for {PlantedPersonalData.DeviceName}" };
        var diagnostics = new DiagnosticsViewModel(services.Host, services.ToDiagnosticsSources(), services.Log);

        var text = BuildAndDeviceText.Of(diagnostics, PlantedPersonalData.Redactor());

        Assert.DoesNotContain(PlantedPersonalData.DeviceName, text, StringComparison.Ordinal);
        Assert.Contains("\nCommit: 0123456789abcdef0123456789abcdef01234567\n", text, StringComparison.Ordinal);
        Assert.Contains("\nModel identifier: iPhone18,1\n", text, StringComparison.Ordinal);
    }

    private static PageViewModel Fail() =>
        throw new InvalidOperationException("a message", new PlatformNotSupportedException("no such API"));
}
