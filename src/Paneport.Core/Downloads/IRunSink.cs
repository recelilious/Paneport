// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// What a download run tells the queue that owns it. The run knows nothing of the queue beyond this.
// Calls come from any thread and none of them waits.
internal interface IRunSink
{
    // The bytes that the run has to write in all, once the plan is made.
    void Total(long bytes);

    // Reads the bytes that are written so far, installed chunks that were copied included. The reader
    // is called while nothing else reports, so that a late report never takes the number back.
    void Written(Func<long> bytes);

    // Bytes that came from Steam and were written just now, for the speed.
    void Fetched(long bytes);

    // One more (+1) or one less (-1) fetch that waits for Steam.
    void Waiting(int change);

    // Every chunk is written and the files are being checked and moved.
    void Finishing();

    // The bytes that the current check has read back so far. Told for each chunk, and again for each
    // file that is flushed to storage after it, when the number stands still.
    void ReadBack(long bytes);

    // The check found chunks that have to be fetched again, so the run is finishing no more.
    void FetchingAgain();

    // Claims the commit. False when a stop was requested before: the run then ends as cancelled.
    // After true, nothing cancels the run.
    bool TryBeginCommit();

    // The run changed what download.json holds, for example its phase or its depots.
    void RecordChanged(DownloadRecord record);
}
