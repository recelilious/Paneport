// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreAnimation;
using Paneport.Core.Covers;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The cover that one view shows: the title's own, which fades in once it is there, and the plain one until then and for
// a title that has none. The main thread alone uses it.
internal sealed class CoverSlot(Func<UIView> view, Action<UIImage> show)
{
    private const double SecondsToFade = 0.25;

    private TitleCover? _cover;
    private CoverSize _size;
    private UIImage? _picture;
    private CancellationTokenSource? _load;

    // Never merged: which way to fade is tried, and when the last one began.
    public static int Way { get; set; }

    public static long FadedAt { get; set; }

    // The picture to show now. The title's own is asked for once, however often the view is drawn.
    public UIImage Draw(TitleCover? cover, string initial, CoverColors colors, CoverSize size)
    {
        if (cover is null)
        {
            Clear();
        }
        else if (size != _size || (cover != _cover && (_picture is null || cover.Key != _cover?.Key)))
        {
            Clear();
            (_cover, _size) = (cover, size);
            _picture = OwnCover.Find(cover, size);
            if (_picture is null)
            {
                _ = LoadAsync(cover, size);
            }
        }

        return _picture ?? PlainCover.Draw(initial, colors, size);
    }

    // The view left the screen, so it waits for nothing. One that has its picture keeps it.
    public void Rest()
    {
        if (_picture is null)
        {
            Clear();
        }
    }

    private void Clear()
    {
        // What waits for the load can go on within its cancellation, so the slot is empty before that.
        var load = _load;
        _load = null;
        _cover = null;
        _size = default;
        _picture = null;
        load?.Cancel();
    }

    private async Task LoadAsync(TitleCover cover, CoverSize size)
    {
        // It has no timer, so there is nothing to dispose of.
        var load = new CancellationTokenSource();
        _load = load;
        UIImage? picture = null;
        try
        {
            picture = await OwnCover.LoadAsync(cover, size, load.Token);
        }
        catch (OperationCanceledException)
        {
            // The view shows something else by now, or nothing.
        }

        if (_load != load)
        {
            return;
        }

        _load = null;
        if (picture is not null)
        {
            _picture = picture;
            Fade(view(), () => show(picture));
        }
    }

    public static void Fade(UIView view, Action change)
    {
        FadedAt = Stopwatch.GetTimestamp();
        if (Way == 1)
        {
            view.Layer.AddAnimation(new CATransition { Duration = SecondsToFade }, "cover");
            change();
            return;
        }

        UIView.Transition(
            view,
            SecondsToFade,
            UIViewAnimationOptions.TransitionCrossDissolve | UIViewAnimationOptions.AllowUserInteraction,
            change,
            static () => { });
    }
}
