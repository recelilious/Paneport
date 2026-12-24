// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;

namespace Paneport.NativePage;

internal static class Texts
{
    public static string Get(string key) => NSBundle.MainBundle.GetLocalizedString(key, null, null).ToString();
}
