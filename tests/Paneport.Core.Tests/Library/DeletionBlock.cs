// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Core.Tests.Library;

// Makes the deletion of one file fail on the system that runs the test, and lets it work again when
// disposed. Windows refuses to delete a file that is open without sharing; the others refuse to
// delete in a folder that cannot be written, unless the test runs with every right, when the test
// is skipped. Not a test itself.
internal sealed class DeletionBlock : IDisposable
{
    private readonly FileStream? _stream;
    private readonly string? _folder;
    private readonly UnixFileMode _mode;

    private DeletionBlock(FileStream? stream, string? folder, UnixFileMode mode)
    {
        _stream = stream;
        _folder = folder;
        _mode = mode;
    }

    public static DeletionBlock Create(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            return new DeletionBlock(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None), folder: null, default);
        }

        if (Environment.IsPrivilegedProcess)
        {
            Assert.Skip("A process with every right can delete in any folder.");
        }

        var folder = Path.GetDirectoryName(file)!;
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new DeletionBlock(stream: null, folder, mode);
    }

    public void Dispose()
    {
        _stream?.Dispose();
        if (_folder is not null && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_folder, _mode);
        }
    }
}
