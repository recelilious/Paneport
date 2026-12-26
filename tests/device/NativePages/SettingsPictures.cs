// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the downloads, the settings and the developer mode show
// (docs/design/native-pages.md sections 13 to 15).
internal static class SettingsPictures
{
    public static bool Has(string name) => name is "diagnostics";

    public static async Task OpenAsync(AppServices services, FrameViewModel frame)
    {
        await frame.SelectAsync(FrameTabKind.Settings);
        var page = new DiagnosticsViewModel(services.Host, services.Diagnostics, services.Log);
        await frame.SelectedPages.PushAsync(page, CancellationToken.None);
    }
}
