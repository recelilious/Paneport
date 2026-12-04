// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The state of a process, as <c>pp_process_get_state</c> reports it.</summary>
/// <param name="State">The process's state.</param>
/// <param name="ExitCode">The exit code once <paramref name="State"/> is <see cref="HostProcessState.Exited"/>, else 0.</param>
public readonly record struct HostProcessStatus(HostProcessState State, uint ExitCode);
