// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Files;

namespace Paneport.Core.Receiving;

// The folder receiving/ (docs/design/receiving.md section 6): list.json while a transfer is unfinished,
// whole.json once only the move into the Import folder is left, and the files below new/. Every path in it and
// every change of the disk is here, and each change but the writing of a part goes through IFileOps.
internal sealed class TransferFolder(string root, IFileOps files)
{
    private string List => Path.Combine(root, "list.json");

    private string Whole => Path.Combine(root, "whole.json");

    private string Draft => Path.Combine(root, "draft");

    internal string NewFolder => Path.Combine(root, "new");

    internal bool HasList => File.Exists(List);

    internal bool HasWhole => File.Exists(Whole);

    internal TransferList? ReadList() => TransferList.ReadOwn(File.ReadAllBytes(List));

    internal TransferList? ReadWhole() => TransferList.ReadOwn(File.ReadAllBytes(Whole));

    // From the rename on there is a transfer of this list.
    internal void WriteList(TransferList list)
    {
        MakeFolder(root);
        Drop(Draft);
        var bytes = list.ToBytes();
        _ = files.CreateFile(Draft, output =>
        {
            output.Write(bytes);
            return bytes.Length;
        });
        files.Replace(Draft, List);
        DropWhole();
    }

    // Says that everything is there. A whole.json that could not be deleted earlier is in the way.
    internal void Freeze()
    {
        DropWhole();
        files.Move(List, Whole);
    }

    // Takes that back where the files did not get into the Import folder. A list that is there is the newer one.
    internal void Unfreeze()
    {
        if (!HasList && HasWhole)
        {
            files.Replace(Whole, List);
        }
    }

    internal void DropWhole() => Drop(Whole);

    // The files below new/ by their paths there, with '/' between names. A link is no file, and nothing is
    // looked for behind one.
    internal Dictionary<string, DiskEntry> Measure()
    {
        var found = new Dictionary<string, DiskEntry>(StringComparer.Ordinal);
        if (!SafeTree.IsLink(NewFolder) && Directory.Exists(NewFolder))
        {
            Measure(NewFolder, string.Empty, found);
        }

        return found;
    }

    // Deletes below new/ every link, every file that keep does not name, and every folder that is then empty, so
    // that nothing stands where a file or a folder of the list belongs.
    internal void Tidy(IReadOnlySet<string> keep, CancellationToken cancellationToken)
    {
        if (SafeTree.IsLink(NewFolder) || File.Exists(NewFolder))
        {
            files.DeleteFile(NewFolder);
        }
        else if (Directory.Exists(NewFolder))
        {
            _ = Tidy(NewFolder, string.Empty, keep, cancellationToken);
        }
    }

    // Makes a file of no byte, unless it is there. No part ever meets such a file.
    internal void MakeEmpty(string relative)
    {
        var path = PathOf(relative);
        MakeFolder(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        if (file.Exists && file.Length == 0)
        {
            return;
        }

        Drop(path);
        _ = files.CreateFile(path, static _ => 0);
    }

    // Makes a folder that holds nothing, unless it is there.
    internal void MakeEmptyFolder(string relative) => MakeFolder(PathOf(relative));

    // Opens a file to write from a place of it on. What is there behind that place stays: it is written over.
    internal FileStream Open(string relative, long offset, long size)
    {
        var path = PathOf(relative);
        if (offset == 0)
        {
            MakeFolder(Path.GetDirectoryName(path)!);
        }

        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, bufferSize: 0);
        try
        {
            var length = stream.Length;
            if (length < offset)
            {
                // Writing on would leave a hole of zeros in a file whose length then looks right.
                throw new IOException("A file is shorter than what has arrived of it.");
            }

            if (length > size)
            {
                stream.SetLength(offset);
            }

            stream.Position = offset;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    internal bool Holds(string name) => Path.Exists(Path.Combine(NewFolder, name));

    // The one step by which everything reaches the Import folder. It replaces nothing there.
    internal string Arrive(string name, bool isFolder, string import)
    {
        if (SafeTree.IsLink(import))
        {
            throw new IOException("A link stands where the Import folder is.");
        }

        MakeFolder(import);
        var free = FileManager.FreeName(name, isFolder, FileManager.NamesIn(import));
        var destination = Path.Combine(import, free);
        files.Move(Path.Combine(NewFolder, name), destination);
        return destination;
    }

    // What is left once the files are in the Import folder.
    internal void Forget()
    {
        DropWhole();
        FileRun.DeleteTree(files, NewFolder, null);
    }

    // Deletes the transfer. The lists go first: what has lost its list is never taken for whole.
    internal void Delete()
    {
        DropWhole();
        Drop(List);
        FileRun.DeleteTree(files, NewFolder, null);
        Drop(Draft);
    }

    // Deletes what lies here without a list, before a new transfer begins. A whole.json without a list is then
    // left over from a transfer that is done.
    internal void Sweep()
    {
        if (HasList)
        {
            // Whoever asks for this believes that there is no transfer. Where that is wrong, nothing is lost.
            throw new IOException("A list is there that was not read.");
        }

        DropWhole();
        FileRun.DeleteTree(files, NewFolder, null);
        Drop(Draft);
    }

    private static void Measure(string folder, string prefix, Dictionary<string, DiskEntry> found)
    {
        foreach (var entry in DiskEntry.Read(folder))
        {
            if (entry.IsLink)
            {
                continue;
            }

            if (entry.IsFolder)
            {
                Measure(entry.FullPath, string.Concat(prefix, entry.Name, "/"), found);
            }
            else
            {
                found[prefix + entry.Name] = entry;
            }
        }
    }

    // True when nothing is left in the folder.
    private bool Tidy(string folder, string prefix, IReadOnlySet<string> keep, CancellationToken cancellationToken)
    {
        var empty = true;
        foreach (var entry in DiskEntry.Read(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = prefix + entry.Name;
            if (entry.IsFolder && !entry.IsLink)
            {
                if (Tidy(entry.FullPath, relative + "/", keep, cancellationToken))
                {
                    files.DeleteFolder(entry.FullPath);
                }
                else
                {
                    empty = false;
                }
            }
            else if (!entry.IsLink && keep.Contains(relative))
            {
                empty = false;
            }
            else
            {
                files.DeleteFile(entry.FullPath);
            }
        }

        return empty;
    }

    private string PathOf(string relative) => InstallPath.Combine(NewFolder, relative);

    private void MakeFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            files.CreateDirectory(path);
        }
    }

    private void Drop(string path)
    {
        if (File.Exists(path) || SafeTree.IsLink(path))
        {
            files.DeleteFile(path);
        }
    }
}
