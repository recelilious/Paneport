// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;

namespace Paneport.Core.About;

/// <summary>
/// Paneport's own license, the MIT text of the repository's <c>LICENSES/MIT.txt</c>, which the build
/// embeds in this assembly, so that the About section can show it. The notices of the bundle leave
/// Paneport out (release-engineering.md section 1).
/// </summary>
public sealed class PaneportLicense : INoticeSource
{
    /// <summary>The path under which this source holds the text.</summary>
    public const string Path = "paneport/MIT.txt";

    private const string ResourceName = "Paneport.LICENSE.txt";

    /// <summary>Gets Paneport as a component of its own text page.</summary>
    public static NoticeComponent Component { get; } = new("Paneport", "MIT", "Allowed", [], Path);

    /// <inheritdoc/>
    public async Task<string?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (path != Path || typeof(PaneportLicense).Assembly.GetManifestResourceStream(ResourceName) is not { } stream)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }
}
