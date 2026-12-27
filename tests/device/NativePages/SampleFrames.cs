// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest.NativePages;

// A game of the samples draws nothing.
internal sealed class SampleFrames : IFrameSource
{
    public FrameRead Read(ulong from, ulong[] timesNs) => default;

    public FrameLimit ReadLimit() => default;

    public void SetHeatCaps(HeatCaps caps)
    {
    }
}
