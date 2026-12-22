// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// What the lists of a prefix show of a name (docs/design/dock-host.md section 1.8). Every name and number
// here is made up.
public sealed class PrefixNameMaskTests
{
    private const string Client = "drive_c/Program Files (x86)/Steam";

    [Theory]
    [InlineData("ssfn123a456", "ssfn<digits 1>a<digits 2>")]
    [InlineData("SSFN99", "SSFN<digits 1>")]
    [InlineData("old/copy of ssfn7.bak", "old/copy of ssfn<digits 1>.bak")]
    [InlineData("userdata/list.txt", "userdata/list.txt")]
    [InlineData("userdata/42/config/settings.vdf", "userdata/<id 1>/<id 2>/settings.vdf")]
    [InlineData("userdata/42/7/remote/a.txt", "userdata/<id 1>/<id 2>/<id 3>/<name 1>.txt")]
    [InlineData(Client + "/UserData/someone/x", Client + "/UserData/<id 1>/x")]
    public void SsfnDigitsAndTheFoldersOfUserdataAreMasked(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Theory]
    [InlineData("config/avatarcache/76561190000000000.png", "config/avatarcache/<id 1>.png")]
    [InlineData("logs/a76561190000000000z.txt", "logs/a<id 1>z.txt")]
    [InlineData("logs/a76561190000000000.txt", "logs/<hex 1>.txt")]
    [InlineData("logs/id_76561190000000000_1.txt", "logs/id_<id 1>_1.txt")]
    [InlineData("config/coplay_76561190000000000.vdf", "config/coplay_<id 1>.vdf")]
    [InlineData("avatarcache/76561190000000000_full.png", "avatarcache/<id 1>_full.png")]
    [InlineData("UserGameStats_12345678_480.bin", "UserGameStats_<id 1>_480.bin")]
    [InlineData("cache/app_12345.dat", "cache/app_12345.dat")]
    [InlineData("cache/app_123456.dat", "cache/app_<id 1>.dat")]
    [InlineData("123456/x123456y/\u00e9123456\u00e9", "<id 1>/x<id 1>y/\u00e9<id 1>\u00e9")]
    [InlineData("stats/Stats123456.bin", "stats/Stats<id 1>.bin")]
    [InlineData("stats/\u0661\u0662\u0663\u0664\u0665\u0666.bin", "stats/<id 1>.bin")]
    [InlineData("package/build.123", "package/build.123")]
    [InlineData("steamclient64.dll", "steamclient64.dll")]
    public void ANumberThatCanBeAnAccountsIsMaskedWhereverItStands(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Fact]
    public void AShortAccountNumberIsKnownFromUserdataAndMaskedElsewhere()
    {
        var mask = MaskOf(new FakePrefixFolderReader()
            .File("userdata/421/7/a").File("logs/421.txt").File("logs/x_421_440.txt").File("logs/4210.txt").File("logs/7.txt").List());

        Assert.Equal("logs/<id 1>.txt", mask.Mask("logs/421.txt", false));
        Assert.Equal("logs/x_<id 1>_440.txt", mask.Mask("logs/x_421_440.txt", false));
        Assert.Equal("userdata/<id 1>/<id 2>/a", mask.Mask("userdata/421/7/a", false));
        Assert.Equal("logs/7.txt", mask.Mask("logs/7.txt", false));
    }

    [Fact]
    public void AUsersNameIsMaskedInItsFolderAndWhereverElseItStands()
    {
        var mask = MaskOf(new FakePrefixFolderReader()
            .Folder("drive_c/users/Robin Vale").Folder("drive_c/users/li").Link("Users/kim?").Folder("home/unixer").File("a").List());

        Assert.Equal("drive_c/users/<user 1>/desktop.ini", mask.Mask("drive_c/users/Robin Vale/desktop.ini", false));
        Assert.Equal("logs/<user 2>.log", mask.Mask("logs/robin.log", false));
        Assert.Equal("logs/of <user 3>-1", mask.Mask("logs/of VALE-1", false));

        // The whole word goes, since the rest of it would tell the name.
        Assert.Equal("logs/<name 1>.log", mask.Mask("logs/RobinsSave2.log", false));

        // A name of two letters is looked for as a whole word only.
        Assert.Equal("logs/<user 4>/client", mask.Mask("logs/li/client", false));
        Assert.Equal("tmp/<user 5>", mask.Mask("tmp/kim", false));
        Assert.Equal("tmp/<user 6>.sock", mask.Mask("tmp/unixer.sock", false));
        Assert.Equal("Users/<user 5>?", mask.Mask("Users/kim?", true));
    }

