// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Xunit;

namespace Paneport.Core.Tests.Library;

/// <summary>Which program is chosen beforehand (<c>docs/design/native-pages.md</c> section 12).</summary>
public sealed class LikelyProgramTests
{
    // The programs are apart by a bar, in the order of the importer.
    [Theory]
    [InlineData("Orchard", "", null)]
    [InlineData("Orchard", "Unins000.exe|tool.exe", "tool.exe")]
    [InlineData("Orchard", "OrchardSetup.exe|bin/play.exe", "bin/play.exe")]
    [InlineData("Orchard", "Orchard_Crash_Reporter.exe|UnityCrashHandler64.exe|vc_redist.x64.exe|x/Updater.exe|x/y/play.exe", "x/y/play.exe")]
    [InlineData("Orchard", "DXSETUP.exe|GameConfig.exe|Installer.exe|dotnetfx.exe|UEPrereq.exe|z.exe", "z.exe")]
    [InlineData("Orchard Deluxe", "q.exe|orchard.exe", "orchard.exe")]
    [InlineData("Orchard", "x.exe|OrchardDeluxe.exe", "OrchardDeluxe.exe")]
    [InlineData("Orchard", "x.exe|y.exe|bin/orchard.exe", "x.exe")]
    [InlineData("Setupia", "x.exe|Setupia.exe", "Setupia.exe")]
    [InlineData("Setupia", "SetupiaGame.exe|bin/x.exe", "SetupiaGame.exe")]
    [InlineData("Crash Harbor", "x.exe|CrashHarbor.exe", "CrashHarbor.exe")]
    [InlineData("Orchard", "setup.exe|unins000.exe", "setup.exe")]
    [InlineData("Orchard", "tools/setup.exe|unins000.exe", "unins000.exe")]
    [InlineData("果园", "x.exe|果园.exe", "果园.exe")]
    [InlineData("Orchard", "c.exe|orchard.exe", "orchard.exe")]
    [InlineData("O", "x.exe|orchard.exe|o.exe", "o.exe")]
    [InlineData("Orchard", "Orchard Server.exe|Orchard.exe", "Orchard.exe")]
    [InlineData("Orchard Game", "game.exe|OrchardGame.exe", "OrchardGame.exe")]
    public void TheProgramIsNoHelperAndNamedLikeTheFolder(string folder, string programs, string? expected) =>
        Assert.Equal(expected, LikelyProgram.Of(programs.Split('|', StringSplitOptions.RemoveEmptyEntries), folder));
}
