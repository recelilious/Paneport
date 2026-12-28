// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Covers;

/// <summary>
/// The covers of Steam titles on this device (C-0007 section 4,
/// <c>docs/design/library-and-downloads.md</c> section 17). Each is loaded once, when a page first shows its title, and
/// lies in <c>Library/Caches/Paneport/covers/</c>, which iOS may empty. The folder holds 200 MB at most: the covers
/// that were not shown for the longest time go first. A sign-out deletes them all. Every member may be called on any
/// thread, and none waits for the disk or the network on the caller's.
/// </summary>
public sealed class CoverStore : IDisposable
{
    /// <summary>The name of the folder in <c>Library/Caches/Paneport/</c>.</summary>
    public const string FolderName = "covers";

    internal const int FileLimit = 4_000_000;
    internal const int LoadsAtOnce = 4;

    // The end of the name of a file that is still being written.
    private const string Unfinished = ".part";

    // Room for one load, with a server that does not answer before the one that does.
    private static readonly TimeSpan s_longest = TimeSpan.FromSeconds(20);

    // How long a cover that could not be loaded is left alone, unless TryAgain comes first.
    private static readonly TimeSpan s_pause = TimeSpan.FromMinutes(10);

    private readonly string _folder;
    private readonly ICoverSource _source;
    private readonly Func<bool> _mayLoad;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly SemaphoreSlim _turns = new(LoadsAtOnce);

    // Guards the fields below, and is never held while the disk works.
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Load> _loads = [];
    private readonly Dictionary<string, DateTimeOffset> _failed = [];
    private readonly HashSet<string> _absent = [];
    private int _round;

    // The round in which the covers were last deleted. One of an earlier round belongs to an account that is gone.
    private int _emptied;

    // Whether a cover was asked for while no load might begin. A view asks once, so it would wait for ever.
    private bool _heldBack;
    private bool _saidWhy;

    // Held while the folder changes, so that nothing is written once a sign-out has begun to delete.
    private readonly Lock _disk = new();
    private long? _size;

