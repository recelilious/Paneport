// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.8: no value that C-0012 section 4 forbids survives the redactor. Every planted value is put
// together at run time, so that the repository itself holds none.
public sealed class PersonalDataRedactorTests
{
    internal const string KnownDeviceName = "Quillfeather";

    internal static readonly string[] s_planted =
    [
        KnownDeviceName,
        "Tamsin" + "'s iPhone",
        "tamsin.q" + "@" + "mailhost.org",
        "/private/var/" + "mobile/Containers/Data/Application/9F1C2D3E",
        "/var/" + "mobile/Containers/Data",
        "C:" + @"\Users\" + "tamsin",
        "/Us" + "ers/tamsin/Desktop",
        "/private/var/" + "mobile/Containers/Data/Application/7A/Library/Application Support/Paneport/save.dat",
        @"\??\unix\private\var" + @"\mobile\Containers\Library\Application Support\Paneport\save.dat",
        "00008140-" + "001A2B3C4D5E6F70",
        "9f1c2d3e-4b5a-4c6d-8e7f-" + "0123456789ab",
        string.Concat(Enumerable.Repeat("3fa8", 10)),
        "76561198" + "012345678",
        "192.168." + "14.27",
        "fe80::1c2b:" + "3d4e:5f60:7182",
        "eyJhbGciOiJI" + "UzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl",
        "AB12CD34EF." + "org.sample.app",
        "18446744" + "07370955161",
    ];

    private readonly PersonalDataRedactor _redactor = new([KnownDeviceName]);

    // What a tester reads from the export about a program's place (docs/design/wow64.md section 5).
    [Theory]
    [InlineData("main image: mapped at 0x140000000, wants 0x140000000, without relocations")]
    [InlineData("main image: mapped at 0x7ff100400000, wants 0x7ff100400000, with relocations")]
    [InlineData("wow64 window: base 0x7ff100000000 size 0x100000000")]
    public void TheAddressesOfAProgramSurvive(string line) => Assert.Equal(line, _redactor.Redact(line));

