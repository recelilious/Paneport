// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Steam;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

namespace Paneport.Core.Tests.Launch;

// S8.6.1: which program the launch options that Steam names leave, or why there is none (C-0008
// section 5).
public sealed class SteamProgramRuleTests
{
    private static SteamProgramChoice Choose(params SteamLaunchOption[] options) => SteamProgramRule.Choose(options, null);

    private static SteamProgramChoice Choose(SteamInstalledPaths installed, params SteamLaunchOption[] options) =>
        SteamProgramRule.Choose(options, installed);

    private static void AssertProgram(SteamProgramChoice choice, string path, string folder)
    {
        Assert.Null(choice.Problem);
        Assert.Equal(new SteamProgram(path, folder), choice.Program);
    }

    private static void AssertNone(SteamProgramChoice choice, string problem)
    {
        Assert.Null(choice.Program);
        Assert.Equal(problem, choice.Problem.ToString());
    }

    [Fact]
    public void WithoutALaunchOptionThereIsNoProgram() => AssertNone(Choose(), "NoLaunchOption");

    [Theory]
    [InlineData("bin\\lantern.exe", "bin/lantern.exe", "bin")]
    [InlineData("game/bin/Lantern.EXE", "game/bin/Lantern.EXE", "game/bin")]
    [InlineData("lantern.exe", "lantern.exe", "")]
    public void TheOnlyOptionGivesItsProgramWhichStartsInItsOwnFolder(string executable, string path, string folder) =>
        AssertProgram(Choose(Option(executable)), path, folder);

    [Theory]
    [InlineData("data", "data")]
    [InlineData("data\\x64\\", "data/x64")]
    [InlineData("", "bin")]
    public void TheWorkingFolderOfTheOptionComesBeforeTheProgramsOwn(string workingDirectory, string folder) =>
        AssertProgram(Choose(Option(workingDirectory: workingDirectory)), "bin/lantern.exe", folder);

