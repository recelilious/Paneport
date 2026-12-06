// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// What the Previous run page shows (tests/device/PreviousRunText.cs).
public sealed class PreviousRunTextTests
{
    [Fact]
    public void NothingFromThePreviousRunIsSaid()
    {
        using var folder = new TempFolder();

        var text = PreviousRunText.Build(folder.Path, folder.Path, new PersonalDataRedactor([]));

        Assert.StartsWith("No crash record.", text, StringComparison.Ordinal);
        Assert.Contains("No log of the previous run.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALogOfFewerLinesIsShownWhole()
    {
        using var folder = new TempFolder();
        folder.WriteLog(Enumerable.Range(1, 5).Select(number => $"line {number}"));

        var text = PreviousRunText.Build(folder.Path, folder.Path, new PersonalDataRedactor([]));

        Assert.Contains("The last 40 lines of the previous run's log:\nline 1\nline 2\nline 3\nline 4\nline 5", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongLogShowsItsLastFortyLines()
    {
        using var folder = new TempFolder();
        folder.WriteLog(Enumerable.Range(1, 100).Select(number => $"line {number}"));

        var text = PreviousRunText.Build(folder.Path, folder.Path, new PersonalDataRedactor([]));

        Assert.DoesNotContain("line 60\n", text, StringComparison.Ordinal);
        Assert.Contains("log:\nline 61\n", text, StringComparison.Ordinal);
        Assert.EndsWith("line 100", text.TrimEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRecordsMessageAndTheLogGoThroughTheRedactor()
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(
            Path.Combine(folder.Path, CrashRecordStore.FileName),
            CrashRecordBytes.Build(signal: 6, message: "failed to load ntdll.dll for Alice"));
        folder.WriteLog(["first line of Alice", "second line"]);

        var text = PreviousRunText.Build(folder.Path, folder.Path, new PersonalDataRedactor(["Alice"]));

        Assert.Contains("SIGABRT", text, StringComparison.Ordinal);
        Assert.Contains("Message: failed to load ntdll.dll for", text, StringComparison.Ordinal);
        Assert.Contains("second line", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Alice", text, StringComparison.Ordinal);
    }

    private sealed class TempFolder : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("paneport-previous-run-");

        public string Path => _directory.FullName;

        public void WriteLog(IEnumerable<string> lines) =>
            File.WriteAllLines(System.IO.Path.Combine(Path, FileLog.PreviousFileName), lines);

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
