// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>The pin table that ships inside the app (C-0007 section 6).</summary>
public static class ClientPins
{
    /// <summary>The logical name of the embedded <c>src/guest/dockhost/client-pins.json</c>.</summary>
    public const string ResourceName = "Paneport.ClientPins.json";

    /// <summary>Reads the table that ships in the app. The app never downloads pins.</summary>
    /// <returns>The table, or why it was refused; a missing resource is a refusal too.</returns>
    public static ClientPinReadResult LoadShipped()
    {
        using var stream = typeof(ClientPins).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return ClientPinReadResult.Refused("The pin table is not part of this build.");
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return ClientPinReader.Read(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }
}
