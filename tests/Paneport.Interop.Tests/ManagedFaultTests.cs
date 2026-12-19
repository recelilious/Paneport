// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The signal gate's read through a null pointer (docs/design/signals.md section 9), on CoreCLR, the
// runtime of these tests and, since M10.2, of the app: at every offset that its documentation
// allows, the read faults and the runtime makes a NullReferenceException of it. That the read of
// the device's compiled code faults too, and that its exception reaches the catch, is for the
// device (the gate's criterion "Reads through a null pointer").
public sealed class ManagedFaultTests
{
    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    [InlineData(4092)]
    public void AReadThroughANullPointerThrowsANullReferenceException(int offset)
    {
        Assert.Throws<NullReferenceException>(() => { _ = ManagedFault.ReadThroughNull(offset); });
    }
}
