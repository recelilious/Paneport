// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "audio_capture.h"

#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// A sample whose magnitude is at most this is silence. The tone's amplitude is 0.25.
#define SILENCE 0.001F
#define MAX_CHANNELS 8U
// The frequencies that the tone's check looks at, in Hz.
#define LOWEST_HZ 20U
#define HIGHEST_HZ 4000U
#define TWO_PI 6.283185307179586

// The header of a record, as the driver writes it.
typedef struct record_t {
    uint32_t magic;
    uint32_t output;
    uint32_t rate;
    uint16_t channels;
    uint16_t bits;
    uint32_t is_float;
    uint32_t frames;
    uint64_t time;
} record_t;

_Static_assert(sizeof(record_t) == PP_AUDIO_RECORD_SIZE, "the record's header has no padding");

// Reads the record at *position and moves it behind the record's frames. Returns 1, 0 at the end
// of the data, or -1 when what is there is no record.
static int next_record(const unsigned char *data, size_t length, size_t *position, record_t *record,
                       const unsigned char **frames) {
    const size_t left = length - *position;
    if (left == 0U) {
        return 0;
    }
    if (left < sizeof *record) {
        return -1;
    }
    memcpy(record, data + *position, sizeof *record);
    bool format = false;
    if (record->bits == 32U) {
        format = record->is_float != 0U;
    } else if (record->bits == 16U) {
        format = record->is_float == 0U;
    }
    if (record->magic != PP_AUDIO_RECORD_MAGIC || !format || record->output == 0U ||
        record->output >= PP_AUDIO_MAX_STREAMS || record->channels == 0U ||
        record->channels > MAX_CHANNELS || record->rate == 0U || record->frames > record->rate) {
        return -1;
    }
    const size_t size = (size_t)record->frames * record->channels * (record->bits / 8U);
    if (left - sizeof *record < size) {
        return -1;
    }
    *frames = data + *position + sizeof *record;
    *position += sizeof *record + size;
    return 1;
}

static float sample_at(const record_t *record, const unsigned char *frames, size_t index) {
    if (record->is_float != 0U) {
        float value = 0.0F;
        memcpy(&value, frames + (index * sizeof value), sizeof value);
        return value;
    }
    int16_t value = 0;
    memcpy(&value, frames + (index * sizeof value), sizeof value);
    return (float)value / 32768.0F;
}

static bool sounds(const record_t *record, const unsigned char *frames) {
    const size_t count = (size_t)record->frames * record->channels;
    for (size_t index = 0U; index < count; index++) {
        if (fabsf(sample_at(record, frames, index)) > SILENCE) {
            return true;
        }
    }
    return false;
}

// What the first pass finds out about a stream: its frames, its pulls and the time of the last one.
typedef struct capture_stream_t {
    size_t frames;
    size_t pulls;
    uint64_t last_pull;
} capture_stream_t;

// What the first pass finds out about the capture, and about the stream with sound.
typedef struct found_t {
    uint32_t output;
    uint32_t rate;
    uint32_t channels;
    // The bytes of the records that are whole.
    size_t length;
    // Every stream, by its number.
    capture_stream_t streams[PP_AUDIO_MAX_STREAMS];
} found_t;

static bool find_stream(const unsigned char *data, size_t length, bool partial, found_t *found,
                        char *error, size_t error_size) {
    size_t position = 0U;
    record_t record;
    const unsigned char *frames = NULL;
    int read = 0;
    memset(found, 0, sizeof *found);
    while ((read = next_record(data, length, &position, &record, &frames)) > 0) {
        capture_stream_t *stream = &found->streams[record.output];
        stream->frames += record.frames;
        stream->pulls++;
        stream->last_pull = record.time;
        if (!sounds(&record, frames)) {
            continue;
        }
        if (found->output == 0U) {
            found->output = record.output;
            found->rate = record.rate;
            found->channels = record.channels;
        } else if (found->output != record.output) {
            (void)snprintf(error, error_size, "the streams %u and %u both hold sound",
                           found->output, record.output);
            return false;
        }
    }
    if (read < 0 && !partial) {
        (void)snprintf(error, error_size, "the capture is no record at byte %zu of %zu", position,
                       length);
        return false;
    }
    if (found->output == 0U) {
        (void)snprintf(error, error_size, "no stream of the capture holds sound (%zu bytes)",
                       length);
        return false;
    }
    found->length = position;
    return true;
}

