// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Logging;
using UIKit;

namespace Paneport.IOS.Pages;

// Pulling a list down reads again. iOS's sign for it stays until that is done.
internal static class Pulling
{
    public static void Reads(this UIScrollView list, IAsyncRelayCommand refresh, ILog log)
    {
        var sign = new UIRefreshControl();
        sign.ValueChanged += async (_, _) =>
        {
            try
            {
                await refresh.ExecuteAsync(null);
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Warning, nameof(Pulling), $"Refreshing failed with {exception.GetType().Name}.");
            }
            finally
            {
                sign.EndRefreshing();
            }
        };
        list.RefreshControl = sign;

        // An empty list can be pulled down too.
        list.AlwaysBounceVertical = true;
    }
}
