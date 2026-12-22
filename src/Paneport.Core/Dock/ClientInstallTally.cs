// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// Counts the bytes worked through and reports them when a megabyte has passed since the last report
// and at the end, so that many small files do not flood the UI thread.
internal sealed class ClientInstallTally(long total, IProgress<ClientInstallProgress>? progress)
{
    private const long ReportStep = 1024 * 1024;

    private long _done;
    private long _reported;

    internal void Add(long bytes) => MoveTo(_done + bytes);

    // Goes to a point that is known, such as the end of a package; it never goes back.
    internal void MoveTo(long done)
    {
        _done = Math.Clamp(done, _done, total);
        if (_done != _reported && (_done == total || _done - _reported >= ReportStep))
        {
            _reported = _done;
            progress?.Report(new ClientInstallProgress(_done, total));
        }
    }
}
