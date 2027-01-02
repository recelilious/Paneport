// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Receiving;

// What is read from the disk: after an ended run of the app, after a failure, and for a deletion.
internal sealed partial class Transfer
{
    private void DeleteCore()
    {
        // The player can ask for this while the last part is on its way. What is complete stays.
        if (Status.Step == TransferStep.Done)
        {
            return;
        }

        _asked = null;
        try
        {
            _folder.Delete();
            _unfinished = null;
            _isEarlier = false;
            _read = true;
            Say(LogLevel.Information, "What had arrived is deleted.");
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            Say(LogLevel.Error, $"Deleting what has arrived failed with {exception.GetType().Name}.");
            _read = false;
            try
            {
                ReadDisk();
            }
            catch (Exception again) when (IsDisk(again))
            {
                Say(LogLevel.Error, $"Reading the transfer failed with {again.GetType().Name}.");
            }
        }

        _ = ShowIdle();
    }

    // Runs once, before anything else.
    private async Task PutRightAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_folder.HasList || !_folder.HasWhole || !await FinishAsync().ConfigureAwait(false))
            {
                ReadDisk();
            }
        }
        catch (Exception exception)
        {
            // The next call tries to read again. Nothing is changed before the disk is read.
            Say(LogLevel.Error, $"Putting right what an ended run left failed with {exception.GetType().Name}.");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // The app ended after everything had arrived. False when it stays an unfinished transfer.
    private async Task<bool> FinishAsync()
    {
        if (_folder.ReadWhole() is not { } list)
        {
            return false;
        }

        // Half a folder never reaches Import, so the lengths are compared once more.
        var disk = _folder.Measure();
        if (!_folder.Holds(list.Name)
            || !list.Files.All(file => disk.TryGetValue(list.PathInNew(file), out var entry)
                && entry.Size == file.Size))
        {
            return false;
        }

        string arrived;
        try
        {
            using (await _options.Gate.EnterAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (_options.GameRuns())
                {
                    return false;
                }

                arrived = _folder.Arrive(list.Name, !list.IsZip, _import);
            }
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            Say(LogLevel.Error, $"Moving what has arrived failed with {exception.GetType().Name}.");
            return false;
        }

        _read = true;
        Arrived(list, arrived, 0);
        return true;
    }

    // Reads what lies in receiving/, unless it was read. Nothing that has arrived is deleted here.
    private void ReadDisk()
    {
        if (_read)
        {
            return;
        }

        _unfinished = null;
        _isEarlier = false;

        // Without its files, a whole list is all that is left of a transfer that reached the Import folder.
        if (!_folder.HasList && _folder.HasWhole && _folder.ReadWhole() is { } whole && !_folder.Holds(whole.Name))
        {
            _folder.DropWhole();
        }

        _folder.Unfreeze();
        if (_folder.HasList)
        {
            // A whole list beside it is what a finished transfer left behind.
            _folder.DropWhole();
            if (_folder.ReadList() is { } list)
            {
                _unfinished = OnDisk(list);
                _isEarlier = _unfinished.Have > 0;
            }
            else
            {
                _unfinished = Unknown();
            }
        }

        if (_unfinished is null)
        {
            _folder.Delete();
        }

        _read = true;
        _ = ShowIdle();
    }

    private TransferPositions OnDisk(TransferList list)
    {
        var positions = new TransferPositions(list);
        var disk = _folder.Measure();
        for (var i = 0; i < list.Files.Count; i++)
        {
            if (disk.TryGetValue(list.PathInNew(list.Files[i]), out var entry) && entry.Size <= list.Files[i].Size)
            {
                positions.Set(i, entry.Size, entry.Size);
            }
        }

        positions.Refresh();
        return positions;
    }

    // A list that cannot be read, over files that have arrived: a transfer of which no file is known, under the
    // name of what is there, so that a new list asks before anything is thrown away.
    private TransferPositions? Unknown()
    {
        var disk = _folder.Measure();
        var bytes = disk.Values.Sum(entry => entry.Size);
        if (bytes == 0)
        {
            return null;
        }

        Say(LogLevel.Warning, "The list of the unfinished transfer cannot be read.");
        var first = disk.Keys.Order(StringComparer.Ordinal).First();
        var cut = first.IndexOf('/', StringComparison.Ordinal);
        var list = new TransferList
        {
            Format = TransferList.CurrentFormat,
            Kind = cut < 0 ? TransferList.ZipKind : TransferList.FolderKind,
            Name = cut < 0 ? first : first[..cut],

            // One entry that no list can name stands for all that is there.
            Files = [new TransferFile(string.Empty, bytes, 0)],
        };
        var positions = new TransferPositions(list);
        positions.Set(0, bytes, bytes);
        positions.Refresh();
        return positions;
    }

    // After a failure: takes what stands in the way of the list's files out of it, and checks what the memory
    // says against the disk.
    private void Heal()
    {
        // A folder that was never read is left to the next read of it.
        if (!_read)
        {
            return;
        }

        try
        {
            // Without an unfinished transfer a whole.json is a finished one's, which must not come back.
            if (_unfinished is not null)
            {
                _folder.Unfreeze();
            }

            if (!_folder.HasList)
            {
                _unfinished = null;
                return;
            }

            if (_folder.ReadList() is not { } list)
            {
                _unfinished = Unknown();
                return;
            }

            _folder.Tidy(list.Files.Select(list.PathInNew).ToHashSet(StringComparer.Ordinal), CancellationToken.None);
            _unfinished = _unfinished is null ? OnDisk(list) : Compare(list).Positions;
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            _read = false;
            Say(LogLevel.Error, $"Reading the transfer failed with {exception.GetType().Name}.");
        }
    }

    // A failed write or move. With too little room on the phone that is the reason, else none is known. need is
    // that of a list that was not taken, or 0 for what is awaited of the one that is.
    private TransferRefusal Failed(string what, Exception exception, long need, out long missing)
    {
        Say(LogLevel.Error, $"{what} failed with {exception.GetType().Name}.");
        Heal();
        missing = Short(need > 0 || _unfinished is not { } positions ? need : Need(positions));
        return missing > 0 ? TransferRefusal.NoSpace : TransferRefusal.Failed;
    }
}
