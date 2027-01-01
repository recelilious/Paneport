// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Reflection;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Texts;

/// <summary>
/// Every text of the table, in both languages (<c>docs/design/app-shell.md</c> section 5.1): each
/// public member of each class whose name ends in Texts, with every kind of argument it takes.
/// </summary>
public sealed class TextTableTests
{
    // The only calls that give an empty text: a session may start, or a download waits for nothing, and nothing is to
    // be said.
    private static readonly string[] s_empty = ["DockTexts.Describe(Ready)", "DownloadTexts.WaitingFor(None)"];

    // The one call whose English writes a word where Chinese writes the number: "Interrupted once".
    private static readonly string[] s_word = ["OverlayTexts.Interrupted(1)"];

    private static readonly Type[] s_tables = EnglishTexts.Tables();

    [Fact]
    public void EveryTextSaysItInBothLanguages()
    {
        var faults = new List<string>();
        var texts = 0;
        foreach (var table in s_tables)
        {
            foreach (var property in table.GetProperties(BindingFlags.Public | BindingFlags.Static))
            {
                if (property.PropertyType == typeof(string))
                {
                    texts++;
                    Check($"{table.Name}.{property.Name}", [], () => (string)property.GetValue(null)!, faults);
                }
            }

            foreach (var method in table.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (method.ReturnType != typeof(string) || method.IsSpecialName)
                {
                    continue;
                }

                texts++;
                foreach (var arguments in ArgumentsOf(method))
                {
                    var call = $"{table.Name}.{method.Name}({string.Join(", ", arguments)})";
                    Check(call, arguments, () => (string)method.Invoke(null, arguments)!, faults);
                }
            }
        }

        Assert.Empty(faults);

        // A search that finds no member would pass as well.
        Assert.True(texts > 400, texts.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void NoClassKeepsAText() => Assert.Empty(
        typeof(UiLanguage).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(UiLanguage).Namespace)
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(field => field.FieldType == typeof(string) || typeof(IEnumerable<string>).IsAssignableFrom(field.FieldType))
            .Select(field => $"{field.DeclaringType!.Name}.{field.Name}"));

    [Theory]
    [InlineData("zh-CN", true)]
    [InlineData("zh-Hans", true)]
    [InlineData("zh-Hans-CN", true)]
    [InlineData("en-US", false)]
    [InlineData("ja-JP", false)]
    [InlineData("", false)]
    public void TheUserInterfaceCultureChoosesTheLanguage(string name, bool chinese)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);

            Assert.Equal(chinese, UiLanguage.IsChinese);
            Assert.Equal(chinese ? "取消" : "Cancel", CommonTexts.Cancel);
            Assert.Equal("Cancel", UiLanguage.InEnglish(() => CommonTexts.Cancel));
            Assert.Equal(name, CultureInfo.CurrentUICulture.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static void Check(string call, object[] arguments, Func<string> text, List<string> faults)
    {
        var english = text();
        string chinese;
        using (EnglishTexts.Chinese())
        {
            chinese = text();
        }

        if (s_empty.Contains(call) && english.Length == 0 && chinese.Length == 0)
        {
            return;
        }

        if (english.Length == 0 || english != english.Trim() || english.Any(IsChinese))
        {
            faults.Add($"{call}: English is \"{english}\"");
        }

        if (chinese.Length == 0 || chinese != chinese.Trim() || !chinese.Any(IsChinese))
        {
            faults.Add($"{call}: Chinese is \"{chinese}\"");
        }

        foreach (var argument in arguments)
        {
            if (argument is string or int or uint or long or ulong or double && !s_word.Contains(call))
            {
                var written = Convert.ToString(argument, CultureInfo.InvariantCulture)!;
                if (english.Contains(written, StringComparison.Ordinal) != chinese.Contains(written, StringComparison.Ordinal)
                    || (argument is string && !chinese.Contains(written, StringComparison.Ordinal)))
                {
                    faults.Add($"{call}: \"{written}\" is not in both, \"{english}\" and \"{chinese}\"");
                }
            }
        }
    }

    // Each text argument a marker of its own and each number a value of its own, once more with 1 for
    // every number, which English writes differently; each choice of a flag and of an enumeration.
    private static IEnumerable<object[]> ArgumentsOf(MethodInfo method)
    {
        var parameters = method.GetParameters();
        IEnumerable<object[]> calls = [[]];
        for (var at = 0; at < parameters.Length; at++)
        {
            var type = parameters[at].ParameterType;
            var number = 101 + at;
            object[] values =
                type == typeof(string) ? [$"<{at}>"]
                : type == typeof(bool) ? [false, true]
                : type == typeof(TimeSpan) ? [TimeSpan.FromMinutes(number), TimeSpan.Zero]
                : type.IsEnum ? [.. Enum.GetValuesAsUnderlyingType(type).Cast<object>().Select(value => Enum.ToObject(type, value))]
                : [Convert.ChangeType(number, type, CultureInfo.InvariantCulture), Convert.ChangeType(1, type, CultureInfo.InvariantCulture)];
            calls = [.. calls.SelectMany(call => values.Select(value => (object[])[.. call, value]))];
        }

        return calls;
    }

    private static bool IsChinese(char character) => character is >= '一' and <= '鿿';
}
