// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// Carries a refusal from the depth of a run to the installer, which turns it into a result. The details
// are lines that name entries of the packages. A failure of the file system is the inner exception.
internal sealed class ClientInstallRefusedException(
    ClientInstallRefusal refusal, IReadOnlyList<string>? details = null, Exception? failure = null)
    : Exception(ClientInstallTexts.Describe(refusal), failure)
{
    internal ClientInstallRefusal Refusal { get; } = refusal;

    internal IReadOnlyList<string> Details { get; } = details ?? [];
}
