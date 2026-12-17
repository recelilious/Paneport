// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace Paneport.Core.About;

/// <summary>
/// The index of the notices, <c>licenses/index.json</c>, format 1 (release-engineering.md
/// section 2): the third-party components in the order that the screen lists them.
/// </summary>
/// <param name="Format">The format, 1.</param>
/// <param name="Components">The components, in order.</param>
public sealed record NoticeIndex(int Format, IReadOnlyList<NoticeComponent> Components)
{
    /// <summary>The file's path relative to the <c>licenses</c> folder.</summary>
    public const string Path = "index.json";

    /// <summary>The format that this reader reads.</summary>
    public const int ReadableFormat = 1;

    /// <summary>Reads an index.</summary>
    /// <param name="json">The file's text.</param>
    /// <returns>The index, or null when the text is not an index of format 1 whose every component has a name, a license, sources and a relative text path.</returns>
    public static NoticeIndex? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        NoticeIndex? index;
        try
        {
            index = JsonSerializer.Deserialize(json, NoticeIndexJsonContext.Default.NoticeIndex);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }

        // A null element of a list is not covered by the nullable annotations, so it is checked here.
        return index is { Format: ReadableFormat, Components: { } components }
            && components.All(static component =>
                component is { Name.Length: > 0, License.Length: > 0, Category: not null, Sources: { } sources }
                && !sources.Contains(null!)
                && IsRelativePath(component.Text))
            ? index
            : null;
    }

    /// <summary>
    /// Gets whether a path is one that the notices may name: relative, with forward slashes, and
    /// with no part that is empty, <c>.</c> or <c>..</c>, and no backslash or colon.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether the path stays inside the <c>licenses</c> folder.</returns>
    public static bool IsRelativePath(string? path) =>
        !string.IsNullOrEmpty(path)
        && !path.AsSpan().ContainsAny('\\', ':', '\0')
        && path.Split('/').All(static part => part.Length > 0 && part != "." && part != "..");
}

/// <summary>A component of the notices.</summary>
/// <param name="Name">The component's name, as the register of C-0003 section 6 writes it.</param>
/// <param name="License">Its license, as the register writes it.</param>
/// <param name="Category">The leading word of its category, <c>Allowed</c> or <c>Conditional</c>.</param>
/// <param name="Sources">The packages and other sources that it comes from.</param>
/// <param name="Text">The path of its text, relative to the index.</param>
/// <param name="Credit">The credit that its license asks for, or null where it asks for none.</param>
public sealed record NoticeComponent(
    string Name,
    string License,
    string Category,
    IReadOnlyList<string> Sources,
    string Text,
    string? Credit = null);
