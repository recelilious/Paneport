// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Globalization;
using System.Text;
using Paneport.Core.Steam;

namespace Paneport.Core.Launch;

// Counts what Steam's app information says of the apps of one look at the library, for the log.
// Nobody has seen Steam's words for the launch options yet, so the lines show them beside the
// numbers. They hold no name, app ID, path, argument or description: a word of Steam's is written
// only when it looks like one.
internal static class SteamFactsCount
{
    private const int MaxWords = 16;
    private const int MaxWordLength = 24;

    private static readonly SearchValues<char> s_wordCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789_,");

    // At most three lines, and none when no app came with facts, as with the list's cache.
    internal static IReadOnlyList<string> Lines(IReadOnlyList<SteamOwnedApp> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);
        var facts = apps.Select(static app => app.Facts).OfType<SteamAppFacts>().ToList();
        if (facts.Count == 0)
        {
            return [];
        }

        var options = facts.SelectMany(static one => one.Launch).ToList();
        var types = Words(options.Select(static option => option.Type));
        var systems = Words(options.Select(static option => option.OsList));
        var architectures = Words(options.Select(static option => option.Architecture));
        var conditions = Words(options.SelectMany(ConditionsOf));
        var parts = Words(options.SelectMany(PartsOf));
        return
        [
            Numbers(facts),
            $"Words of the launch options: type {types}; system list {systems}; architecture {architectures}.",
            $"Names in the launch options: conditions {conditions}; parts {parts}.",
        ];
    }

    private static string Numbers(List<SteamAppFacts> facts)
    {
        var choices = facts.Select(static one => SteamProgramRule.Choose(one.Launch, null)).ToList();
        var reasons = new StringBuilder();
        foreach (var group in choices.Where(static choice => choice.Problem is not null).GroupBy(static choice => choice.Problem!.Value).OrderBy(static group => group.Key))
        {
            reasons.Append(CultureInfo.InvariantCulture, $" {group.Key}={group.Count()}");
        }

        var whole = facts.Count(static one => !one.MissingToken
            && one.HasConfig
            && one.Keys.CegPublicKey != SteamKeyState.NotRead
            && one.Keys.CheckGuid != SteamKeyState.NotRead
            && one.Keys.CheckGuids != SteamKeyState.NotRead);
        var none = choices.Count(static choice => choice.Program is null);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Steam on {facts.Count} apps: {whole} came whole, {facts.Count(static one => one.MissingToken)} with a missing token, "
            + $"{facts.Count(static one => !one.HasConfig)} without a config section. One program for {facts.Count - none}, none for {none}{(none == 0 ? string.Empty : ":" + reasons)}. "
            + $"Keys: cegpublickey {facts.Count(static one => one.Keys.CegPublicKey == SteamKeyState.Found)}, "
            + $"checkguid {facts.Count(static one => one.Keys.CheckGuid == SteamKeyState.Found)}, "
            + $"checkguids {facts.Count(static one => one.Keys.CheckGuids == SteamKeyState.Found)}.");
    }

    private static IEnumerable<string> ConditionsOf(SteamLaunchOption option) =>
        Present(("oslist", option.OsList), ("osarch", option.Architecture), ("betakey", option.BetaKey), ("ownsdlc", option.OwnsDlc))
            .Concat(option.OtherConditions.Select(static condition => condition.Name));

    private static IEnumerable<string> PartsOf(SteamLaunchOption option) =>
        Present(
            ("executable", option.Executable),
            ("arguments", option.Arguments),
            ("workingdir", option.WorkingDirectory),
            ("type", option.Type),
            ("description", option.Description))
            .Concat(ConditionsOf(option).Any() ? ["config"] : [])
            .Concat(option.OtherParts.Select(static part => part.Name));

    private static IEnumerable<string> Present(params (string Name, string? Value)[] members) =>
        members.Where(static member => member.Value is not null).Select(static member => member.Name);

    // The most frequent words first, each with its count. Whatever does not look like a word, and
    // what is left after the most frequent ones, is counted as "other" and never written.
    private static string Words(IEnumerable<string?> values)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var other = 0;
        foreach (var value in values.OfType<string>())
        {
            if (value.Length is > 0 and <= MaxWordLength && !value.AsSpan().ContainsAnyExcept(s_wordCharacters))
            {
                counts[value] = counts.GetValueOrDefault(value) + 1;
            }
            else
            {
                other++;
            }
        }

        var ordered = counts.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key, StringComparer.Ordinal).ToList();
        other += ordered.Skip(MaxWords).Sum(static pair => pair.Value);
        var written = ordered.Take(MaxWords).Select(static pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value}")).ToList();
        if (other > 0)
        {
            written.Add(string.Create(CultureInfo.InvariantCulture, $"other={other}"));
        }

        return written.Count == 0 ? "none" : string.Join(' ', written);
    }
}