// Notes the streams beside the one with sound, and how long before that one each of them stopped.
static void note_silent_streams(const found_t *found, pp_audio_signal_t *signal) {
    const uint64_t last = found->streams[found->output].last_pull;
    for (uint32_t number = 1U; number < PP_AUDIO_MAX_STREAMS; number++) {
        const capture_stream_t *stream = &found->streams[number];
        if (number == found->output || stream->pulls == 0U) {
            continue;
        }
        const uint64_t before = last > stream->last_pull ? last - stream->last_pull : 0U;
        signal->silent[signal->silent_count] = (pp_audio_silent_t){
            .stream = number,
            .ended_before_ms = before / 1000000U,
        };
        signal->silent_count++;
    }
}

// Finds the first and the last frame that is not silent.
static void find_sound(pp_audio_signal_t *signal) {
    bool seen = false;
    for (size_t frame = 0U; frame < signal->frames; frame++) {
        for (uint32_t channel = 0U; channel < signal->channels; channel++) {
            if (fabsf(signal->samples[(frame * signal->channels) + channel]) > SILENCE) {
                if (!seen) {
                    signal->first_sound = frame;
                    seen = true;
                }
                signal->last_sound = frame;
            }
        }
    }
}

bool pp_audio_signal_read(const void *data, size_t length, bool partial, pp_audio_signal_t *signal,
                          char *error, size_t error_size) {
    found_t found;
    memset(signal, 0, sizeof *signal);
    if (!find_stream(data, length, partial, &found, error, error_size)) {
        return false;
    }
    const capture_stream_t *stream = &found.streams[found.output];
    signal->samples = calloc(stream->frames * found.channels, sizeof *signal->samples);
    signal->pulls = calloc(stream->pulls, sizeof *signal->pulls);
    if (signal->samples == NULL || signal->pulls == NULL) {
        (void)snprintf(error, error_size, "out of memory for the capture's samples");
        pp_audio_signal_free(signal);
        return false;
    }
    signal->channels = found.channels;
    signal->rate = found.rate;
    note_silent_streams(&found, signal);

    size_t position = 0U;
    record_t record;
    const unsigned char *frames = NULL;
    uint64_t previous = 0U;
    uint64_t pause = 0U;
    bool sounded = false;
    while (next_record(data, found.length, &position, &record, &frames) > 0) {
        if (record.output != found.output) {
            continue;
        }
        if (record.channels != found.channels || record.rate != found.rate) {
            (void)snprintf(error, error_size, "the stream's format changed within the capture");
            pp_audio_signal_free(signal);
            return false;
        }
        const size_t count = (size_t)record.frames * record.channels;
        float *out = signal->samples + (signal->frames * found.channels);
        for (size_t index = 0U; index < count; index++) {
            out[index] = sample_at(&record, frames, index);
        }
        signal->frames += record.frames;
        // A pause counts once a later pull has sound again.
        if (sounded && record.time > previous && record.time - previous > pause) {
            pause = record.time - previous;
        }
        uint64_t interval_ms = 0U;
        if (signal->pull_count != 0U && record.time > previous) {
            interval_ms = (record.time - previous + 500000U) / 1000000U;
        }
        signal->pulls[signal->pull_count] = (pp_audio_pull_t){
            .frame = signal->frames - record.frames,
            .frames = record.frames,
            .interval_ms = interval_ms,
        };
        signal->pull_count++;
        if (sounds(&record, frames)) {
            sounded = true;
            signal->longest_pause_ms = pause / 1000000U;
        }
        previous = record.time;
    }
    find_sound(signal);
    return true;
}

