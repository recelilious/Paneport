// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What the player reads after a game, with the one button that closes Paneport.</summary>
public sealed partial class GameEndViewModel : ObservableObject
{
    private readonly GameEnd _end;

    /// <summary>Creates the page.</summary>
    /// <param name="id">The title, or null when it is not known.</param>
    /// <param name="name">The game's name, or null when it is not known.</param>
    /// <param name="end">How the game ended.</param>
    /// <param name="played">How long it was played, or null when that is not known.</param>
    /// <param name="notice">What else to tell of the session, or null.</param>
    /// <param name="close">Ends the app (<see cref="GameServices.CloseApp"/>).</param>
    /// <param name="cover">The title's own cover, or null where only the plain one can show.</param>
    /// <param name="mayNeedSteam">
    /// The guess at what was wrong, that the game may need Steam or that its files may be incomplete,
    /// or null.
    /// </param>
    public GameEndViewModel(
        TitleId? id,
        string? name,
        GameEnd end,
        TimeSpan? played,
        string? notice,
        Action close,
        TitleCover? cover = null,
        string? mayNeedSteam = null)
    {
        ArgumentNullException.ThrowIfNull(end);
        ArgumentNullException.ThrowIfNull(close);
        _end = end;
        Name = name;
        Cover = cover;
        CoverInitial = name is null ? string.Empty : CoverColors.InitialOf(name);
        Colors = name is null || id is null ? null : CoverColors.For(id);
        Heading = end.Kind switch
        {
            GameEndKind.Ended => name is null ? GameEndTexts.GameHasEnded : GameEndTexts.HasEnded(name),
            GameEndKind.ClosedByItself => name is null ? GameEndTexts.GameClosedByItself : GameEndTexts.ClosedByItself(name),
            _ => name is null ? GameEndTexts.GameCouldNotStart : GameEndTexts.CouldNotStart(name),
        };
        Close = new(AboutTexts.CloseApp, new RelayCommand(close));
        Update(played, notice, mayNeedSteam);
    }

    /// <summary>Gets the game's name, or null.</summary>
    public string? Name { get; }

    /// <summary>Gets the title's own cover, or null where only the plain one can show.</summary>
    public TitleCover? Cover { get; }

    /// <summary>Gets the letter on the cover, or an empty text without a name.</summary>
    public string CoverInitial { get; }

    /// <summary>Gets the colors of the cover, or null without a name.</summary>
    public CoverColors? Colors { get; }

    /// <summary>Gets the heading.</summary>
    public string Heading { get; }

    /// <summary>Gets the paragraphs under the heading, with an empty line between them.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    /// <summary>Gets the button that closes Paneport.</summary>
    public ShelfMenuItem Close { get; }

    /// <summary>Takes what became known after the end.</summary>
    /// <param name="played">How long the game was played, or null when that is not known.</param>
    /// <param name="notice">What else to tell of the session, or null.</param>
    /// <param name="mayNeedSteam">
    /// The guess at what was wrong, or null. It stands behind what is known of the end, a crash too.
    /// </param>
    public void Update(TimeSpan? played, string? notice, string? mayNeedSteam = null)
    {
        var first = _end.Detail ?? (_end.Kind == GameEndKind.Ended && played is { } time ? GameEndTexts.Played(time) : null);
        var next = _end.Kind == GameEndKind.Ended ? GameEndTexts.ToPlayAgain : GameEndTexts.ToTryAgain;
        Text = string.Join(
            Environment.NewLine + Environment.NewLine,
            new[] { first, notice, mayNeedSteam, next }.Where(paragraph => !string.IsNullOrEmpty(paragraph)));
    }
}
