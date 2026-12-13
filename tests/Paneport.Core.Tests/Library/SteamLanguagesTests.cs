// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Settings;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.2: Steam's name for each locale of the app settings, and the fallbacks.
public sealed class SteamLanguagesTests
{
    [Theory]
    [InlineData("zh-CN", "schinese")]
    [InlineData("zh-TW", "tchinese")]
    [InlineData("en-GB", "english")]
    [InlineData("en-US", "english")]
    [InlineData("fr-FR", "french")]
    [InlineData("de-DE", "german")]
    [InlineData("it-IT", "italian")]
    [InlineData("ja-JP", "japanese")]
    [InlineData("ko-KR", "koreana")]
    [InlineData("pl-PL", "polish")]
    [InlineData("pt-BR", "brazilian")]
    [InlineData("ru-RU", "russian")]
    [InlineData("es-ES", "spanish")]
    public void EveryLocaleOfTheSettingsHasItsSteamName(string tag, string expected) =>
        Assert.Equal(expected, SteamLanguages.NameFor(tag));

    [Fact]
    public void TheTableCoversEveryLocaleThatTheSettingsOffer()
    {
        foreach (var option in LocaleOption.Supported)
        {
            Assert.NotEqual(string.Empty, SteamLanguages.NameFor(option.Tag));
        }

        Assert.Equal(13, LocaleOption.Supported.Count);
    }

    [Theory]
    [InlineData("zh", "schinese")]
    [InlineData("zh-Hans-CN", "schinese")]
    [InlineData("zh-Hant", "tchinese")]
    [InlineData("zh-HK", "tchinese")]
    [InlineData("fr-CA", "french")]
    [InlineData("fr", "french")]
    [InlineData("es-MX", "spanish")]
    [InlineData("pt-PT", "brazilian")]
    [InlineData("pt", "brazilian")]
    [InlineData("DE-at", "german")]
    [InlineData("ja_JP", "japanese")]
    [InlineData("en", "english")]
    [InlineData("sv-SE", "english")]
    [InlineData("xx", "english")]
    [InlineData("", "english")]
    [InlineData("  ", "english")]
    [InlineData(null, "english")]
    public void ALocaleWithoutAnEntryFallsBackByItsLanguagePartThenToEnglish(string? tag, string expected) =>
        Assert.Equal(expected, SteamLanguages.NameFor(tag));
}
