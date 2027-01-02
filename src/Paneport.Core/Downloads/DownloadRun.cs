// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// Runs one download to its end (docs/design/library-and-downloads.md sections 7 to 11): manifests,
// plan, staging folder, the exact check of free space, the missing chunks, the read-back check and
// the commit. It knows nothing of the queue and tells it only through the sink. A cancellation
// ends it with OperationCanceledException at any point before the commit has begun; from the saved
// phase on, nothing cancels it.
internal sealed class DownloadRun
{
    private const int VerifyRounds = 3;
    private const string LogSource = nameof(DownloadRun);

    private readonly RunEnvironment _env;
    private readonly DownloadRecord _record;
    private readonly IRunSink _sink;
    private readonly DownloadFolder _folder;
    private long _stillToWrite;

    internal DownloadRun(RunEnvironment env, DownloadRecord record, IRunSink sink)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(sink);
        _env = env;
        _record = record.Clone();
        _sink = sink;
        _folder = new DownloadFolder(env.Files, env.Folders.DownloadOf(record.AppId));
    }

    internal async Task<DownloadOutcome> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_record.Phase == DownloadPhase.Committing)
            {
                await CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await DownloadAsync(cancellationToken).ConfigureAwait(false);
            }

            return DownloadOutcome.Finished;
        }
        catch (RunFailure failure)
        {
            return DownloadOutcome.Failed(failure.Reason, failure.Message);
        }
        catch (DownloadRefusedException refused)
        {
            _env.Log.Write(LogLevel.Warning, LogSource, string.Create(CultureInfo.InvariantCulture, $"The content of app {_record.AppId} was refused ({refused.Reason})."));
            return DownloadOutcome.Failed(DownloadStopReason.RefusedContent, refused.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _env.Log.Write(LogLevel.Warning, LogSource, string.Create(CultureInfo.InvariantCulture, $"Writing app {_record.AppId} failed with {exception.GetType().Name}."));
            return DiskFailure();
        }
    }

    // The words of a disk error: a lack of space when the volume has less than what is still to write.
    private DownloadOutcome DiskFailure()
    {
        var still = Interlocked.Read(ref _stillToWrite);
        if (_env.FreeBytes(_env.Folders.Downloads) is { } free && free < still)
        {
            return DownloadOutcome.Failed(DownloadStopReason.NoSpace, FreeSpace.NotEnoughText(FreeSpace.Needed(still), free));
        }

        return DownloadOutcome.Failed(DownloadStopReason.DiskError, DownloadTexts.DiskError);
    }

    private async Task DownloadAsync(CancellationToken cancellationToken)
    {
        var steamWait = new SteamWait(_env.Steam, _env.Time, _sink);
        var retry = new ContentRetry(steamWait, _env.Time, _env.Log);
        var manifestLoader = new RunManifests(_env, _record, _folder, retry, _sink);
        var manifests = await manifestLoader.LoadAsync(cancellationToken).ConfigureAwait(false);

        var installFolder = _env.Folders.InstallFolderOf(_record.InstallFolder);
        var rootBytes = Math.Max(Encoding.UTF8.GetByteCount(installFolder), Encoding.UTF8.GetByteCount(_folder.FilesPath));
        var plan = InstallPlan.Create(
            manifests,
            _record.Kind == DownloadKind.Update ? await InstalledFilesAsync(installFolder, cancellationToken).ConfigureAwait(false) : null,
            rootBytes);
        if (plan.SkippedLinks > 0)
        {
            _env.Log.Write(LogLevel.Information, LogSource, string.Create(CultureInfo.InvariantCulture, $"App {_record.AppId} has {plan.SkippedLinks} links, which are not created."));
        }

        // The space is checked before the first file is created, from the journal alone (a refused
        // download creates no game file, section 7). The journal can claim chunks whose files are gone,
        // so the check is made again when the read-back drops chunks.
        var journalled = _folder.JournalledBytes(plan);
        Interlocked.Exchange(ref _stillToWrite, plan.TotalBytes - journalled);
        _sink.Total(plan.TotalBytes);
        CheckSpace(plan.TotalBytes - journalled);

        using (var staged = _folder.OpenStaging(plan))
        {
            Interlocked.Exchange(ref _stillToWrite, plan.TotalBytes - staged.WrittenBytes);
            _sink.Written(() => staged.WrittenBytes);

            var versions = _record.Depots.Select(static depot => depot.Version).ToList();
            var fetcher = new ChunkFetcher(_env.Content, versions, retry, new TrackingSink(_sink, this, plan.TotalBytes));
            var installed = _record.Kind == DownloadKind.Update ? new InstalledContent(plan, installFolder) : null;
            await fetcher.FetchAsync(staged, plan, staged.MissingChunks(), installed, cancellationToken).ConfigureAwait(false);

            // The files are read back before anything moves, and every chunk of the plan must be
            // there: a chunk that fails the check or was never written is fetched again, a few
            // rounds at most, and then the download fails and nothing reaches the library.
            var readBack = new ReadBackProgress(_sink);
            for (var round = 0; ; round++)
            {
                _sink.Finishing();
                await staged.VerifyAsync(readBack, cancellationToken).ConfigureAwait(false);
                var missing = staged.MissingChunks();
                if (missing.Count == 0)
                {
                    break;
                }

                if (round >= VerifyRounds)
                {
                    throw new RunFailure(DownloadStopReason.DamagedData, DownloadTexts.DamagedData);
                }

                Interlocked.Exchange(ref _stillToWrite, plan.TotalBytes - staged.WrittenBytes);
                CheckSpace(plan.TotalBytes - staged.WrittenBytes);
                _sink.Written(() => staged.WrittenBytes);
                _sink.FetchingAgain();
                await fetcher.FetchAsync(staged, plan, missing, installed, cancellationToken).ConfigureAwait(false);
            }

            // Once, before the phase is saved: the files and the journal are on storage, not only
            // in the cache that the read-back went through (section 8).
            staged.FlushToDisk(cancellationToken, flushed: readBack.Repeat);
        }

        // The manifests are whole once more before they are needed after a stop.
        await manifestLoader.EnsureSavedAsync(cancellationToken).ConfigureAwait(false);
        await CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task CommitAsync(CancellationToken cancellationToken)
    {
        _sink.Finishing();
        if (!_sink.TryBeginCommit())
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new OperationCanceledException(cancellationToken);
        }

        if (_record.Phase != DownloadPhase.Committing)
        {
            _record.Phase = DownloadPhase.Committing;
            _sink.RecordChanged(_record.Clone());
            await _folder.SaveRecordAsync(_record.Clone(), CancellationToken.None).ConfigureAwait(false);
        }

        await new RunCommit(_env, _record, _folder).RunAsync().ConfigureAwait(false);
    }

    private void CheckSpace(long stillToWrite)
    {
        var free = _env.FreeBytes(_env.Folders.Downloads);
        if (!FreeSpace.IsEnough(free, stillToWrite))
        {
            throw new RunFailure(DownloadStopReason.NoSpace, FreeSpace.NotEnoughText(FreeSpace.Needed(stillToWrite), free!.Value));
        }
    }

    // What an update knows of the installed title: its old manifests when they can be read, and the
    // size of each installed file. Without the old manifests the plan takes every file as new, and
    // user configuration files that exist stay.
    private async Task<InstalledFiles> InstalledFilesAsync(string installFolder, CancellationToken cancellationToken)
    {
        var manifests = new List<DepotManifestData>();
        if (_env.InstalledOf(_record.AppId) is { } installed)
        {
            var store = new DownloadFolder(_env.Files, _env.Folders.InstalledManifestsOf(_record.AppId));
            foreach (var depot in installed.Depots)
            {
                var version = new DepotVersion(_record.AppId, depot.DepotId, depot.ManifestId);
                if (await store.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false) is not { } manifest)
                {
                    manifests.Clear();
                    break;
                }

                manifests.Add(manifest);
            }
        }

        return new InstalledFiles(manifests, path => SizeOfInstalled(installFolder, path));
    }

    private static long? SizeOfInstalled(string installFolder, string path)
    {
        if (SafeTree.RunsThroughLink(installFolder, path, includeLast: true))
        {
            return null;
        }

        var file = new FileInfo(InstallPath.Combine(installFolder, path));
        return file.Exists ? file.Length : null;
    }

    // Hands the check's count to the sink on the thread that reads, which System.Progress would not.
    private sealed class ReadBackProgress(IRunSink sink) : IProgress<long>
    {
        private long _bytes;

        public void Report(long value)
        {
            _bytes = value;
            sink.ReadBack(value);
        }

        public void Repeat() => sink.ReadBack(_bytes);
    }

    // Keeps the run's own account of what is still to write, for the words of a disk error.
    private sealed class TrackingSink(IRunSink inner, DownloadRun run, long total) : IRunSink
    {
        public void Total(long bytes) => inner.Total(bytes);

        public void Written(Func<long> bytes) => inner.Written(() =>
        {
            var written = bytes();
            Interlocked.Exchange(ref run._stillToWrite, Math.Max(0, total - written));
            return written;
        });

        public void Fetched(long bytes) => inner.Fetched(bytes);

        public void Waiting(int change) => inner.Waiting(change);

        public void Finishing() => inner.Finishing();

        public void ReadBack(long bytes) => inner.ReadBack(bytes);

        public void FetchingAgain() => inner.FetchingAgain();

        public bool TryBeginCommit() => inner.TryBeginCommit();

        public void RecordChanged(DownloadRecord record) => inner.RecordChanged(record);
    }
}
