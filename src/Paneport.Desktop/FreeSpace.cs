// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Storage;

namespace Paneport.Desktop;

// The free space of the drive that holds a folder, for the library's check before a download. The
// folder may not exist yet, so the question goes to its nearest folder that does.
internal static class FreeSpace
{
    public static long? Of(string path)
    {
        try
        {
            return NearestFolder.Of(path) is { } folder && Path.GetPathRoot(folder) is { Length: > 0 } root
                ? new DriveInfo(root).AvailableFreeSpace
                : null;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // The library starts the download when the system gives no free space, as an import does.
            return null;
        }
    }
}
