// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The audio group of version 1.13 (<c>paneport/audio.h</c>, C-0005 section 2): the app pauses the
/// session's audio when iOS interrupts it and resumes it afterwards. The host tells the fork's audio
/// driver before the call returns.
/// </summary>
public static class HostAudio
{
    /// <summary>
    /// Pauses or resumes the audio of the session (<c>pp_audio_set_active</c>). Audio is active when
    /// the host starts, and a call with the value already in force changes nothing. Main thread only.
    /// </summary>
    /// <param name="active">True to resume, false to pause.</param>
    /// <exception cref="HostException">The host is not running, or the thread is not the main thread.</exception>
    public static void SetActive(bool active) =>
        HostCalls.Check(NativeMethods.AudioSetActive(active ? (byte)1 : (byte)0));
}