    [Fact]
    public void NoPlantedValueSurvives()
    {
        foreach (var value in s_planted)
        {
            var redacted = _redactor.Redact($"before {value} after");

            Assert.DoesNotContain(value, redacted, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("before ", redacted, StringComparison.Ordinal);

            // A path or a Windows user's folder takes the rest of its line, since it may hold spaces.
            if (!IsPath(value))
            {
                Assert.EndsWith(" after", redacted, StringComparison.Ordinal);
            }
        }
    }

    // An underscore is a word character, so a word boundary would let these pass.
    [Theory]
    [InlineData("", "_full.png")]
    [InlineData("coplay_", ".vdf")]
    [InlineData("x", "y")]
    public void ASteamIdInAFileNameIsRemoved(string before, string after)
    {
        var id = "76561198" + "012345678";

        Assert.Equal($"open {before}<steamid>{after} now", _redactor.Redact($"open {before}{id}{after} now"));
        Assert.Equal($"open {before}_<steamid>_{after} now", _redactor.Redact($"open {before}_STEAM_0:1:" + $"12345_{after} now"));
    }

    [Fact]
    public void ALongerNumberIsNoSteamId()
    {
        var number = "a1" + "76561198" + "0123456789";

        Assert.Equal(number, _redactor.Redact(number));
    }

    // The short form of a Steam ID where the userdata folder or a label names it. The number is made
    // up, and stands after the start of each row.
    [Theory]
    [InlineData(@"open D:\Steam\userdata\", @"\570\remote\save.dat")]
    [InlineData("open Steam/UserData/", "/570/remote")]
    [InlineData(@"open D:\\Steam\\userdata\\", @"\\570")]
    [InlineData("userdata//", "")]
    [InlineData("AccountID: ", ", level 3")]
    [InlineData("account id ", " signed in")]
    [InlineData("account_id=", ".")]
    [InlineData("\"accountid\"\t\t\"", "\"")]
    [InlineData(@"{\""accountid\"":", "}")]
    [InlineData("m_unAccountID = '", "'")]
    [InlineData(@"Logged in\nuserdata/", "/570")]
    [InlineData("userdata%2F", "%2F570")]
    [InlineData(@"AccountID:\n", "")]
    [InlineData("accountid%3D", "&x=1")]
    [InlineData("AccountID (", ")")]
    [InlineData("AccountID[", "]")]
    [InlineData("GetAccountID() = ", "")]
    [InlineData("account-id: ", "")]
    [InlineData("<accountid>", "</accountid>")]
    [InlineData("SteamID3: ", "")]
    [InlineData("steam_id=", "")]
    public void AnAccountNumberIsRemovedAndWhatStandsAroundItStays(string before, string after)
    {
        var number = "1234" + "5678";

        foreach (var written in new[] { number, number + "u", number + "UL", "0x00bc" + "614e" })
        {
            Assert.Equal($"{before}<steamid>{after}", _redactor.Redact(before + written + after));
        }
    }

    [Theory]
    [InlineData("U:1:", "")]
    [InlineData("[U:1:", "]")]
    [InlineData("[U:1:", ":2]")]
    [InlineData("U:1:", ":2")]
    public void AShortSteamIdIsRemovedWithOrWithoutBrackets(string start, string end)
    {
        var id = start + "1234" + "5678" + end;

        Assert.Equal("user <steamid> joined", _redactor.Redact($"user {id} joined"));
    }

    [Theory]
    [InlineData("0x0", "")]
    [InlineData("0X0", "")]
    [InlineData("0x", "")]
    [InlineData("0", "")]
    [InlineData("", "")]
    [InlineData("id_0", "_full")]
    public void ASteamIdInHexadecimalIsRemoved(string start, string end)
    {
        var digits = "11000" + "01" + "00bc614e";
        var kept = start.StartsWith("id_", StringComparison.Ordinal) ? "id_" : string.Empty;

        foreach (var written in new[] { digits, digits.ToUpperInvariant() })
        {
            Assert.Equal($"owner {kept}<steamid>{end} left", _redactor.Redact($"owner {start}{written}{end} left"));
        }
    }

    [Theory]
    [InlineData(@"Logged in\n", "U:1:", "")]
    [InlineData("profiles/%5B", "U:1:", "%5D")]
    [InlineData("profiles/%5B", "U%3A1%3A", "%5D")]
    [InlineData(@"x\n", "STEAM_0:1:", "")]
    [InlineData("id%3D", "7656" + "11980", "")]
    [InlineData(@"x\n", "0110" + "0001", "")]
    [InlineData("%5B", "0x0110" + "0001", "%5D")]
    public void ASteamIdBehindAnEscapeIsRemoved(string before, string start, string after)
    {
        var id = start + "1234" + "5678";

        Assert.Equal($"{before}<steamid>{after}", _redactor.Redact(before + id + after));
    }

    // Each row is joined from its two parts.
    [Theory]
    [InlineData("the account id is not known, ", "try 2 more times")]
    [InlineData("account 3 of 4, ", "2 accounts")]
    [InlineData("accountid=unknown ", "userdata\\anonymous\\570")]
    [InlineData("userdata: 12 files, ", "D:\\userdata.old\\570")]
    [InlineData("account id ", "1.2.3")]
    [InlineData("GPU:1:2 and ", "CPU:1:4")]
    [InlineData("hash ab0110000", "100bc614e9f")]
    [InlineData("hash 0x0110000", "100bc614ez")]
    [InlineData("mapped at 0x110000", "000")]
    public void WhatIsNoAccountNumberStays(string start, string rest)
    {
        var line = start + rest;

        Assert.Equal(line, _redactor.Redact(line));
    }

    private static bool IsPath(string value) =>
        value.StartsWith("C:", StringComparison.Ordinal) || value[0] is '/' or '\\';

    [Theory]
    [InlineData("/private/var/", "mobile/Containers/Library/Application Support/Paneport/library/local-x/save.dat")]
    [InlineData(@"\??\unix\private\var", @"\mobile\Containers\Library\Application Support\Paneport\save.dat")]
    [InlineData(@"\\??\\unix\\private\\var", @"\\mobile\\Library\\Application Support\\save.dat")]
    [InlineData(@"Z:\private\var", @"\mobile\Library\Application Support\save.dat")]
    [InlineData(@"\private\var", @"\mobile\Library\Application Support\save.dat")]
    [InlineData("file:///private/var/", "mobile/Library/Application%20Support/save.dat")]
    [InlineData("/Us" + "ers/", "tamsin/Library/Application Support/save.dat")]
    public void NothingOfADevicePathSurvives(string start, string rest)
    {
        var redacted = _redactor.Redact($"open \"{start}{rest}\" failed, code 5");

        Assert.DoesNotContain("Support", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("save.dat", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("mobile", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("tamsin", redacted, StringComparison.Ordinal);
        Assert.EndsWith("\" failed, code 5", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRepositorysOwnDetectorsFindNothingInTheResult()
    {
        var text = string.Join(" ; ", s_planted.Select(value => "value: " + value))
            + " ; serial number: " + "F2LXK0" + "ABCDEF ; team id = " + "AB12CD34EF"
            + " ; udid: " + string.Concat(Enumerable.Repeat("a1b2", 10));

        var redacted = _redactor.Redact(text);

        Assert.All(PersonalData.Rules, rule => Assert.False(
            rule.FiresOn(redacted, "export.txt"), $"{rule.Id} in: {redacted}"));
        Assert.DoesNotContain("F2LXK0", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("AB12CD34EF", redacted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\us" + @"ers\paneport\AppData\Local\Orchard\save.dat")]
    [InlineData("info:  D3D11CoreCreateDevice: Using feature level D3D_FEATURE_LEVEL_11_0")]
    [InlineData("The game ended with exit code 0xC0000005 at 12:34:56.")]
    [InlineData("wine: build 10.0." + "2.1")]
    [InlineData(@"D:\game.exe -windowed")]
    public void OrdinaryLinesOfAGameStay(string line)
    {
        var redacted = _redactor.Redact(line);

        // A four-part version has the shape of an address and is taken for one.
        var expected = line.Replace("10.0." + "2.1", "<ip>", StringComparison.Ordinal);
        Assert.Equal(expected, redacted);
    }

    [Theory]
    [InlineData("The address of this computer is ", ".")]
    [InlineData("Connecting to ", "...")]
    [InlineData("Connecting to ", ". Please wait")]
    [InlineData("Connecting...", "")]
    [InlineData("peer_", "_27015")]
    [InlineData(@"a\n", "")]
    [InlineData(@"a\r", "")]
    [InlineData(@"a\t", "")]
    [InlineData("host%3A", "")]
    public void AnAddressBesideDotsUnderscoresOrEscapesIsRemoved(string before, string after)
    {
        var address = "203.0." + "113.7";

        Assert.Equal($"{before}<ip>{after}", _redactor.Redact(before + address + after));
    }

    // Five parts, a part of four digits, a leading letter and a part that is too large.
    [Theory]
    [InlineData("1.2.", "3.4.5")]
    [InlineData("10.0.", "26200.1234")]
    [InlineData("v1.2.", "3.4")]
    [InlineData("1.2.", "3.456")]
    public void AVersionOrALongerNumberWithDotsStays(string start, string rest)
    {
        var line = $"build {start}{rest}.";

        Assert.Equal(line, _redactor.Redact(line));
    }

    [Fact]
    public void ALongNumberBeforeAFullStopIsRemovedAndADecimalStays()
    {
        var number = "18446744" + "07370955161";

        Assert.Equal("request <number>.", _redactor.Redact($"request {number}."));
        Assert.Equal($"value {number}.5", _redactor.Redact($"value {number}.5"));
    }

    // The capture of a test build once took in a line that UIKit wrote with NSLog after the session.
    // The prefix holds the device's local time with its zone, the process's name and its ids.
    [Theory]
    [InlineData("2026-12-18 17:45:12.345678+1100 Paneport[612:34567] ")]
    [InlineData("2026-12-18 17:45:12.345678-0800 Paneport[612:34567] ")]
    [InlineData("2026-12-18 17:45:12.345678+11:00 Paneport[612:34567] ")]
    [InlineData("2026-12-18 17:45:12+0000 Paneport[61:1a2b3c] ")]
    [InlineData("2026-12-18 17:45:12.3Z Paneport[61:1A2B3C]")]
    [InlineData("2026-12-18 17:45:12.345678+1100 My Game[612:34567] ")]
    public void ASystemLogPrefixIsRemovedAndItsMessageStays(string prefix)
    {
        var redacted = _redactor.Redact($"runtime: stderr: {prefix}[UIKit] share sheet closed");

        Assert.Equal("runtime: stderr: [UIKit] share sheet closed", redacted);
    }

    [Fact]
    public void ASystemLogPrefixGoesFromEveryLineOfAReport()
    {
        const string Prefix = "2026-12-18 17:45:12.345678+1100 Paneport[612:34567] ";
        var report = $"first\n[00:44.1] runtime: stderr: {Prefix}one\n[00:44.2] runtime: stderr: {Prefix}two\nlast";

        Assert.Equal(
            "first\n[00:44.1] runtime: stderr: one\n[00:44.2] runtime: stderr: two\nlast",
            _redactor.RedactReport(report));
    }

    // The export's own dates and times, and a time that no process follows, are not a prefix.
    [Theory]
    [InlineData("Made: 2026-12-18T05:02:00Z")]
    [InlineData("2026-12-18 17:45:12 the session started")]
    [InlineData("2026-12-18 17:45:12+1100\n[612:34567] a line of its own")]
    [InlineData("[00:44.1] runtime: stderr: err:module:load_dll one [1:2]")]
    // A time in brackets after a space is no process id: NSLog writes none between the name and it.
    [InlineData("2026-12-18 17:45:12 Round timer [01:30] started")]
    [InlineData("2026-12-18 17:45:12 Round timer [1:30] started")]
    public void ADateAndTimeWithoutAProcessStay(string line)
    {
        Assert.Equal(line, _redactor.Redact(line));
    }

    [Fact]
    public void ShortAndEmptyKnownValuesAreIgnored()
    {
        var redactor = new PersonalDataRedactor(["", "  ", "ab"]);

        Assert.Equal("about a cab", redactor.Redact("about a cab"));
    }

    // Without the entitlement for the name that its user chose, iOS gives an app "iPhone". Taking
    // that out would leave the person's name of "Alex's iPhone" behind.
    [Fact]
    public void TheNamesThatEveryDeviceOfAKindHasAreIgnored()
    {
        var redactor = new PersonalDataRedactor(["iPhone", "iPod touch"]);
        var named = "Tamsin" + "'s iPhone";

        Assert.Equal("an iPhone18,1 and an iPod touch", redactor.Redact("an iPhone18,1 and an iPod touch"));
        Assert.Equal("of <device>", redactor.Redact($"of {named}"));
    }

    // The host name of an iPhone can be "localhost", which names nobody.
    [Fact]
    public void ALocalHostNameIsIgnored()
    {
        var redactor = new PersonalDataRedactor(["localhost", "LocalHost"]);

        Assert.Equal("connected to localhost:8080", redactor.Redact("connected to localhost:8080"));
    }

    // The values that the device's redactor gets: the generic name, the re-signed bundle identifier
    // as AltStore writes it, and a host name. The team prefix goes before the known value does.
    [Fact]
    public void ATeamPrefixInFrontOfAKnownBundleIdentifierIsTakenOutWithIt()
    {
        var team = "AB12CD34" + "EF";
        var resigned = "org.sample.app." + team;
        var host = "Tamsins-" + "Laptop.local";
        var redactor = new PersonalDataRedactor(["iPhone", resigned, host]);

        var redacted = redactor.Redact($"signed {team}.{resigned} on {host} (iPhone)");

        Assert.Equal("signed <team>.<redacted> on <redacted> (iPhone)", redacted);
    }

    // A report's own facts stay only where a line holds nothing else.
    [Fact]
    public void AReportKeepsOnlyAWholeLineOfTheAppsOwnFacts()
    {
        var commit = string.Concat(Enumerable.Repeat("0a1b2c3d", 5));

        var redacted = _redactor.RedactReport(
            $"Commit: {commit}\nDepot key: obtained\nCommit: {commit} on {KnownDeviceName}\nDepot key: obtained2");

        Assert.Equal(
            $"Commit: {commit}\nDepot key: obtained\nCommit: <hex> on <redacted>\nDepot key: <redacted>", redacted);
    }
}