void pp_audio_signal_free(pp_audio_signal_t *signal) {
    free(signal->samples);
    free(signal->pulls);
    memset(signal, 0, sizeof *signal);
}

// Whether a frame holds a sample that is not zero.
static bool holds_value(const pp_audio_signal_t *signal, size_t frame) {
    for (uint32_t channel = 0U; channel < signal->channels; channel++) {
        if (signal->samples[(frame * signal->channels) + channel] != 0.0F) {
            return true;
        }
    }
    return false;
}

bool pp_audio_check_pattern(const pp_audio_signal_t *signal, char *error, size_t error_size) {
    // The first values of the pattern are quieter than what the tone's checks call silence, and
    // none of them is zero: its silence is exact zeros.
    size_t first = 0U;
    while (first < signal->frames && !holds_value(signal, first)) {
        first++;
    }
    size_t end = signal->frames;
    while (end > first && !holds_value(signal, end - 1U)) {
        end--;
    }
    const size_t frames = end - first;
    if (frames != PP_AUDIO_PATTERN_FRAMES) {
        (void)snprintf(error, error_size, "the capture holds %zu frames of sound, not %u", frames,
                       PP_AUDIO_PATTERN_FRAMES);
        return false;
    }
    const float *samples = signal->samples + (first * signal->channels);
    const size_t count = frames * signal->channels;
    for (size_t index = 0U; index < count; index++) {
        const float wanted =
            (float)(1U + (index % PP_AUDIO_PATTERN_PERIOD)) / PP_AUDIO_PATTERN_SCALE;
        // The values are exact as floats and nothing may change them.
        if (samples[index] != wanted) {
            (void)snprintf(error, error_size,
                           "sample %zu of the pattern, in frame %zu, is %.9g, not %.9g", index,
                           index / signal->channels, (double)samples[index], (double)wanted);
            return false;
        }
    }
    return true;
}

// The power of a frequency in the first channel of count frames, by the Goertzel algorithm.
static double power_at(const pp_audio_signal_t *signal, size_t first, size_t count, unsigned hz) {
    const double coefficient = 2.0 * cos(TWO_PI * (double)hz / (double)signal->rate);
    double one = 0.0;
    double two = 0.0;
    for (size_t frame = first; frame < first + count; frame++) {
        const double value =
            (double)signal->samples[frame * signal->channels] + (coefficient * one) - two;
        two = one;
        one = value;
    }
    return (one * one) + (two * two) - (coefficient * one * two);
}

// The strongest whole frequency in at most a second of the middle of the sound. The powers of
// parts of a tenth of a second are added, so that a shift of the phase between two parts does
// not move the peak.
static unsigned strongest_hz(const pp_audio_signal_t *signal) {
    const size_t sound = signal->last_sound - signal->first_sound + 1U;
    const size_t span = sound < signal->rate ? sound : signal->rate;
    const size_t start = signal->first_sound + ((sound - span) / 2U);
    const size_t part = signal->rate / 10U;
    unsigned strongest = 0U;
    double most = 0.0;
    for (unsigned hz = LOWEST_HZ; hz <= HIGHEST_HZ; hz++) {
        double power = 0.0;
        for (size_t offset = 0U; part != 0U && offset + part <= span; offset += part) {
            power += power_at(signal, start + offset, part, hz);
        }
        if (power > most) {
            most = power;
            strongest = hz;
        }
    }
    return strongest;
}

static bool is_silent(const pp_audio_signal_t *signal, size_t frame) {
    for (uint32_t channel = 0U; channel < signal->channels; channel++) {
        if (fabsf(signal->samples[(frame * signal->channels) + channel]) > SILENCE) {
            return false;
        }
    }
    return true;
}