    /// <summary>Creates the store. Nothing is read or loaded before a page asks.</summary>
    /// <param name="cachesFolder">The full path of <c>Library/Caches/Paneport</c>.</param>
    /// <param name="source">Where the files come from.</param>
    /// <param name="mayLoad">Whether a load may begin now; false while a game runs. It is called on any thread.</param>
    /// <param name="time">The clock.</param>
    /// <param name="log">The log, which never hears a title, a number or an address.</param>
    public CoverStore(string cachesFolder, ICoverSource source, Func<bool> mayLoad, TimeProvider time, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachesFolder);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mayLoad);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _folder = Path.Combine(cachesFolder, FolderName);
        _source = source;
        _mayLoad = mayLoad;
        _time = time;
        _log = log;
    }

    /// <summary>Raised on any thread once every cover was deleted, for whoever keeps pictures of them.</summary>
    public event EventHandler? Emptied;

    // The most bytes that the folder may hold; a test sets fewer.
    internal long FolderLimit { get; init; } = 200_000_000;

    // Changes when covers that could not be loaded may be asked for again, and when all were deleted.
    internal int Round => Volatile.Read(ref _round);

    /// <summary>
    /// Follows the account: a sign-out and the logon of another account delete the covers, and a logon, which shows
    /// that the network is there, lets those that failed be loaded again.
    /// </summary>
    /// <param name="library">The Steam library, whose sign-out waits for the deletion.</param>
    /// <param name="steam">The Steam session.</param>
    public void Follow(ISteamLibrary library, ISteamService steam)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(steam);
        library.AddSignOutStep(_ => EmptyAsync());
        steam.AccountChanged += (_, _) => _ = EmptyAsync();
        steam.StatusChanged += (_, _) =>
        {
            if (steam.Status.State == SteamSessionState.LoggedOn)
            {
                TryAgain();
            }
        };
    }

    /// <summary>Gets the cover of a title.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="file">The name of its cover's file, or null.</param>
    /// <returns>The cover, or null for a title without one.</returns>
    public TitleCover? Of(uint appId, string? file) =>
        CoverFile.IsName(file) ? new TitleCover(this, appId, file!, Round) : null;

    /// <summary>
    /// Lets the covers that could not be loaded, or for which no load might begin, be asked for again at once. One that
    /// the server does not have stays away until the next start of the app.
    /// </summary>
    public void TryAgain()
    {
        lock (_lock)
        {
            if (_failed.Count > 0 || _heldBack)
            {
                _failed.Clear();
                _heldBack = false;
                _saidWhy = false;
                _round++;
            }
        }
    }

    /// <summary>Frees what the turns of the loads hold. No load may run any more.</summary>
    public void Dispose() => _turns.Dispose();

    /// <summary>
    /// Ends every load and deletes every cover. A load that ends later writes nothing, and a <see cref="TitleCover"/> from
    /// before loads nothing any more.
    /// </summary>
    /// <returns>A task that completes when the folder is empty.</returns>
    public Task EmptyAsync()
    {
        lock (_lock)
        {
            foreach (var load in _loads.Values)
            {
                load.GiveUp();
            }

            _loads.Clear();
            _failed.Clear();
            _heldBack = false;
            _absent.Clear();
            _saidWhy = false;
            _emptied = ++_round;
        }

        return Task.Run(() =>
        {
            DeleteAll();
            Emptied?.Invoke(this, EventArgs.Empty);
        });
    }

    // Several pages can wait for one cover; it is loaded once. When the last of them gives up before the load had its
    // turn, there is no load, so a fast scroll through the shelf loads only what stays on the screen.
    internal async Task<string?> OpenAsync(TitleCover cover, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Load? load;
        lock (_lock)
        {
            if (cover.Round < _emptied)
            {
                return null;
            }

            if (!_loads.TryGetValue(cover.Key, out load))
            {
                _loads[cover.Key] = load = new Load();
                var made = load;
                load.Result = Task.Run(() => RunAsync(cover, made), CancellationToken.None);
            }

            load.Waiting++;
        }

        try
        {
            return await load.Result!.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                if (--load.Waiting == 0 && !load.HasBegun)
                {
                    load.GiveUp();
                    Forget(cover.Key, load);
                }
            }
        }
    }

    internal Task DiscardAsync(TitleCover cover, Exception? cause)
    {
        NoteFailure(cover.Key, null, cause ?? new InvalidDataException("The file is no picture."));
        return Task.Run(() =>
        {
            lock (_disk)
            {
                try
                {
                    File.Delete(PathOf(cover));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The folder is gone as well, or the file goes with the next covers that make room.
                }
            }
        });
    }

    private string PathOf(TitleCover cover) => Path.Combine(_folder, cover.Key);

    private async Task<string?> RunAsync(TitleCover cover, Load load)
    {
        var path = PathOf(cover);
        try
        {
            if (IsKept(path))
            {
                return path;
            }

            if (IsLeftAlone(cover.Key))
            {
                return null;
            }

            await _turns.WaitAsync(load.GivenUp).ConfigureAwait(false);
            try
            {
                return MayLoad() && Begin(load) ? await FetchAsync(cover, path, load).ConfigureAwait(false) : null;
            }
            finally
            {
                _turns.Release();
            }
        }
        catch (Exception exception)
        {
            if (!load.GivenUp.IsCancellationRequested)
            {
                NoteFailure(cover.Key, load, exception);
            }

            return null;
        }
        finally
        {
            lock (_lock)
            {
                Forget(cover.Key, load);
            }
        }
    }

    private async Task<string?> FetchAsync(TitleCover cover, string path, Load load)
    {
        using var tooLong = new CancellationTokenSource(s_longest, _time);
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(load.GivenUp, tooLong.Token);
        var bytes = await _source.LoadAsync(cover.AppId, cover.File, FileLimit, ended.Token).ConfigureAwait(false);
        if (bytes is null)
        {
            lock (_lock)
            {
                if (!load.GivenUp.IsCancellationRequested && _absent.Add(cover.Key) && _absent.Count == 1)
                {
                    _log.Write(LogLevel.Information, nameof(CoverStore), "The server has no file for a cover.");
                }
            }

            return null;
        }

        if (bytes.Length > FileLimit || !IsPicture(bytes))
        {
            throw new IOException("The file is no picture.");
        }

        return Keep(path, bytes, load) ? path : null;
    }

    // A JPEG or a PNG by its first bytes.
    private static bool IsPicture(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    // Whether this device has the cover, which is noted as shown now. A file that is no picture, as a loss of power can
    // leave one, does not count, and the next load replaces it.
    private bool IsKept(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            Span<byte> start = stackalloc byte[8];
            using (var file = File.OpenHandle(path))
            {
                if (!IsPicture(start[..RandomAccess.Read(file, start, 0)]))
                {
                    return false;
                }
            }

            File.SetLastWriteTimeUtc(path, _time.GetUtcNow().UtcDateTime);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Writes the file and gives it its name in one step. False once the load was given up, as at a sign-out.
    private bool Keep(string path, byte[] bytes, Load load)
    {
        lock (_disk)
        {
            if (load.GivenUp.IsCancellationRequested)
            {
                return false;
            }

            Directory.CreateDirectory(_folder);
            var size = MakeRoom(bytes.Length);

            // Unknown until the file is there, so that what a write that fails leaves goes with the next one.
            _size = null;
            var unfinished = path + Unfinished;
            File.WriteAllBytes(unfinished, bytes);
            File.SetLastWriteTimeUtc(unfinished, _time.GetUtcNow().UtcDateTime);
            File.Move(unfinished, path, overwrite: true);
            _size = size + bytes.Length;
            return true;
        }
    }

    // Deletes what was not shown for the longest time until the folder has room for one more file. It then goes a tenth
    // below the limit, so that a full folder is not read again for every cover. The size is only counted while the app
    // runs, and iOS may have emptied the folder meanwhile, so the folder itself is read before anything goes. Gives the
    // size of what stays.
    private long MakeRoom(long needed)
    {
        if (_size is { } known && known + needed <= FolderLimit)
        {
            return known;
        }

        var files = new DirectoryInfo(_folder).GetFiles();
        var size = 0L;
        foreach (var file in files)
        {
            // Nothing is being written now, so this is what a run that iOS ended left behind.
            if (file.Name.EndsWith(Unfinished, StringComparison.Ordinal))
            {
                file.Delete();
            }
            else
            {
                size += file.Length;
            }
        }

        if (size + needed > FolderLimit)
        {
            foreach (var file in files.Where(static file => file.Exists).OrderBy(static file => file.LastWriteTimeUtc))
            {
                if (size + needed <= FolderLimit * 9 / 10)
                {
                    break;
                }

                size -= file.Length;
                file.Delete();
            }
        }

        return size;
    }

    private void DeleteAll()
    {
        lock (_disk)
        {
            _size = null;
            try
            {
                if (Directory.Exists(_folder))
                {
                    Directory.Delete(_folder, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write(
                    LogLevel.Warning, nameof(CoverStore), $"Deleting the covers failed with {exception.GetType().Name}.");
            }
        }
    }

    private bool IsLeftAlone(string key)
    {
        lock (_lock)
        {
            return _absent.Contains(key) || (_failed.TryGetValue(key, out var until) && _time.GetUtcNow() < until);
        }
    }

    // One line for all covers that fail until they are tried again, since without a network every one does.
    private void NoteFailure(string key, Load? load, Exception exception)
    {
        lock (_lock)
        {
            if (load is { GivenUp.IsCancellationRequested: true })
            {
                return;
            }

            _failed[key] = _time.GetUtcNow() + s_pause;
            if (_saidWhy)
            {
                return;
            }

            _saidWhy = true;
        }

        var cause = exception.InnerException is { } inner ? $" ({inner.GetType().Name})" : string.Empty;
        _log.Write(
            LogLevel.Warning,
            nameof(CoverStore),
            $"A cover could not be loaded: {exception.GetType().Name}{cause}.");
    }

    private bool MayLoad()
    {
        if (_mayLoad())
        {
            return true;
        }

        lock (_lock)
        {
            _heldBack = true;
        }

        return false;
    }

    private bool Begin(Load load)
    {
        lock (_lock)
        {
            return load.HasBegun = !load.GivenUp.IsCancellationRequested;
        }
    }

    // A load that was given up may have been replaced by a newer one of the same cover.
    private void Forget(string key, Load load)
    {
        if (_loads.TryGetValue(key, out var current) && ReferenceEquals(current, load))
        {
            _loads.Remove(key);
        }
    }

    // One load and those who wait for it. Its fields belong to the lock of the store.
    [SuppressMessage("Design", "CA1001", Justification = "The source has no timer or wait handle to free.")]
    private sealed class Load
    {
        private readonly CancellationTokenSource _givenUp = new();

        public Task<string?>? Result { get; set; }

        public int Waiting { get; set; }

        public bool HasBegun { get; set; }

        public CancellationToken GivenUp => _givenUp.Token;

        // The token says so at once. What waits for it goes on elsewhere, so that nothing of it runs within the lock.
        public void GiveUp() => _ = _givenUp.CancelAsync();
    }
}
