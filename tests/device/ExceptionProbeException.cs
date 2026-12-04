// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.DeviceTest;

// What every probe of the exception probes page throws. Its message holds a made-up path and a
// made-up token, assembled when the exception is made, so that no source holds a literal of such a
// shape. The device check looks for them in the record, the log and Diagnostics, where a message
// must never appear (C-0010 section 2), and the type's name is the only thing that should.
internal sealed class ExceptionProbeException : Exception
{
    public ExceptionProbeException(string probe)
        : base(MakeMessage(probe))
    {
    }

    private static string MakeMessage(string probe)
    {
        var path = string.Join('/', string.Empty, "Users", "probe-user", "Documents", "probe-note.txt");
        var token = string.Concat("probe-secret-", Guid.NewGuid().ToString("N"));
        return $"The probe \"{probe}\" threw. File {path}, token {token}.";
    }
}