// The longest run of silent frames between the first and the last sound.
static size_t longest_silence(const pp_audio_signal_t *signal) {
    size_t longest = 0U;
    size_t run = 0U;
    for (size_t frame = signal->first_sound; frame <= signal->last_sound; frame++) {
        if (is_silent(signal, frame)) {
            run++;
        } else {
            run = 0U;
        }
        if (run > longest) {
            longest = run;
        }
    }
    return longest;
}

// Appends to a text of size bytes, of which *used are written.
__attribute__((format(printf, 4, 5))) static void append(char *text, size_t size, size_t *used,
                                                         const char *format, ...) {
    if (*used >= size) {
        return;
    }
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(text + *used, size - *used, format, arguments);
    va_end(arguments);
    if (length > 0) {
        *used += (size_t)length;
    }
}

// The places from the first sound to the last where the first channel does not go on as the
// tone's sine would: samples are missing or doubled there, or silence begins or ends. Returns
// how many, and the frame of the first in *first.
static size_t tone_breaks(const pp_audio_signal_t *signal, size_t *first) {
    const double coefficient = 2.0 * cos(TWO_PI * (double)PP_AUDIO_TONE_HZ / (double)signal->rate);
    size_t breaks = 0U;
    size_t last = 0U;
    for (size_t frame = signal->first_sound + 2U; frame <= signal->last_sound; frame++) {
        const float *samples = signal->samples + (frame * signal->channels);
        const double one = (double)*(samples - signal->channels);
        const double two = (double)*(samples - (2U * (size_t)signal->channels));
        // A sine's sample follows from the two before it.
        if (fabs((double)*samples - (coefficient * one) + two) <= 0.002) {
            continue;
        }
        // Frames that follow each other are one place.
        if (breaks == 0U) {
            *first = frame;
            breaks = 1U;
        } else if (frame - last > 4U) {
            breaks++;
        }
        last = frame;
    }
    return breaks;
}

// Appends the intervals of the pulls up to the one that holds the frame.
static void append_intervals(const pp_audio_signal_t *signal, size_t frame, char *text, size_t size,
                             size_t *used) {
    size_t last = 0U;
    while (last + 1U < signal->pull_count && signal->pulls[last + 1U].frame <= frame) {
        last++;
    }
    const size_t first = last + 1U < PP_AUDIO_PULLS_BEFORE ? 0U : last + 1U - PP_AUDIO_PULLS_BEFORE;
    for (size_t index = first; index <= last; index++) {
        append(text, size, used, "%s%llu", index == first ? "(" : ",",
               (unsigned long long)signal->pulls[index].interval_ms);
    }
    append(text, size, used, ")");
}

// How many pulls from the first sound to the last came more than half their length late.
static size_t late_pulls(const pp_audio_signal_t *signal) {
    size_t late = 0U;
    for (size_t index = 0U; index < signal->pull_count; index++) {
        const pp_audio_pull_t *pull = &signal->pulls[index];
        const uint64_t length_ms = (uint64_t)pull->frames * 1000U / signal->rate;
        if (pull->frame >= signal->first_sound && pull->frame <= signal->last_sound &&
            pull->interval_ms > length_ms + (length_ms / 2U)) {
            late++;
        }
    }
    return late;
}

void pp_audio_describe_gaps(const pp_audio_signal_t *signal, char *text, size_t size) {
    size_t used = 0U;
    const size_t least = signal->rate / 200U;
    size_t run = 0U;
    size_t total = 0U;
    size_t silences = 0U;
    append(text, size, &used, "silences:");
    // The last sound's frame is not silent, so every run ends within the loop.
    for (size_t frame = signal->first_sound; frame <= signal->last_sound; frame++) {
        if (is_silent(signal, frame)) {
            run++;
            continue;
        }
        if (run >= least) {
            total += run;
            if (silences < PP_AUDIO_SILENCES) {
                append(text, size, &used, " %zu@%zu", run * 1000U / signal->rate,
                       (frame - run - signal->first_sound) * 1000U / signal->rate);
                append_intervals(signal, frame - run, text, size, &used);
            }
            silences++;
        }
        run = 0U;
    }
    append(text, size, &used, "; %zu of them, %zu ms in all; %zu late pulls", silences,
           total * 1000U / signal->rate, late_pulls(signal));
    size_t first = 0U;
    const size_t breaks = tone_breaks(signal, &first);
    append(text, size, &used, "; %zu breaks in the tone", breaks);
    if (breaks != 0U) {
        append(text, size, &used, ", the first at %zu ms",
               (first - signal->first_sound) * 1000U / signal->rate);
    }
}

