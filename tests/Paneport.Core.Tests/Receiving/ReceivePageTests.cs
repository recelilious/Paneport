// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Paneport.Core.Receiving;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// S8.5.28: the page with which a computer's browser sends files, as the app gives it out (C-0004
// section 4, C-0010 section 1). No check runs its script; these hold what can be seen in the files.
public sealed partial class ReceivePageTests
{
    private static readonly string[] s_placeholders = ["count", "have", "left", "name", "size", "total"];

    private static string Html => Read("/");

    private static string Css => Read("/page.css");

    private static string Script => Read("/page.js");

    [Theory]
    [InlineData("/", "text/html; charset=utf-8")]
    [InlineData("/page.css", "text/css; charset=utf-8")]
    [InlineData("/page.js", "text/javascript; charset=utf-8")]
    [InlineData("/texts", "application/json; charset=utf-8")]
    public void TheFourFilesAreFoundWithTheirTypes(string path, string type)
    {
        var file = ReceivePage.Find(path);

        Assert.NotNull(file);
        Assert.Equal(type, file.ContentType);
        Assert.NotEqual(0, file.Bytes.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("//")]
    [InlineData("/page.html")]
    [InlineData("/Page.js")]
    [InlineData("page.js")]
    [InlineData("/page.js/")]
    [InlineData("/texts/")]
    [InlineData("/favicon.ico")]
    [InlineData("/../page.js")]
    [InlineData("/code")]
    [InlineData("/state")]
    public void NothingElseIsFound(string path) => Assert.Null(ReceivePage.Find(path));

    [Fact]
    public void ThePageLoadsNothingFromAnotherServer()
    {
        foreach (var file in (string[])[Html, Css, Script])
        {
            Assert.DoesNotMatch(AnotherServer(), file);
        }

        // Every file that the page names is its own, and the empty icon keeps the browser from
        // asking for one.
        Assert.Equal(
            ["data:,", "/page.css", "/page.js"],
            Named().Matches(Html).Select(match => match.Groups[1].Value));
    }

    [Fact]
    public void TheOnlyCodeIsInTheScript()
    {
        var html = Html;
        Assert.Equal(Regex.Count(html, "<script"), EmptyScript().Count(html));
        Assert.DoesNotMatch(CodeInMarkup(), html);
        Assert.DoesNotMatch(CodeInMarkup(), Css);
        Assert.DoesNotMatch(CodeInScript(), Script);
    }

    [Fact]
    public void EveryFileSaysItsLicense()
    {
        // Without the first word of the line, or the license check of CI takes this one for a license.
        foreach (var file in (string[])[Html, Css, Script])
        {
            Assert.Contains("License-Identifier: MIT", file, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThePageHasNoWordOfItsOwn()
    {
        // What is left of the markup without its comment and its tags is only line ends.
        var words = Tags().Replace(Comments().Replace(Html, string.Empty), string.Empty);

        Assert.Equal(string.Empty, words.Trim());
    }

    [Fact]
    public void EveryTextThatThePageUsesIsThereAndEveryTextIsUsed()
    {
        var used = InMarkup().Matches(Html).Concat(InScript().Matches(Script)).Select(match => match.Groups[1].Value);

        Assert.Equal(
            Words("en-US").Keys.Order(StringComparer.Ordinal),
            used.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheTextsAreThoseOfTheTableInBothLanguages()
    {
        var properties = typeof(ReceivePageTexts).GetProperties(BindingFlags.Public | BindingFlags.Static);
        foreach (var language in (string[])["en-US", "zh-CN"])
        {
            using var culture = language == "zh-CN" ? EnglishTexts.Chinese() : null;
            var texts = Words(language);

            Assert.Equal(properties.Length, texts.Count);
            foreach (var property in properties)
            {
                var key = char.ToLowerInvariant(property.Name[0]) + property.Name[1..];
                Assert.Equal(property.GetValue(null), texts[key]);
            }
        }
    }

    [Fact]
    public void ASentenceThatAlsoStandsForAZipDoesNotSpeakOfAFolderAlone()
    {
        foreach (var text in (string[])[ReceivePageTexts.AnswerOnPhone, ReceivePageTexts.FileChanged])
        {
            Assert.Equal(
                text.Contains("folder", StringComparison.Ordinal), text.Contains("zip", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheTextsComeInTheAppsLanguage()
    {
        using var english = JsonDocument.Parse(Read("/texts"));
        Assert.Equal("en", english.RootElement.GetProperty("lang").GetString());

        using var culture = EnglishTexts.Chinese();
        using var chinese = JsonDocument.Parse(Read("/texts"));
        Assert.Equal("zh-CN", chinese.RootElement.GetProperty("lang").GetString());
        var title = chinese.RootElement.GetProperty("texts").GetProperty("title");
        Assert.Equal("把游戏传到手机", title.GetString());
    }

    [Fact]
    public void BothLanguagesHaveTheSamePlaceholdersAndTheScriptFillsThem()
    {
        var english = Words("en-US");
        Dictionary<string, string> chinese;
        using (EnglishTexts.Chinese())
        {
            chinese = Words("zh-CN");
        }

        var script = Script;
        foreach (var (key, text) in english)
        {
            var names = PlaceholdersOf(text);

            Assert.Equal(names, PlaceholdersOf(chinese[key]));
            Assert.Subset(s_placeholders.ToHashSet(StringComparer.Ordinal), names.ToHashSet(StringComparer.Ordinal));
            if (names.Length == 0)
            {
                continue;
            }

            // The script names what it fills in at the call, or passes the two amounts that it made
            // before.
            var calls = Regex.Matches(script, $$"""text\("{{key}}", (\{[^{}]*\}|amounts)\)""");
            Assert.NotEmpty(calls);
            foreach (var call in calls.Select(match => match.Groups[1].Value))
            {
                var filled = call == "amounts" || call.Contains("...amounts", StringComparison.Ordinal)
                    ? call + " have total"
                    : call;
                Assert.All(names, name => Assert.Matches($@"\b{name}\b", filled));
            }
        }
    }

    // The language is that of the culture which the test holds while it calls.
    private static Dictionary<string, string> Words(string language)
    {
        using var document = JsonDocument.Parse(Read("/texts"));
        Assert.Equal(language == "zh-CN" ? "zh-CN" : "en", document.RootElement.GetProperty("lang").GetString());
        return document.RootElement.GetProperty("texts").EnumerateObject()
            .ToDictionary(text => text.Name, text => text.Value.GetString()!, StringComparer.Ordinal);
    }

    private static string[] PlaceholdersOf(string text) =>
        [.. Placeholder().Matches(text).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

    private static string Read(string path) => Encoding.UTF8.GetString(ReceivePage.Find(path)!.Bytes.Span);

    // A scheme of the web, a name that begins with two slashes, or a style sheet's own ways to
    // load.
    [GeneratedRegex(@"\b(https?|wss?|ftp):|[""'`([<=]\s*//|@import|url\(", RegexOptions.IgnoreCase)]
    private static partial Regex AnotherServer();

    [GeneratedRegex(@"\b(?:href|src)=""([^""]*)""")]
    private static partial Regex Named();

    [GeneratedRegex("""<script\b[^>]*\bsrc="[^"]*"[^>]*></script>""")]
    private static partial Regex EmptyScript();

    // Handlers and styles in the markup, which the server's policy would not run, and a form that
    // sends itself.
    [GeneratedRegex("""\son[a-z]+\s*=|\sstyle\s*=|<style|\saction\s*=|javascript:""", RegexOptions.IgnoreCase)]
    private static partial Regex CodeInMarkup();

    // Ways to make markup or code out of a text. A file's name is shown as text alone.
    [GeneratedRegex(
        """innerHTML|outerHTML|insertAdjacentHTML|document\.write|\beval\b|\bFunction\(|"""
        + """\.on[a-z]+\s*=|setAttribute|\.style\b""")]
    private static partial Regex CodeInScript();

    [GeneratedRegex("<!--.*?-->|<!doctype html>", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"data-text=""(\w+)""")]
    private static partial Regex InMarkup();

    [GeneratedRegex(@"\btext\(""(\w+)""")]
    private static partial Regex InScript();

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
