// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Core.Files;

// Every change that the file manager makes on the disk goes through one of these, so that a test can make any
// one of them fail, or end the app at it.
internal interface IFileOps
{
    // Renames a file or a folder in one step. It fails when something is at the destination.
    void Move(string source, string destination);

    // Renames a file over another one in one step. Only the journal of a run is replaced so.
    void Replace(string source, string destination);

    // Makes a file at a path that is free from what write gives it, and flushes it to storage. A file that does
    // not become whole is deleted again. It returns what write returned.
    long CreateFile(string path, Func<Stream, long> write);

    void CreateDirectory(string path);

    // Deletes a file, or a link and never what it leads to.
    void DeleteFile(string path);

    // Deletes a folder, which has to be empty.
    void DeleteFolder(string path);

    // Gives a file another time of its last change, in UTC.
    void SetModified(string path, DateTime modified);
}

internal sealed class PhysicalFileOps : IFileOps
{
    public void Move(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.Directory) != 0)
        {
            Directory.Move(source, destination);
        }
        else
        {
            File.Move(source, destination, overwrite: false);
        }
    }

    public void Replace(string source, string destination) => File.Move(source, destination, overwrite: true);

    public long CreateFile(string path, Func<Stream, long> write)
    {
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var whole = false;
        try
        {
            long written;
            using (output)
            {
                written = write(output);

                // A rename follows, and it must not be on storage before what it renames.
                output.Flush(flushToDisk: true);
            }

            whole = true;
            return written;
        }
        finally
        {
            if (!whole)
            {
                TryDelete(path);
            }
        }
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void SetModified(string path, DateTime modified) => File.SetLastWriteTimeUtc(path, modified);

    public void DeleteFile(string path)
    {
        if (SafeTree.IsLink(path))
        {
            SafeTree.DeleteLink(path);
        }
        else
        {
            SafeTree.DeleteFile(path);
        }
    }

    public void DeleteFolder(string path)
    {
        try
        {
            Directory.Delete(path, recursive: false);
        }
        catch (UnauthorizedAccessException)
        {
            File.SetAttributes(path, FileAttributes.Directory);
            Directory.Delete(path, recursive: false);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It lies in the folder of a run, which goes with it, and the first failure is the one to report.
        }
    }
}
