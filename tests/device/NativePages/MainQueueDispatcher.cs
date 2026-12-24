// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.Hosting;

namespace Paneport.DeviceTest.NativePages;

// The view models' way to the UI thread, over the main queue.
internal sealed class MainQueueDispatcher : IUiDispatcher
{
    public void Post(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);

    public void PostBackground(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);
}