    [Fact]
    public void AUserWhoseNameIsAWordOfEveryPrefixIsMaskedInTheFolderOnly()
    {
        var mask = MaskOf(new FakePrefixFolderReader().Folder("drive_c/users/steam").Folder("drive_c/users/\u2605\u2605").List());

        Assert.Equal("drive_c/users/<user 1>/AppData/Local/Steam/local.vdf", mask.Mask("drive_c/users/steam/AppData/Local/Steam/local.vdf", false));
        Assert.Equal(Client + "/steam.exe", mask.Mask(Client + "/steam.exe", false));
        Assert.Equal("logs/<name 1>", mask.Mask("logs/of \u2605\u2605.txt", false));
    }

    [Theory]
    [InlineData("drive_c/users/Public/Documents/a.txt", "drive_c/users/Public/Documents/<name 1>.txt")]
    [InlineData("drive_c/users/paneport/AppData/Local/Steam/htmlcache/Cookies", "drive_c/users/paneport/AppData/Local/Steam/htmlcache/Cookies")]
    [InlineData("drive_c/users/paneport/AppData/Local/Steam/76561190000000000/x", "drive_c/users/paneport/AppData/Local/Steam/<id 1>/x")]
    [InlineData("drive_c/users/paneport/AppData/Local/Studio/Robin/slot.sav", "drive_c/users/paneport/AppData/Local/<name 1>/<name 2>/<name 3>.sav")]
    [InlineData("drive_c/users/paneport/Saved Games/Robin.robin", "drive_c/users/paneport/Saved Games/<name 1>")]
    [InlineData("drive_c/users/paneport/Documents/My Games/Robin?", "drive_c/users/paneport/Documents/My Games/<name 1>?")]
    public void BelowAUsersFolderOnlyKnownNamesStay(string path, string masked) =>
        Assert.Equal(masked, MaskOne(path, path.EndsWith('?')));

    [Theory]
    [InlineData("logs/robin" + "@" + "example.org.txt", "logs/<redacted 1>")]
    [InlineData("logs/robin2024" + "@" + "example.org.txt", "logs/<redacted 1>")]
    [InlineData("logs/Robin's iPhone.txt", "logs/<redacted 1>")]
    [InlineData("logs/known-to-the-app.txt", "logs/<redacted 1>")]
    [InlineData("logs/203.0." + "113.7.txt", "logs/<redacted 1>")]
    [InlineData("logs/peer_203_0_113_7", "logs/<redacted 1>")]
    [InlineData("logs/STEAM_0_1_42.txt", "logs/<redacted 1>")]
    [InlineData("logs/[U_1_42]", "logs/<redacted 1>")]
    [InlineData("logs/file-l1-2-0.dll", "logs/file-l1-2-0.dll")]
    [InlineData("logs/menu_1_3.png", "logs/menu_1_3.png")]
    [InlineData("tmp/0a1b2c3d4e5f.tmp", "tmp/<hex 1>.tmp")]
    [InlineData("tmp/line\nbreak\u202e", "tmp/line\uFFFDbreak\uFFFD")]
    public void WhatTheRedactorKnowsAndWhatLooksLikeAKeyIsMasked(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Fact]
    public void ANameHasTheSameMaskInBothListsAndTwoNamesHaveTwo()
    {
        var during = new FakePrefixFolderReader().File("ssfn11").File("ssfn22").File("userdata/42/a").List();
        var after = new FakePrefixFolderReader().File("ssfn22").File("userdata/43/a").List();
        var mask = new PrefixNameMask([during, after], new PersonalDataRedactor([]));

        Assert.Equal(["ssfn<digits 1>", "ssfn<digits 2>", "userdata/<id 1>/a"], during.Files.Select(mask.Mask));
        Assert.Equal(["ssfn<digits 2>", "userdata/<id 2>/a"], after.Files.Select(mask.Mask));
    }

    private static string MaskOne(string path, bool isLink = false) => MaskOf().Mask(path, isLink);

    private static PrefixNameMask MaskOf(params PrefixFileList[] lists) => new(lists, new PersonalDataRedactor(["known-to-the-app"]));
}
