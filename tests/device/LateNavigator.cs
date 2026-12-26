// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The navigator of a page that is made before the frame of the pages: the console, which follows the
// host's lines from the launch on. No page is shown before the frame exists.
internal sealed class LateNavigator : INavigator
{
    public INavigator? Pages { get; set; }

    public Task PushAsync(PageViewModel page, CancellationToken cancellationToken) =>
        Shell?.PushAsync(page, cancellationToken) ?? Task.CompletedTask;
}
