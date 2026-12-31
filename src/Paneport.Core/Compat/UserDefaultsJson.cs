// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace Paneport.Core.Compat;

// The file of the user's defaults: the fields of a title's entry that C-0008 section 1 allows it, with
// schemaVersion, read and written by the same mapper and rules as an entry. Any other field is refused.
internal static class UserDefaultsJson
{
    // The defaults in the file's bytes, or null and the kind of the first rule that they break.
    public static (UserDefaults? Defaults, CompatRule? Broken) Read(ReadOnlySpan<byte> utf8Json)
    {
        var (document, problems) = TitleEntryJson.Parse(utf8Json);
        if (document is null)
        {
            return (null, problems[0].Rule);
        }

        if (HoldsAnotherField(document))
        {
            return (null, CompatRule.NotAllowed);
        }

        var found = new List<CompatProblem>();
        var entry = TitleDocumentMapper.FromDocument(document, found, needsId: false);
        if (entry is not null)
        {
            TitleEntryRules.CheckSettings(entry, found);
        }

        return entry is null || found.Count > 0 ? (null, found[0].Rule) : (From(entry), null);
    }

    public static byte[] Write(UserDefaults defaults)
    {
        var entry = new TitleEntry
        {
            Id = null!,
            Runtimes = defaults.Runtimes,
            JitPoolMiB = defaults.JitPoolMiB,
            Translator = defaults.Translator,
            Graphics = defaults.Graphics,
            Prefix = defaults.Prefix,
            TouchLayout = defaults.TouchLayout,
            ControlPresets = defaults.ControlPresets,
            Play = defaults.Play,
        };
        var problems = new List<CompatProblem>();
        TitleEntryRules.CheckSettings(entry, problems);
        if (problems.Count > 0)
        {
            throw new ArgumentException($"The defaults break a rule: {problems[0]}", nameof(defaults));
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(
            TitleDocumentMapper.ToDocument(entry), CompatJsonContext.Default.TitleDocument);
        return [.. json, (byte)'\n'];
    }

    // The fields that the table of C-0008 section 1 leaves to the entries and the device layer.
    private static bool HoldsAnotherField(TitleDocument document) =>
        document.Id is not null || document.Name is not null || document.Executable is not null
        || document.Architecture is not null || document.Drm is not null || document.Launch is not null
        || document.WithoutSteam is not null
        || document.GraphicsApi is not null || document.MemoryEstimateMiB is not null
        || document.Environment is not null || document.HelperPolicy is not null || document.Rating is not null
        || document.Reports is not null;

    private static UserDefaults From(TitleEntry entry) => new()
    {
        Runtimes = entry.Runtimes,
        JitPoolMiB = entry.JitPoolMiB,
        Translator = entry.Translator,
        Graphics = entry.Graphics,
        Prefix = entry.Prefix,
        TouchLayout = entry.TouchLayout,
        ControlPresets = entry.ControlPresets,
        Play = entry.Play,
    };
}
