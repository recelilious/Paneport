// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.NativePage;

internal static class Program
{
    public static void Main(string[] args)
    {
        PageSignal.Start();
        AppDomain.CurrentDomain.UnhandledException += static (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                PageSignal.Failed(exception);
            }
        };
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}