bool pp_audio_check_tone(const pp_audio_signal_t *signal, char *summary, size_t summary_size,
                         char *error, size_t error_size) {
    const size_t frames = signal->last_sound - signal->first_sound + 1U;
    const uint64_t length_ms = (uint64_t)frames * 1000U / signal->rate;
    const uint64_t silence_ms = (uint64_t)longest_silence(signal) * 1000U / signal->rate;
    const unsigned hz = strongest_hz(signal);
    (void)snprintf(summary, summary_size,
                   "%llu ms of sound at %u Hz, %u channels; strongest %u Hz; longest silence "
                   "%llu ms; longest pause of the pulls %llu ms",
                   (unsigned long long)length_ms, signal->rate, signal->channels, hz,
                   (unsigned long long)silence_ms, (unsigned long long)signal->longest_pause_ms);
    const uint64_t wanted_ms = (uint64_t)PP_AUDIO_TONE_SECONDS * 1000U;
    if (length_ms + 50U < wanted_ms || length_ms > wanted_ms + 50U) {
        (void)snprintf(error, error_size, "the tone lasts %llu ms, not %llu",
                       (unsigned long long)length_ms, (unsigned long long)wanted_ms);
        return false;
    }
    // Within 1 % of 440 Hz.
    if (hz * 100U < PP_AUDIO_TONE_HZ * 99U || hz * 100U > PP_AUDIO_TONE_HZ * 101U) {
        (void)snprintf(error, error_size, "the strongest frequency is %u Hz, not %u", hz,
                       PP_AUDIO_TONE_HZ);
        return false;
    }
    if (silence_ms > 50U) {
        (void)snprintf(error, error_size, "the tone has a silence of %llu ms",
                       (unsigned long long)silence_ms);
        return false;
    }
    return true;
}

bool pp_audio_check_pause(const pp_audio_signal_t *signal, char *error, size_t error_size) {
    if (signal->longest_pause_ms < PP_AUDIO_LEAST_PAUSE_MS) {
        (void)snprintf(error, error_size,
                       "the pulls never paused during the tone: the longest pause was %llu ms",
                       (unsigned long long)signal->longest_pause_ms);
        return false;
    }
    return true;
}

bool pp_audio_check_children(const pp_audio_signal_t *signal, unsigned count, char *summary,
                             size_t summary_size, char *error, size_t error_size) {
    const pp_audio_silent_t *running = NULL;
    size_t used = 0U;
    append(summary, summary_size, &used, "streams without sound: %zu", signal->silent_count);
    for (size_t index = 0U; index < signal->silent_count; index++) {
        const pp_audio_silent_t *silent = &signal->silent[index];
        append(summary, summary_size, &used, "; stream %u stopped %llu ms before the tone's",
               silent->stream, (unsigned long long)silent->ended_before_ms);
        if (silent->ended_before_ms < PP_AUDIO_ENDED_MS && running == NULL) {
            running = silent;
        }
    }
    if (signal->silent_count != count) {
        (void)snprintf(error, error_size,
                       "the capture holds %zu streams beside the program's, not one for each of "
                       "%u children",
                       signal->silent_count, count);
        return false;
    }
    if (running != NULL) {
        (void)snprintf(error, error_size,
                       "stream %u of a child that was ended was still pulled %llu ms before the "
                       "last pull of the program's own",
                       running->stream, (unsigned long long)running->ended_before_ms);
        return false;
    }
    return true;
}
