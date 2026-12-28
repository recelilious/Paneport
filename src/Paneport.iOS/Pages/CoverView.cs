// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Covers;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A cover that stands by itself and not in a row's configuration.
internal sealed class CoverView : UIImageView
{
    private readonly CoverSlot _slot;

    public CoverView()
    {
        _slot = new CoverSlot(() => this, picture => Image = picture);
        ContentMode = UIViewContentMode.ScaleAspectFill;
        ClipsToBounds = true;
        TranslatesAutoresizingMaskIntoConstraints = false;
    }

    public void Show(TitleCover? cover, string initial, CoverColors colors, CoverSize size) =>
        Image = _slot.Draw(cover, initial, colors, size);

    public void Rest() => _slot.Rest();
}
