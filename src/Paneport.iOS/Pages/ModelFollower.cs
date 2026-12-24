// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CoreFoundation;

namespace Paneport.IOS.Pages;

// Draws a view model when it is first followed and after its changes, once for all the changes of one turn of
// the main loop. A view that is not on the screen follows nothing, so it never keeps its view model listening.
internal sealed class ModelFollower(Action draw)
{
    private INotifyPropertyChanged? _model;
    private bool _pending;

    public void Start(INotifyPropertyChanged model)
    {
        Stop();
        _model = model;
        model.PropertyChanged += OnChanged;
        draw();
    }

    public void Stop()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnChanged;
            _model = null;
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_pending)
        {
            return;
        }

        _pending = true;
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            _pending = false;
            if (_model is not null)
            {
                draw();
            }
        });
    }
}
