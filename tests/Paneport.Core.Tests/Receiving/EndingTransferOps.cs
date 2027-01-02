// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;

namespace Paneport.Core.Tests.Receiving;

// The changes of the disk, counted and written down. The app can end at the n-th one, before or after it is made,
// and then no later one is made; or that one alone fails.
internal sealed class EndingTransferOps(int at = 0, bool after = false, bool once = false) : IFileOps
{
    private readonly PhysicalFileOps _inner = new();

    // Each change as it was asked for, with the name of what it changes, and for a rename of both.
    public List<string> Changes { get; } = [];

    // True once the n-th change was reached.
    public bool Reached { get; private set; }

    // True once the app has ended.
    public bool Ended => Reached && !once;

    // What else happens at that change, such as a phone that has filled up meanwhile.
    public Action? AtTheChange { get; init; }

    public void Move(string source, string destination) =>
        Change($"move {Name(source)} {Name(destination)}", () => _inner.Move(source, destination));

    public void Replace(string source, string destination) =>
        Change($"replace {Name(source)} {Name(destination)}", () => _inner.Replace(source, destination));

    public long CreateFile(string path, Func<Stream, long> write)
    {
        var written = 0L;
        Change($"create {Name(path)}", () => written = _inner.CreateFile(path, write));
        return written;
    }

    public void CreateDirectory(string path) => Change($"folder {Name(path)}", () => _inner.CreateDirectory(path));

    public void DeleteFile(string path) => Change($"delete {Name(path)}", () => _inner.DeleteFile(path));

    public void DeleteFolder(string path) => Change($"remove {Name(path)}", () => _inner.DeleteFolder(path));

    public void SetModified(string path, DateTime modified) =>
        Change($"time {Name(path)}", () => _inner.SetModified(path, modified));

    private static string Name(string path) => Path.GetFileName(path);

    private void Change(string what, Action make)
    {
        if (Ended)
        {
            throw new IOException("The app has ended.");
        }

        Changes.Add(what);
        if (Changes.Count != at)
        {
            make();
            return;
        }

        Reached = true;
        AtTheChange?.Invoke();
        if (after)
        {
            make();
        }

        throw new IOException("The app ends here.");
    }
}
