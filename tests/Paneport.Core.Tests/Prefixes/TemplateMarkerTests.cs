// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// The marker of a template prefix is read strictly.
public sealed class TemplateMarkerTests
{
    [Fact]
    public void AValidMarkerIsRead()
    {
        var ok = Parse("""{ "schema": 1, "version": 3, "wineRevision": "abc123", "replaceOnUpdate": ["drive_c/windows/"] }""", out var marker);

        Assert.True(ok);
        Assert.Equal(3, marker!.Version);
        Assert.Equal("abc123", marker.WineRevision);
        Assert.Equal(["drive_c/windows/"], marker.ReplaceOnUpdate);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "schema": 2, "version": 1, "wineRevision": "a", "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": 0, "wineRevision": "a", "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": 1.5, "wineRevision": "a", "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": "1", "wineRevision": "a", "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a" }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": ["drive_c/windows"] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": ["/drive_c/"] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": ["../outside/"] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": ["a\\b/"] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [3] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "\ud800", "replaceOnUpdate": [] }""")]
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": ["\udc00/"] }""")]
    public void AMarkerWithAProblemIsRefused(string json)
    {
        Assert.False(Parse(json, out var marker));
        Assert.Null(marker);
    }

    [Fact]
    public void TheMaterializeListIsReadAndAMarkerWithoutOneHasNone()
    {
        Assert.True(Parse(
            """{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "materialize": [{ "path": "drive_c/windows/system32/a.dll", "from": "aarch64-windows/a.dll" }] }""",
            out var marker));
        Assert.Equal([new MaterializedFile("drive_c/windows/system32/a.dll", "aarch64-windows/a.dll")], marker!.MaterializedFiles);

        Assert.True(Parse("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [] }""", out var plain));
        Assert.Empty(plain!.MaterializedFiles);
    }

    [Theory]
    [InlineData("""{ "path": "a/b.dll" }""")]
    [InlineData("""{ "from": "a/b.dll" }""")]
    [InlineData("""{ "path": "/a/b.dll", "from": "x/y.dll" }""")]
    [InlineData("""{ "path": "a/../b.dll", "from": "x/y.dll" }""")]
    [InlineData("""{ "path": "a/b.dll", "from": "x/../../y.dll" }""")]
    [InlineData("""{ "path": "a/b.dll/", "from": "x/y.dll" }""")]
    [InlineData("""{ "path": "a\\b.dll", "from": "x/y.dll" }""")]
    [InlineData("""{ "path": "C:/b.dll", "from": "x/y.dll" }""")]
    [InlineData("3")]
    public void AMaterializeEntryWithAProblemIsRefused(string entry)
    {
        Assert.False(Parse(
            $$"""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "materialize": [{{entry}}] }""",
            out _));
    }

    [Fact]
    public void AMaterializeListThatNamesAPathTwiceOrIsNoListIsRefused()
    {
        const string Pair = """{ "path": "a/b.dll", "from": "x/y.dll" }""";
        Assert.False(Parse($$"""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "materialize": [{{Pair}}, {{Pair}}] }""", out _));
        Assert.False(Parse("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "materialize": {} }""", out _));
    }

    [Fact]
    public void TheRegistryListIsReadAndAMarkerWithoutOneHasNone()
    {
        Assert.True(Parse(
            """
            { "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "registry": [
              { "file": "system.reg", "key": "Software\\Microsoft\\Wow64", "existing": "replace" },
              { "file": "user.reg", "key": "Software", "existing": "keep" }] }
            """,
            out var marker));
        Assert.Equal(
            [new RegistryRule("system.reg", @"Software\Microsoft\Wow64", true), new RegistryRule("user.reg", "Software", false)],
            marker!.RegistryRules);

        Assert.True(Parse("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [] }""", out var plain));
        Assert.Empty(plain!.RegistryRules);
    }

    [Theory]
    [InlineData("""{ "file": "other.reg", "key": "Software", "existing": "keep" }""")]
    [InlineData("""{ "file": "../system.reg", "key": "Software", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Software\\", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Software\\\\Wow6432Node", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Soft]ware", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Software\n", "existing": "keep" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Software", "existing": "merge" }""")]
    [InlineData("""{ "file": "system.reg", "key": "Software" }""")]
    [InlineData("3")]
    public void ARegistryEntryWithAProblemIsRefused(string entry)
    {
        Assert.False(Parse(
            $$"""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "registry": [{{entry}}] }""",
            out _));
    }

    [Theory]
    [InlineData("system.reg", @"software\\WOW6432Node", false)]
    [InlineData("system.reg", @"Software\\Wow6432Node\\Classes", false)]
    [InlineData("system.reg", "Software", false)]
    [InlineData("system.reg", @"Software\\Wow6432Node2", true)]
    [InlineData("user.reg", @"Software\\Wow6432Node", true)]
    public void TwoRulesForOneKeyAreRefused(string file, string key, bool allowed)
    {
        var json =
            $$"""
            { "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "registry": [
              { "file": "system.reg", "key": "Software\\Wow6432Node", "existing": "keep" },
              { "file": "{{file}}", "key": "{{key}}", "existing": "keep" }] }
            """;

        Assert.Equal(allowed, Parse(json, out _));
    }

    [Fact]
    public void ARegistryMemberThatIsNoListIsRefused() =>
        Assert.False(Parse("""{ "schema": 1, "version": 1, "wineRevision": "a", "replaceOnUpdate": [], "registry": {} }""", out _));

    private static bool Parse(string json, out TemplateMarker? marker) =>
        TemplateMarker.TryParse(Encoding.UTF8.GetBytes(json), out marker, out _);
}
