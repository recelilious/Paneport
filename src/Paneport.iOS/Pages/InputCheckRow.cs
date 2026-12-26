// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.ViewModels;

namespace Paneport.IOS.Pages;

// A row of the input check that is not a controller. What it shows is the page's own, so it changes with the page.
internal abstract class InputCheckRow(InputCheckViewModel page) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => Page.PropertyChanged += value;
        remove => Page.PropertyChanged -= value;
    }

    protected InputCheckViewModel Page { get; } = page;
}

// A text of the page.
internal sealed class InputCheckTextRow(InputCheckViewModel page, Func<InputCheckViewModel, string> text)
    : InputCheckRow(page)
{
    public string Text => text(Page);
}

// The area for the fingers, and where they are.
internal sealed class InputCheckTouchRow(InputCheckViewModel page) : InputCheckRow(page)
{
    public string Text => Page.TouchText;

    public Action<uint, Paneport.Core.Input.TouchPhase, double, double> Touch => Page.Touch;
}
