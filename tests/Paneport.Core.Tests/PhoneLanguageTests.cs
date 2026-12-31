// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.Shelf;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

/// <summary>S8.6.7: the language of programs for which the player chose none: the phone's.</summary>
public sealed class PhoneLanguageTests
{
    [Theory]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh-Hans-AU", "zh-CN")]
    [InlineData("zh-Hans-HK", "zh-CN")]
    [InlineData("zh-Hans-TW", "zh-CN")]
    [InlineData("zh-Hant-CN", "zh-TW")]
    [InlineData("zh-Hant-US", "zh-TW")]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("zh-HK", "zh-TW")]
    [InlineData("zh-MO", "zh-TW")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh", "zh-CN")]
    [InlineData("ZH_hant_hk", "zh-TW")]
    [InlineData("yue-Hant-HK", "zh-TW")]
    [InlineData("yue-Hans-CN", "zh-CN")]
    [InlineData("en", "en-US")]
    [InlineData("en-Latn", "en-US")]
    [InlineData("en-US", "en-US")]
    [InlineData("en-us", "en-US")]
    [InlineData("en-GB", "en-GB")]
    [InlineData("en-AU", "en-US")]
    [InlineData("en-IN", "en-US")]
    [InlineData("en-001", "en-US")]
    [InlineData("fr-CA", "fr-FR")]
    [InlineData("de-AT", "de-DE")]
    [InlineData("it-CH", "it-IT")]
    [InlineData("ja", "ja-JP")]
    [InlineData("ja-US", "ja-JP")]
    [InlineData("ko-KR", "ko-KR")]
    [InlineData("pl-PL", "pl-PL")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("ru-UA", "ru-RU")]
    [InlineData("es-MX", "es-ES")]
    [InlineData("es-419", "es-ES")]
    [InlineData("th-TH", null)]
    [InlineData("nb-NO", null)]
    [InlineData("fil-PH", null)]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void ThePhonesTagStandsForALanguageThatTheAppOffers(string? phone, string? expected) =>
        Assert.Equal(expected, LocaleOption.ForPhone(phone)?.Tag);

    [Fact]
    public void EveryOfferedLanguageStandsForItself() => Assert.All(
        LocaleOption.Supported, option => Assert.Equal(option.Tag, LocaleOption.ForPhone(option.Tag)?.Tag));

    [Theory]
    [InlineData(null, "en-US")]
    [InlineData("th-TH", "en-US")]
    [InlineData("zh-Hant-HK", "zh-TW")]
    public void ProgramsAreEnglishWhereTheAppOffersNoLanguageOfThePhones(string? phone, string expected)
    {
        using var workspace = new ImportWorkspace();

        var compat = phone is null ? workspace.Compat : workspace.CompatOnPhone(phone);

        Assert.Equal(expected, compat.AutomaticLocale);
    }

    // The names of an old zip archive are read by the programs' language, or by the phone's where that one
    // has no code page (docs/design/file-manager.md section 5). The two must not disagree on a phone.
    [Theory]
    [InlineData("zh-Hans-CN")]
    [InlineData("zh-Hans-HK")]
    [InlineData("zh-Hant-TW")]
    [InlineData("zh-HK")]
    [InlineData("zh-SG")]
    [InlineData("yue-Hant-HK")]
    [InlineData("ja-US")]
    [InlineData("ko-KR")]
    [InlineData("de-DE")]
    public void TheAutomaticLanguageReadsAnArchivesNamesAsThePhonesDoes(string phone) =>
        Assert.Equal(ZipContents.CodePageOf(phone), ZipContents.CodePageOf(LocaleOption.ForPhone(phone)?.Tag));

    // The page of the defaults has no database of its own, so the frame hands it the language.
    [Fact]
    public async Task TheFramesPageOfTheDefaultsSaysThePhonesLanguage()
    {
        using var games = new SteamGameFixture(workspace: new ImportWorkspace());
        var fixture = new ShelfFixture();
        fixture.Fakes.Games = OnPhone(games, "ja-JP");
        var settings = await SettingsPageTests.OpenAsync(fixture);

        SettingsPageTests.Plain(settings, "Defaults").Command!.Execute(null);

        var page = Assert.IsType<DefaultsPageViewModel>(fixture.Frame.SelectedPages.Top);
        fixture.Run();
        Assert.Equal(
            "Automatic: Japanese (Japan)",
            SettingsPageTests.Row<SettingRowViewModel>(page, "Program language").Value);
    }

    [Fact]
    public async Task TheOlderSettingsPageShowsThePhonesLanguageWithoutSavingIt()
    {
        using var games = new SteamGameFixture(workspace: new ImportWorkspace());
        var fakes = new FakeServices { Games = OnPhone(games, "ko-KR") };
        var shell = new ShellViewModel(fakes.ToAppServices());

        await shell.OpenSectionCommand.ExecuteAsync(ShellSection.Settings);

        var page = Assert.IsType<SettingsViewModel>(shell.CurrentPage);
        Assert.Equal("ko-KR", page.SelectedLocale?.Tag);
        Assert.Null(fakes.UserDefaults.Saved.Play);
    }

    // The services of a running app, over the database of a phone of that language.
    private static GameServices OnPhone(SteamGameFixture games, string language) => new()
    {
        Compat = games.Workspace.CompatOnPhone(language),
        Importer = games.Games.Importer,
        Controller = games.Games.Controller,
        Monitor = games.Games.Monitor,
        Records = games.Games.Records,
        Input = games.Games.Input,
        Exit = games.Games.Exit,
        CreateRedactor = games.Games.CreateRedactor,
    };
}
