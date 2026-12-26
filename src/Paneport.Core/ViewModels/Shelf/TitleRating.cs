// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The shape that stands beside a rating's words.</summary>
public enum TitleRatingLevel
{
    /// <summary>A green circle.</summary>
    Good,

    /// <summary>An amber square.</summary>
    Fair,

    /// <summary>A red diamond.</summary>
    Poor,
}

/// <summary>How well a title runs, as its page says it.</summary>
/// <param name="Level">The shape.</param>
/// <param name="Text">The words.</param>
public sealed record TitleRating(TitleRatingLevel Level, string Text)
{
    /// <summary>
    /// Makes the rating of a title from its entries. Only a report that counts for what this phone runs makes
    /// one: neither "untested" nor the rating of another build or another program does.
    /// </summary>
    /// <param name="title">The title's entries, or null when they are not read.</param>
    /// <returns>The rating, or null for none.</returns>
    internal static TitleRating? Of(CompatTitle? title)
    {
        if (title?.Effective is not { } settings
            || settings.ReviewedClassification is ReviewedClassificationUse.OtherProgram or ReviewedClassificationUse.UnreviewedBuild)
        {
            return null;
        }

        return settings.Rating switch
        {
            CompatRating.Perfect => new(TitleRatingLevel.Good, TitleTexts.Perfect),
            CompatRating.Playable => new(TitleRatingLevel.Fair, TitleTexts.Playable),
            CompatRating.Runs => new(TitleRatingLevel.Poor, TitleTexts.Runs),
            CompatRating.Boots => new(TitleRatingLevel.Poor, TitleTexts.Boots),
            CompatRating.Broken => new(TitleRatingLevel.Poor, TitleTexts.Broken),
            _ => null,
        };
    }
}
