// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The tests take the texts that a player reads from the library's table.
global using Paneport.Core.Texts;

using System.Globalization;
using System.Runtime.CompilerServices;

namespace Paneport.Tests.Shared;

// The tests compare English sentences, so the user interface's culture is English whatever language
// the computer has. A test of the Chinese texts sets its own culture and puts this one back. The
// culture of numbers and dates stays the computer's.
internal static class EnglishTexts
{
    [ModuleInitializer]
    internal static void Set()
    {
        var english = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }

    // Makes the texts Chinese until the result is disposed, for the test that calls it.
    public static IDisposable Chinese() => Of("zh-CN");

    // Makes the phone's language another one until the result is disposed, for the test that calls it.
    public static IDisposable Of(string language) => new Culture(CultureInfo.GetCultureInfo(language));

    // The classes of the table.
    public static Type[] Tables() =>
    [
        .. typeof(UiLanguage).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(UiLanguage).Namespace && type.Name.EndsWith("Texts", StringComparison.Ordinal)),
    ];

    // A text of the table by its member's name, for the data of a theory, which takes constants only.
    public static string Text(Type table, string member) => (string)table.GetProperty(member)!.GetValue(null)!;

    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

        public Culture(CultureInfo culture) => CultureInfo.CurrentUICulture = culture;

        public void Dispose() => CultureInfo.CurrentUICulture = _before;
    }
}
