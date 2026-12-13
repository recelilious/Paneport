// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Interop;

namespace Paneport.IOS;

// The router's sink over pp_input_submit (docs/design/input.md section 1). It runs inside UIKit and
// GameController callbacks, so it never throws: a failed batch is dropped and logged once for each
// kind of failure. Only the status or the exception's type is logged, never a message. The events go
// through one buffer that the sink reuses, and the call through one delegate that it makes once, so
// that a batch allocates nothing. Main thread. Not yet verified on device.
internal sealed class HostInputSink : IInputSink
{
    // The most that pp_input_submit takes; the router never sends more, and a longer batch is cut.
    private const int MaxBatch = 256;

    // The input group is in interface 1.16 (paneport/input.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 16);

    private readonly HostInputEvent[] _buffer = new HostInputEvent[MaxBatch];
    private readonly HashSet<string> _reported = [];
    private readonly Action _submit;
    private readonly ILog _log;
    private int _count;

    public HostInputSink(ILog log)
    {
        _log = log;
        _submit = SubmitBuffer;
    }

    public void Submit(ReadOnlySpan<InputEvent> events)
    {
        for (var start = 0; start < events.Length; start += MaxBatch)
        {
            var count = Math.Min(MaxBatch, events.Length - start);
            for (var index = 0; index < count; index++)
            {
                _buffer[index] = ToHost(in events[start + index]);
            }

            _count = count;
            try
            {
                HostExports.Call(s_addedIn, _submit);
            }
            catch (NativeHostException exception)
            {
                Report(exception.Status ?? nameof(NativeHostException));
            }
            catch (HostException exception)
            {
                Report(exception.Status.ToString());
            }
            catch (Exception exception)
            {
                Report(exception.GetType().Name);
            }
        }
    }

    private static HostInputEvent ToHost(in InputEvent value) => new(
        (HostInputKind)value.Kind,
        0,
        value.Id,
        value.Code,
        value.State,
        value.X,
        value.Y,
        value.RightX,
        value.RightY,
        value.LeftTrigger,
        value.RightTrigger);

    private void SubmitBuffer() => HostInput.Submit(_buffer.AsSpan(0, _count));

    private void Report(string failure)
    {
        if (_reported.Add(failure))
        {
            _log.Write(LogLevel.Warning, nameof(HostInputSink), $"Submitting input failed ({failure}); later failures of this kind are not logged.");
        }
    }
}
