// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// Carries a refusal from the depth of a run to the installer, which turns it into a result. The details
// are lines that name entries of the packages.
internal sealed class ClientInstallRefusedException(ClientInstallRefusal refusal, IReadOnlyList<string>? details = null)
    : Exception(ClientInstallTexts.Describe(refusal))
{
    internal ClientInstallRefusal Refusal { get; } = refusal;

    internal IReadOnlyList<string> Details { get; } = details ?? [];
}
