// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Foundation;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Interop;
using Paneport.IOS;
using UIKit;

namespace Paneport.DeviceTest;

// The Vulkan probe page: runs the rows of the host's probe one after another and keeps them in a file. A
// row can end the app, so its name is on disk before it starts, and the next Run goes on behind it.
internal sealed class VulkanProbe
{
    public const string ReportFileName = "vulkan-probe.txt";

    // A file exception's message holds the container's path, so only this fixed sentence reaches the page.
    private const string NotWrittenSentence = "Stopped: the report file could not be written.";

    private readonly string _reportPath;
    private readonly string _shareFolder;
    private readonly string _libraries;
    private readonly string _commit;
    private readonly IDeviceInfo _device;
    private readonly PersonalDataRedactor _redactor;
    private readonly Func<string, Task> _share;
    private readonly Lock _gate = new();
    private int _running;
    private string? _current;
    private bool _left;
    private volatile bool _away;

    public VulkanProbe(
        string cachesFolder,
        string bundlePath,
        string commit,
        IDeviceInfo device,
        PersonalDataRedactor redactor,
        Func<string, Task> share)
    {
        _reportPath = Path.Combine(cachesFolder, ReportFileName);
        _shareFolder = Path.Combine(cachesFolder, "vulkan-probe-share");
        _libraries = Path.Combine(bundlePath, "Frameworks");
        _commit = commit;
        _device = device;
        _redactor = redactor;
        _share = share;
    }

    public DeveloperToolViewModel CreatePage(ILog log)
    {
        DeveloperToolViewModel? page = null;
        page = new DeveloperToolViewModel(
            "Vulkan probe",
            "Checks whether the KosmicKrisp driver runs on this phone, off screen; no JIT is needed. " +
            "Tap Run and keep the app in front until it ends, a few minutes. If the app closes, open this page and tap Run again. " +
            "A cool phone without Low Power Mode gives the right numbers.",
            [
                new DeveloperAction("Run", cancellationToken =>
                {
                    // Made here, on the UI thread, so that the progress comes back to it.
                    var progress = new Progress<string>(text => page!.ShowProgress(text));
                    return Task.Run(() => Run(progress, cancellationToken), cancellationToken);
                }),
                new DeveloperAction("Share the report", _ => ShareAsync()),
                new DeveloperAction("Show the saved report", _ => Task.FromResult(Saved())),
            ],
            log);
        return page;
    }

    private string Run(IProgress<string> progress, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            return "Not run: the probe is running.";
        }

