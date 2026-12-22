// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.DeviceTest;

// The record of the memory page's runs, one file in the caches folder. The stream has no buffer, so a line
// is in the kernel once Append returns, and the app's end cannot take it back. Append is safe on any thread
// and never throws, because the pressure source's handler calls it from native code: it keeps the failure,
// and the run ends on it.
internal sealed class MemoryRecordFile(string path) : IDisposable
{
    public const string FileName = "memory-runs.txt";

    private readonly Lock _lock = new();
    private FileStream? _stream;
    private volatile bool _failed;

    public string Path { get; } = path;

    public bool Failed => _failed;

    // A run starts on a line of its own, also after one that was cut off, and forgets an earlier failure.
    public void Begin(string line)
    {
        _failed = false;
        Append("\n" + line);
    }

    public void Append(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        lock (_lock)
        {
            try
            {
                _stream ??= Open();
                _stream.Write(bytes);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                _failed = true;
            }
        }
    }

    public IReadOnlyList<MemoryRunRecord> Read() => File.Exists(Path) ? MemoryRunRecord.Read(ReadLines()) : [];

    public void Dispose()
    {
        lock (_lock)
        {
            _stream?.Dispose();
        }
    }

    private FileStream Open()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        return new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, bufferSize: 0);
    }

    private IEnumerable<string> ReadLines()
    {
        using var reader = new StreamReader(new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}
