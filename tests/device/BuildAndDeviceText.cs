// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The build and the device that the developer screen shows above its entries (L2 steps 1 and 2):
// the build, the device, the memory limit with the Game Mode level, and the entitlements, as the
// Diagnostics page gives them.
internal static class BuildAndDeviceText
{
    public static string Of(DiagnosticsViewModel diagnostics)
    {
        List<string> lines =
        [
            "Build",
            .. diagnostics.BuildRows.Select(Line),
            "Device",
            .. diagnostics.DeviceRows.Select(Line),
            $"Memory limit: {diagnostics.MemoryLimit}",
            $"Game Mode level: {diagnostics.GameModeLevel}",
            "Entitlements",
            .. diagnostics.EntitlementRows.Select(Line),
        ];
        return string.Join('\n', lines);
    }

    private static string Line(DiagnosticsRow row) => $"{row.Label}: {row.Value}";
}