        // The button was tapped, so the app is in front, whatever the run before last saw.
        _away = false;
        var shown = new StringBuilder();
        try
        {
            using var awake = ScreenAwake.Shared.Hold();
            using var background = UIApplication.Notifications.ObserveDidEnterBackground((_, _) => MarkLeft());
            using var terminate = UIApplication.Notifications.ObserveWillTerminate((_, _) => MarkLeft());
            using var active = UIApplication.Notifications.ObserveDidBecomeActive((_, _) => _away = false);
            var run = VulkanProbeReport.ParseLast(ReadReport());
            if (run is null || VulkanProbeReport.Next(run) is null || !VulkanProbeReport.IsFrom(run, _commit))
            {
                var header = VulkanProbeReport.Header(
                    DateTimeOffset.UtcNow,
                    _commit,
                    _device.SystemVersion,
                    _device.SystemBuild,
                    _device.ModelIdentifier);
                Append(header);
                run = new VulkanProbeRun(header, new Dictionary<string, string>(StringComparer.Ordinal), null);
            }

            var results = new Dictionary<string, string>(run.Results, StringComparer.Ordinal);
            if (run.Pending is { } pending && !results.ContainsKey(pending))
            {
                Append($"{pending} {VulkanProbeReport.Ended}");
                results[pending] = VulkanProbeReport.Ended;
            }

            shown.AppendLine(run.Header);
            foreach (var row in VulkanProbeReport.Rows)
            {
                if (results.TryGetValue(row.Id, out var earlier))
                {
                    shown.Append(row.Id).Append(' ').AppendLine(earlier);
                }
            }

            foreach (var row in VulkanProbeReport.Rows.Where(row => !results.ContainsKey(row.Id)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress.Report(_redactor.RedactReport($"{shown}Running {row.Id} ..."));
                var result = RunInFront(row, VulkanProbeReport.Flags(results), cancellationToken);
                results[row.Id] = result;
                shown.Append(row.Id).Append(' ').AppendLine(result);
            }

            var verdict = VulkanProbeReport.Verdict(run with { Results = results, Pending = null });
            foreach (var line in verdict)
            {
                Append(line);
                shown.AppendLine(line);
            }

            return _redactor.RedactReport(shown.ToString().TrimEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return _redactor.RedactReport(shown + NotWrittenSentence);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    // Runs the row until it ran from start to end with the app in front.
    private string RunInFront(VulkanProbeRow row, uint flags, CancellationToken cancellationToken)
    {
        while (true)
        {
            while (_away)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Thread.Sleep(200);
            }

            lock (_gate)
            {
                if (_away)
                {
                    continue;
                }

                // On disk before the row begins, so that an end of the app names it.
                Append($"{row.Id} {VulkanProbeReport.Start}");
                _current = row.Id;
                _left = false;
            }

            var (hot, lowPower) = Conditions();
            var result = RunRow(row, flags);
            var after = Conditions();
            result += VulkanProbeReport.Conditions(hot || after.Hot, lowPower || after.LowPower);
            lock (_gate)
            {
                _current = null;
                if (!_left)
                {
                    Append($"{row.Id} {result}");
                    return result;
                }
            }

            flags |= VulkanProbeReport.NewDevice;
        }
    }

    // On the main thread, while a row may run. The line is written here and not behind the row, because
    // the app can end in the background.
    private void MarkLeft()
    {
        lock (_gate)
        {
            _away = true;
            if (_current is not { } id || _left)
            {
                return;
            }

            _left = true;
            try
            {
                Append($"{id} {VulkanProbeReport.Left}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The row runs again all the same; the next line of the report will name the failure.
            }
        }
    }

    private static (bool Hot, bool LowPower) Conditions()
    {
        var process = NSProcessInfo.ProcessInfo;
        return (process.ThermalState >= NSProcessInfoThermalState.Serious, process.LowPowerModeEnabled);
    }

    private string RunRow(VulkanProbeRow row, uint flags)
    {
        var name = row.Fast ? "kosmickrisp_fast" : "kosmickrisp";
        var library = Path.Combine(_libraries, name + ".framework", name);
        try
        {
            return HostTestExports.RunVulkanProbe(library, _reportPath, row.Number, flags);
        }
        catch (HostException exception)
        {
            return $"FAIL the host refused the row with {exception.Status}.";
        }
    }

    private async Task<string> ShareAsync()
    {
        try
        {
            if (!File.Exists(_reportPath))
            {
                return "No saved report yet.";
            }

            // A redacted copy, never the file itself: the driver's messages can name the app's paths.
            Directory.CreateDirectory(_shareFolder);
            var copy = Path.Combine(_shareFolder, ReportFileName);
            File.WriteAllText(copy, _redactor.RedactReport(ReadReport()));
            await _share(copy);
            return "Shared.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The report could not be shared.";
        }
    }

    private string Saved()
    {
        try
        {
            return File.Exists(_reportPath) ? _redactor.RedactReport(ReadReport()).TrimEnd() : "No saved report yet.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The saved report could not be read.";
        }
    }

    private string ReadReport() => File.Exists(_reportPath) ? File.ReadAllText(_reportPath) : string.Empty;

    // A row that ended the app can leave a driver's message without its line feed.
    private void Append(string line)
    {
        using var stream = new FileStream(
            _reportPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
        var open = false;
        if (stream.Length > 0)
        {
            stream.Seek(-1, SeekOrigin.End);
            open = stream.ReadByte() != '\n';
        }

        stream.Seek(0, SeekOrigin.End);
        stream.Write(Encoding.UTF8.GetBytes((open ? "\n" : string.Empty) + line + "\n"));
        stream.Flush(true);
    }
}
