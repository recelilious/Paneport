// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The shell's navigator for a page that is made before the shell: the console, which follows the
// host's lines from the launch on. No page is shown before the shell exists.
internal sealed class LateNavigator : INavigator
{
    public INavigator? Shell { get; set; }

    public Task PushAsync(PageViewModel page, CancellationToken cancellationToken) =>
        Shell?.PushAsync(page, cancellationToken) ?? Task.CompletedTask;
}
