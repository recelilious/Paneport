// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// Carries a refusal from the depth of a run to the installer, which turns it into a result.
internal sealed class ClientInstallRefusedException(ClientInstallRefusal refusal)
    : Exception(ClientInstallTexts.Describe(refusal))
{
    internal ClientInstallRefusal Refusal { get; } = refusal;
}
