// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the audio cases read from the capture file of the audio driver's capture back end, and
// what they check of it (docs/design/audio.md sections 2 and 8). The file is a sequence of
// records, one for each pull of a stream's samples: a header of 32 bytes in the machine's byte
// order (the magic, the stream's number, the rate, the channels, the bits of a sample, whether
// the samples are floating point, the frames and the time of the pull in nanoseconds), then the
// frames. Every function here runs on one thread.

#ifndef PP_HARNESS_AUDIO_CAPTURE_H
#define PP_HARNESS_AUDIO_CAPTURE_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// The variable of the child's environment that names the capture file to the driver, and the
// file's name in the case's log folder.
#define PP_AUDIO_CAPTURE_VARIABLE "PANEPORT_AUDIO_CAPTURE"
#define PP_AUDIO_CAPTURE_FILE "capture.pcm"
// The folder that holds the capture file of the "late" case, which is not there at the start, and
// of the "never" case, where it is never made.
#define PP_AUDIO_LATE_FOLDER "late"
// How long the "left" case watches whether the pulls go on, in milliseconds.
#define PP_AUDIO_LEFT_WAIT_MS 300U

#define PP_AUDIO_RECORD_MAGIC 0x43415050U
#define PP_AUDIO_RECORD_SIZE 32U
// The most that a capture file may hold: more than two minutes of 48 kHz stereo floats.
#define PP_AUDIO_CAPTURE_LIMIT ((size_t)64U * 1024U * 1024U)

// The tone of tone.exe without arguments and of smoke.exe --tone-seconds 2, which the tone's
// checks expect.
#define PP_AUDIO_TONE_HZ 440U
#define PP_AUDIO_TONE_SECONDS 2U
// The frames of tone.exe --pattern in the mix format, a quarter of a second at 48 kHz, and the
// period and the scale of its values (tests/win32/programs/tone.c).
#define PP_AUDIO_PATTERN_FRAMES 12000U
#define PP_AUDIO_PATTERN_PERIOD 32749U
#define PP_AUDIO_PATTERN_SCALE 65536.0F
// How long audio is inactive in the interrupted case, and the least pause between two pulls that
// shows it, in milliseconds.
#define PP_AUDIO_INTERRUPTION_MS 1000U
#define PP_AUDIO_LEAST_PAUSE_MS 900U
// The numbers of the streams that a capture may hold are below this: a test program and its
// children open a few.
#define PP_AUDIO_MAX_STREAMS 16U
// How long before the program's own stream the stream of a child that was ended must have stopped,
// in milliseconds. A device that nobody stopped goes on to within a period of the program's, and
// proc_audio.exe ends its last child half a second before its tone does.
#define PP_AUDIO_ENDED_MS 100U

// The silences that the description of a signal's gaps names, and the pulls whose intervals it
// gives with each.
#define PP_AUDIO_SILENCES 10U
#define PP_AUDIO_PULLS_BEFORE 4U

// One pull of the signal's stream.
typedef struct pp_audio_pull_t {
    // The frame of the signal where the pull's samples start, and how many there are.
    size_t frame;
    uint32_t frames;
    // The time since the pull before it, in milliseconds; 0 for the first.
    uint64_t interval_ms;
} pp_audio_pull_t;

// A stream of a capture that holds no sound, beside the one that does.
typedef struct pp_audio_silent_t {
    // Its number in the session, from 1.
    uint32_t stream;
    // How long before the last pull of the signal's stream its own last pull came, in
    // milliseconds, or 0 when it came at the same time or later.
    uint64_t ended_before_ms;
} pp_audio_silent_t;

// The samples of the one stream of a capture that holds any sound.
typedef struct pp_audio_signal_t {
    // Interleaved, from -1 to 1; frames * channels of them.
    float *samples;
    size_t frames;
    uint32_t channels;
    uint32_t rate;
    // The first and the last frame that is not silent.
    size_t first_sound;
    size_t last_sound;
    // The longest time between two pulls, from the first pull with sound to the last, in
    // milliseconds.
    uint64_t longest_pause_ms;
    pp_audio_pull_t *pulls;
    size_t pull_count;
    // The other streams of the capture, in the order of their numbers.
    pp_audio_silent_t silent[PP_AUDIO_MAX_STREAMS];
    size_t silent_count;
} pp_audio_signal_t;

// Reads the signal of a capture of length bytes. With partial, a last record that is cut off is
// left out, for a file that is still being written. Fails, with a message in error, when the data
// is not records, when no stream holds sound, when more than one does, or when out of memory.
bool pp_audio_signal_read(const void *data, size_t length, bool partial, pp_audio_signal_t *signal,
                          char *error, size_t error_size);

void pp_audio_signal_free(pp_audio_signal_t *signal);

// Whether the signal, from its first sample that is not zero to its last, is the pattern, value by
// value.
bool pp_audio_check_pattern(const pp_audio_signal_t *signal, char *error, size_t error_size);

// Whether the signal is the tone: from its first sound to its last within 50 ms of two seconds,
// its strongest frequency within 1 % of 440 Hz, and no silence in between longer than 50 ms.
// summary gets what was measured, also when the check fails.
bool pp_audio_check_tone(const pp_audio_signal_t *signal, char *summary, size_t summary_size,
                         char *error, size_t error_size);

// Writes where the sound has gaps: the silences of 5 ms or more between the first and the last
// sound, each as <length>@<start>(<intervals>) in milliseconds, the start from the first sound
// and the intervals those of the pulls up to the one in which the silence starts; their sum; and
// how many pulls came more than half their length late, and the places where the sound does not
// go on as the tone's sine would. A silence that the driver put in for
// want of samples is whole periods long. Intervals near 0 before it are pulls that came back to
// back and emptied the buffer; steady ones mean that the program's side wrote too late.
void pp_audio_describe_gaps(const pp_audio_signal_t *signal, char *text, size_t size);

// Whether the pulls paused for the interruption while the stream had sound.
bool pp_audio_check_pause(const pp_audio_signal_t *signal, char *error, size_t error_size);

// Whether the capture holds the streams of count children, which have no sound, and each of them
// stopped PP_AUDIO_ENDED_MS or more before the signal's own. A Windows program cannot see whether
// the device of a process that was ended goes on. summary gets what was measured, also when the
// check fails.
bool pp_audio_check_children(const pp_audio_signal_t *signal, unsigned count, char *summary,
                             size_t summary_size, char *error, size_t error_size);

#endif