    [Theory]
    [InlineData("..")]
    [InlineData("data/../..")]
    [InlineData("\\")]
    [InlineData("C:\\data")]
    public void AWorkingFolderThatIsNoPlainRelativePathGivesNoProgram(string workingDirectory) =>
        AssertNone(Choose(Option(workingDirectory: workingDirectory)), "BadWorkingFolder");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("windows")]
    [InlineData("Windows")]
    [InlineData("macos,windows")]
    [InlineData("linux, windows")]
    public void AnOptionForWindowsOrForNoNamedSystemCounts(string? osList) =>
        AssertProgram(Choose(Option(osList: osList)), "bin/lantern.exe", "bin");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("default")]
    [InlineData("Default")]
    [InlineData("none")]
    public void AnOptionOfTheOrdinaryTypeCounts(string? type) =>
        AssertProgram(Choose(Option(type: type)), "bin/lantern.exe", "bin");

    [Fact]
    public void OptionsForOtherSystemsOtherTypesABetaOrADlcDoNotCount()
    {
        SteamLaunchOption[] others =
        [
            Option("mac.exe", osList: "macos"),
            Option("tool.exe", osList: "linux,macos"),
            Option("setup.exe", type: "config"),
            Option("vr.exe", type: "vr"),
            Option("beta.exe", betaKey: "staging"),
            Option("extra.exe", ownsDlc: "4100000999"),
        ];

        AssertNone(Choose(others), "NoOptionCounts");
        AssertProgram(Choose([.. others, Option()]), "bin/lantern.exe", "bin");
    }

    [Fact]
    public void SeveralOptionsWithoutADefaultGiveNoProgram() =>
        AssertNone(Choose(Option("a.exe"), Option("b.exe")), "SeveralOptions");

    [Fact]
    public void TheOnlyDefaultIsTaken() =>
        AssertProgram(Choose(Option("a.exe"), Option("b.exe", type: "default"), Option("c.exe", type: "none")), "b.exe", "");

    [Fact]
    public void TwoDefaultsGiveNoProgram() =>
        AssertNone(Choose(Option("a.exe", type: "default"), Option("b.exe", type: "default")), "SeveralOptions");

    [Fact]
    public void EqualOptionsCountOnce()
    {
        AssertProgram(
            Choose(
                Option("Bin\\Lantern.exe", description: "Play"),
                Option("bin/lantern.exe", type: "none", osList: "windows", workingDirectory: null),
                Option("bin/lantern.exe", arguments: " ")),
            "Bin/Lantern.exe",
            "Bin");
        AssertProgram(Choose(Option("a.exe"), Option("a.exe", type: "default"), Option("b.exe")), "a.exe", "");
    }

    [Fact]
    public void OptionsThatDifferInTheArgumentsOrTheFolderAreTwo()
    {
        AssertNone(Choose(Option(), Option(arguments: "-windowed")), "SeveralOptions");
        AssertNone(Choose(Option(), Option(workingDirectory: "data")), "SeveralOptions");
    }

    [Fact]
    public void AnUnknownConditionOfAnOptionThatCountsLeavesNoProgram()
    {
        var unknown = Option("other.exe", otherConditions: [new SteamLaunchPart("realm", "lantern")]);

        AssertNone(Choose(Option(type: "default"), unknown), "UnknownCondition");
        AssertNone(Choose(Option(architecture: "arm64")), "UnknownCondition");
        AssertProgram(
            Choose(Option(), Option("mac.exe", osList: "macos", otherConditions: [new SteamLaunchPart("realm", "lantern")])),
            "bin/lantern.exe",
            "bin");
    }

    [Fact]
    public void A64BitOptionGoesBeforeA32BitOne()
    {
        AssertProgram(Choose(Option("x86/a.exe", architecture: "32"), Option("x64/a.exe", architecture: "64")), "x64/a.exe", "x64");
        AssertProgram(Choose(Option("x86/a.exe", architecture: "32")), "x86/a.exe", "x86");
        AssertNone(Choose(Option("a.exe"), Option("x64/a.exe", architecture: "64")), "SeveralOptions");
    }

    [Theory]
    [InlineData("bin/lantern.exe", "-windowed", "HasArguments")]
    [InlineData(null, null, "NoExecutable")]
    [InlineData(" ", null, "NoExecutable")]
    [InlineData("..\\lantern.exe", null, "NotAPlainPath")]
    [InlineData(".\\lantern.exe", null, "NotAPlainPath")]
    [InlineData("/lantern.exe", null, "NotAPlainPath")]
    [InlineData("C:\\lantern.exe", null, "NotAPlainPath")]
    [InlineData("steam://run/4100000999", null, "NotAPlainPath")]
    [InlineData("start.bat", null, "NotAnExe")]
    [InlineData("lantern.sh", null, "NotAnExe")]
    [InlineData("lantern", null, "NotAnExe")]
    public void TheOptionThatIsLeftHasNoArgumentsAndNamesAnExeByAPlainPath(string? executable, string? arguments, string problem) =>
        AssertNone(Choose(Option(executable, arguments)), problem);

    [Fact]
    public void TheInstalledFileGivesTheSpellingOfTheProgramAndOfItsFolder()
    {
        var installed = new SteamInstalledPaths(["Bin/Lantern.exe"], ["Bin", "Data"]);

        AssertProgram(Choose(installed, Option("bin\\lantern.EXE")), "Bin/Lantern.exe", "Bin");
        AssertProgram(Choose(installed, Option("bin\\lantern.exe", workingDirectory: "data")), "Bin/Lantern.exe", "Data");
    }

    [Fact]
    public void AProgramThatFitsNoInstalledFileOrTwoIsNone()
    {
        AssertNone(Choose(new SteamInstalledPaths([], []), Option()), "NotInstalled");
        AssertNone(Choose(new SteamInstalledPaths(["bin/lantern.exe", "Bin/lantern.exe"], ["bin"]), Option()), "SeveralFiles");
    }

    [Theory]
    [InlineData("logs")]
    [InlineData("data/none")]
    public void AWorkingFolderThatIsNotInstalledGivesNoProgram(string workingDirectory) =>
        AssertNone(
            Choose(new SteamInstalledPaths(["bin/lantern.exe"], ["bin", "data"]), Option(workingDirectory: workingDirectory)),
            "BadWorkingFolder");
}
