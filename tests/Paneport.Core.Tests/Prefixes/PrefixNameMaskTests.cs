// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Security;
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
    [InlineData("userdata/42/config/LocalConfig.vdf", "userdata/<id 1>/<id 2>/LocalConfig.vdf")]
    [InlineData("userdata/42/480/Robin.sav", "userdata/<id 1>/<id 2>/<name 1>.sav")]
    [InlineData("userdata/42/Robin.sav", "userdata/<id 1>/<name 1>.sav")]
    [InlineData("userdata/42/7/remote/a.txt", "userdata/<id 1>/<id 2>/<id 3>/<name 1>.txt")]
    [InlineData(Client + "/UserData/someone/x", Client + "/UserData/<id 1>/<name 1>")]
    public void SsfnDigitsAndTheFoldersOfUserdataAreMasked(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Theory]
    [InlineData("config/avatarcache/76561190000000000.png", "config/avatarcache/<id 1>.png")]
    [InlineData("logs/z76561190000000000z.txt", "logs/<key 1>.txt")]
    [InlineData("logs/a76561190000000000.txt", "logs/<key 1>.txt")]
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
        Assert.Equal("userdata/<id 1>/<id 2>/<name 1>", mask.Mask("userdata/421/7/a", false));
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

        // A name of two letters is looked for as a whole word, and where a capital letter or a digit bounds it.
        Assert.Equal("logs/<user 4>/client", mask.Mask("logs/li/client", false));
        Assert.Equal("logs/<name 2>_<name 3>", mask.Mask("logs/LiSave_li2", false));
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

    // Two characters are a whole name in a script that writes without spaces, and so can one be.
    [Fact]
    public void ANameInAScriptWithoutSpacesIsFoundInsideALongerWord()
    {
        var mask = MaskOf(new FakePrefixFolderReader().Folder("drive_c/users/\u6797\u6728").Folder("drive_c/users/\u9ad8").File("a").List());

        Assert.Equal("logs/<name 1>.txt", mask.Mask("logs/\u7684\u6797\u6728\u5b58\u6863.txt", false));
        Assert.Equal("logs/<name 2>.txt", mask.Mask("logs/\u7684\u9ad8\u5b58.txt", false));
        Assert.Equal("logs/\u5b58\u6863.txt", mask.Mask("logs/\u5b58\u6863.txt", false));
    }

    [Fact]
    public void TheAccountsAndTheDevicesNamesAreFoundHoweverTheyAreJoined()
    {
        var known = new PrefixKnownNames(SavedAccountName.Of("orchard_fan"), ["Robins-MacBook-Pro", "iPhone", "localhost"]);
        var mask = new PrefixNameMask([], new PersonalDataRedactor([]), known);

        Assert.Equal("logs/<user 1>.txt", mask.Mask("logs/orchard.txt", false));
        Assert.Equal("logs/<name 1>", mask.Mask("logs/x-OrchardFan.txt", false));
        Assert.Equal("logs/<redacted 1>", mask.Mask("logs/Robins-MacBook-Pro.log", false));

        // As Windows cuts a computer's name.
        Assert.Equal("logs/<redacted 2>", mask.Mask("logs/ROBINS-MACBOOK-.log", false));
        Assert.Equal("logs/iPhone.txt", mask.Mask("logs/iPhone.txt", false));
        Assert.DoesNotContain("orchard", $"{known} {known.Account}", StringComparison.OrdinalIgnoreCase);
    }

    // A login file in another place is what the lists are for, so its own name wins over a user of that
    // name and over the rules for the folders that a person fills.
    [Theory]
    [InlineData("drive_c/users/Config/Documents/config.vdf", "drive_c/users/<user 1>/Documents/config.vdf")]
    [InlineData("drive_c/users/Config/Documents/ssfn4711", "drive_c/users/<user 1>/Documents/ssfn<digits 1>")]
    [InlineData("drive_c/users/Config/Documents/ssfn of Ann.txt", "drive_c/users/<user 1>/Documents/ssfn<name 1>.txt")]
    [InlineData("userdata/42/480/loginusers.vdf", "userdata/<id 1>/<id 2>/loginusers.vdf")]
    [InlineData("backup/SSFN4711", "backup/SSFN<digits 1>")]
    [InlineData("backup/Local.VDF", "backup/Local.VDF")]
    [InlineData("backup/ssfn_robin.txt", "backup/ssfn_<user 1>.txt")]
    public void ANameOfTheLoginStateStaysReadableEverywhere(string path, string masked)
    {
        var mask = MaskOf(new FakePrefixFolderReader().Folder("drive_c/users/robin").Folder("drive_c/users/local").Folder("drive_c/users/ssfn").List());

        Assert.Equal(masked, mask.Mask(path, false));
    }

    // Beside kernelbase.dll and ntdll.dll, "<name 1>.dll" would tell what "kern" is.
    [Fact]
    public void ANameThatTheTemplatePutsThereStaysReadable()
    {
        const string System = "drive_c/windows/system32/";
        var reader = new FakePrefixFolderReader().Folder("drive_c/users/Ole Kern").File(System + "kernel32.dll");
        var without = MaskOf(reader.List());
        var with = MaskOf(reader.Template(
            "drive_c/", "drive_c/windows/", System, System + "kernel32.dll", "drive_c/users/", "drive_c/users/Ole Kern/",
            "drive_c/users/paneport/", "drive_c/users/paneport/kern.ini").List());

        Assert.Equal(System + "<name 1>.dll", without.Mask(System + "kernel32.dll", false));
        Assert.Equal(System + "kernel32.dll", with.Mask(System + "kernel32.dll", false));
        Assert.Equal("drive_c/users/paneport/kern.ini", with.Mask("drive_c/users/paneport/kern.ini", false));

        // Not in another place, nor another file beside it, nor the folder of a user.
        Assert.Equal("drive_c/<name 1>.dll", with.Mask("drive_c/kernel32.dll", false));
        Assert.Equal(System + "<user 1>.txt", with.Mask(System + "kern.txt", false));
        Assert.Equal("drive_c/users/<user 2>/<name 2>", with.Mask("drive_c/users/Ole Kern/x", false));
    }

    [Theory]
    [InlineData("logs/2026-12-23_08-15-30.log", "logs/2026-12-23_08-15-30.log")]
    [InlineData("logs/game 2026.12.23 08.15.log", "logs/game 2026.12.23 08.15.log")]
    [InlineData("logs/crash_2026-12-23T08-15-30Z.dmp", "logs/crash_2026-12-23T08-15-30Z.dmp")]
    [InlineData("logs/1026-12-23_08-15-30.log", "logs/<redacted 1>")]
    [InlineData("logs/2026-12-23_10-20-30-40.log", "logs/<redacted 1>")]
    [InlineData("logs/2026-12-23_10-0-0-5.log", "logs/<redacted 1>")]
    [InlineData("logs/10-0-0-5_2026-12-23.log", "logs/<redacted 1>")]
    public void ADateWithATimeIsNoAddressAndHidesNone(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Fact]
    public void AnEncodedNameIsReadInItsPlainForm()
    {
        var mask = MaskOf(new FakePrefixFolderReader().Folder("drive_c/users/J%C3%B6rg").Folder("drive_c/users/robin").File("a").List());

        Assert.Equal("logs/<redacted 1>", mask.Mask("logs/%72obin.txt", false));
        Assert.Equal("logs/<redacted 2>", mask.Mask("logs/%2572obin.txt", false));
        Assert.Equal("logs/<redacted 3>", mask.Mask("logs/robin%40example.org", false));
        Assert.Equal("logs/<redacted 4>", mask.Mask("logs/id%31%32%33%34%35%36", false));
        Assert.Equal("logs/<user 1>.txt", mask.Mask("logs/j\u00f6rg.txt", false));
        Assert.Equal("logs/a%20b%.txt", mask.Mask("logs/a%20b%.txt", false));
    }

    [Theory]
    [InlineData("drive_c/users/Public/Documents/a.txt", "drive_c/users/Public/Documents/<name 1>.txt")]
    [InlineData("drive_c/users/paneport/AppData/Local/Steam/htmlcache/Cookies", "drive_c/users/paneport/AppData/Local/Steam/htmlcache/Cookies")]
    [InlineData("drive_c/users/paneport/AppData/Local/Steam/76561190000000000/x", "drive_c/users/paneport/AppData/Local/Steam/<id 1>/x")]
    [InlineData("drive_c/users/paneport/AppData/Roaming/Microsoft/Windows/Recent/Letter to Robin.lnk", "drive_c/users/paneport/AppData/Roaming/Microsoft/Windows/Recent/<name 1>.lnk")]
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
    [InlineData("tmp/0a1b2c3d4e5f.tmp", "tmp/<key 1>.tmp")]
    [InlineData("tmp/xyz0a1b2c3dxyz.tmp", "tmp/xyz<key 1>xyz.tmp")]
    [InlineData("tmp/k3Jx9Qmz7Lp2Rt5w.tmp", "tmp/<key 1>.tmp")]
    [InlineData("tmp/abcdefghijklm123.tmp", "tmp/<key 1>.tmp")]
    [InlineData("bin/GameOverlayRenderer64.dll", "bin/GameOverlayRenderer64.dll")]
    [InlineData("tmp/crash_0a1b2c3d-1111-2222-3333-0a1b2c3d4e5f_x", "tmp/<redacted 1>")]
    [InlineData("tmp/x0a1b2c3d_1111_2222_3333_0a1b2c3d4e5fx", "tmp/<redacted 1>")]
    [InlineData("logs/STEAM_0.1.4242.txt", "logs/<redacted 1>")]
    [InlineData("logs/j\u00f6rg" + "@" + "b\u00fccher.example", "logs/<redacted 1>")]
    [InlineData("tmp/line\nbreak\u202e", "tmp/line\uFFFDbreak\uFFFD")]
    public void WhatTheRedactorKnowsAndWhatLooksLikeAKeyIsMasked(string path, string masked) => Assert.Equal(masked, MaskOne(path));

    [Fact]
    public void ANameHasTheSameMaskInBothListsAndTwoNamesHaveTwo()
    {
        var during = new FakePrefixFolderReader().File("ssfn11").File("ssfn22").File("userdata/42/a").List();
        var after = new FakePrefixFolderReader().File("ssfn22").File("userdata/43/a").List();
        var mask = new PrefixNameMask([during, after], new PersonalDataRedactor([]), PrefixKnownNames.None);

        Assert.Equal(["ssfn<digits 1>", "ssfn<digits 2>", "userdata/<id 1>/<name 1>"], during.Files.Select(mask.Mask));
        Assert.Equal(["ssfn<digits 2>", "userdata/<id 2>/<name 1>"], after.Files.Select(mask.Mask));
    }

    private static string MaskOne(string path, bool isLink = false) => MaskOf().Mask(path, isLink);

    private static PrefixNameMask MaskOf(params PrefixFileList[] lists) => new(lists, new PersonalDataRedactor(["known-to-the-app"]), PrefixKnownNames.None);
}
