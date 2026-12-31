// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Steam;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

namespace Paneport.Core.Tests.Launch;

// S8.6.1: the lines that say what Steam's app information holds, in numbers and in Steam's own
// words only.
public sealed class SteamFactsCountTests
{
    private static SteamOwnedApp App(SteamAppFacts? facts, uint appId = 4_100_000_100) =>
        new(appId, "Lantern Secret Game", "game", "Lantern Secret Folder", 1, []) { Facts = facts };

    [Fact]
    public void AppsWithoutFactsGiveNoLine()
    {
        Assert.Empty(SteamFactsCount.Lines([]));
        Assert.Empty(SteamFactsCount.Lines([App(null)]));
    }

    [Fact]
    public void TheFirstLineCountsTheAppsTheProgramsAndTheKeys()
    {
        var found = new SteamCegKeys(SteamKeyState.Found, SteamKeyState.NotFound, SteamKeyState.Found);
        var lines = SteamFactsCount.Lines(
        [
            App(Facts(Option())),
            App(Facts(Option()) with { Keys = found }),
            App(Facts(Option("a.exe"), Option("b.exe"))),
            App(Facts(Option(arguments: "-x")) with { MissingToken = true, Keys = SteamCegKeys.NotRead }),
            App(Facts() with { HasConfig = false, Keys = SteamCegKeys.NotRead }),
            App(Facts() with { Keys = SteamCegKeys.NotRead }),
            App(null),
        ]);

        Assert.Equal(3, lines.Count);
        Assert.Equal(
            "Steam on 6 apps: 3 came whole, 1 with a missing token, 1 without a config section. "
            + "One program for 2, none for 4: NoLaunchOption=2 SeveralOptions=1 HasArguments=1. "
            + "Keys: cegpublickey 1, checkguid 0, checkguids 1.",
            lines[0]);
    }

    [Fact]
    public void TheOtherLinesShowSteamsWordsAndTheNamesWithTheirCounts()
    {
        var lines = SteamFactsCount.Lines(
        [
            App(Facts(
                Option(type: "default", osList: "windows", architecture: "64", description: "Play"),
                Option(type: "none", osList: "windows,macos", betaKey: "staging"),
                Option(type: "none", otherParts: [new("nameloc", null)], otherConditions: [new("realm", "x")]))),
        ]);

        Assert.Equal(
            "Words of the launch options: type none=2 default=1; system list windows=1 windows,macos=1; architecture 64=1.",
            lines[1]);
        Assert.Equal(
            "Names in the launch options: conditions oslist=2 betakey=1 osarch=1 realm=1; "
            + "parts config=3 executable=3 type=3 description=1 nameloc=1.",
            lines[2]);
    }

    [Fact]
    public void AValueThatDoesNotLookLikeAWordIsCountedAndNeverWritten()
    {
        string[] odd = ["Lantern Secret", "C:\\secret", "UPPER", "-secretarg", new string('a', 25), string.Empty, "é"];
        var lines = SteamFactsCount.Lines([App(Facts([.. odd.Select(type => Option(type: type)), Option(type: new string('b', 24))]))]);

        Assert.StartsWith($"Words of the launch options: type {new string('b', 24)}=1 other=7;", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AtMostSixteenWordsAreWrittenTheMostFrequentFirst()
    {
        var options = Enumerable.Range(0, 20)
            .SelectMany(word => Enumerable.Range(0, word == 19 ? 3 : 1).Select(_ => Option(type: $"word{word:00}")))
            .ToArray();

        var line = SteamFactsCount.Lines([App(Facts(options))])[1];
        var types = line[(line.IndexOf("type ", StringComparison.Ordinal) + 5)..line.IndexOf(';', StringComparison.Ordinal)].Split(' ');

        Assert.Equal(17, types.Length);
        Assert.Equal("word19=3", types[0]);
        Assert.Equal("word00=1", types[1]);
        Assert.Equal("word14=1", types[15]);
        Assert.Equal("other=4", types[16]);
    }

    [Fact]
    public void NoLineHoldsANameAnAppIdAPathAnArgumentOrADescription()
    {
        var lines = SteamFactsCount.Lines(
        [
            App(Facts(
                Option("secretfolder/secretgame.exe", arguments: "-secretarg", workingDirectory: "secretdata", description: "Secret Words", betaKey: "secretbeta", ownsDlc: "4100000999"),
                Option(osList: "windows", otherParts: [new("lantern part", "secretvalue")]))),
        ]);
        var text = string.Join('\n', lines);

        Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lantern", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("4100000", text, StringComparison.Ordinal);
        Assert.DoesNotContain(".exe", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAnyOptionTheListsSayNone()
    {
        var lines = SteamFactsCount.Lines([App(Facts())]);

        Assert.Equal("Words of the launch options: type none; system list none; architecture none.", lines[1]);
        Assert.Equal("Names in the launch options: conditions none; parts none.", lines[2]);
    }
}
