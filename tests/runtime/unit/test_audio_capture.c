// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The reader of the audio driver's capture file and the checks of the audio cases, on captures
// that the test writes itself.

#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "audio_capture.h"
#include "pp_check.h"

#define RATE 48000U
#define CHANNELS 2U
#define PERIOD 960U
#define PERIOD_NS 20000000U
#define TWO_SECONDS ((uint64_t)RATE * 2U)
#define CAPTURE_SIZE ((size_t)4U * 1024U * 1024U)
#define TWO_PI 6.283185307179586

// A capture being written: its bytes and the time of the next pull.
typedef struct capture_t {
    unsigned char *data;
    size_t length;
    uint64_t time;
} capture_t;

typedef enum content_t { SILENT, TONE, PATTERN } content_t;

static capture_t capture_new(void) {
    const capture_t capture = {malloc(CAPTURE_SIZE), 0U, 1000000000U};
    PP_CHECK(capture.data != NULL);
    return capture;
}

// Appends one record of PERIOD frames of the stream; *position is the content's next frame.
static void append(capture_t *capture, uint32_t stream, content_t content, double hz,
                   uint64_t *position, uint64_t end) {
    const uint32_t header[3] = {PP_AUDIO_RECORD_MAGIC, stream, RATE};
    const uint16_t format[2] = {CHANNELS, 32U};
    const uint32_t more[2] = {1U, PERIOD};
    PP_CHECK(capture->length + PP_AUDIO_RECORD_SIZE + ((size_t)PERIOD * CHANNELS * sizeof(float)) <=
             CAPTURE_SIZE);
    unsigned char *out = capture->data + capture->length;
    memcpy(out, header, sizeof header);
    memcpy(out + 12, format, sizeof format);
    memcpy(out + 16, more, sizeof more);
    memcpy(out + 24, &capture->time, sizeof capture->time);
    out += PP_AUDIO_RECORD_SIZE;
    for (uint32_t frame = 0U; frame < PERIOD; frame++) {
        bool plays = false;
        if (content != SILENT) {
            plays = *position < end;
        }
        for (uint32_t channel = 0U; channel < CHANNELS; channel++) {
            float value = 0.0F;
            if (plays && content == TONE) {
                value = (float)(0.25 * sin(TWO_PI * hz * (double)*position / (double)RATE));
            } else if (plays) {
                const uint64_t sample = (*position * CHANNELS) + channel;
                value = (float)(1U + (sample % PP_AUDIO_PATTERN_PERIOD)) / PP_AUDIO_PATTERN_SCALE;
            }
            memcpy(out, &value, sizeof value);
            out += sizeof value;
        }
        if (plays) {
            (*position)++;
        }
    }
    capture->length = (size_t)(out - capture->data);
    capture->time += PERIOD_NS;
}

static void append_silence(capture_t *capture, uint32_t stream, unsigned records) {
    uint64_t position = 0U;
    for (unsigned index = 0U; index < records; index++) {
        append(capture, stream, SILENT, 0.0, &position, 0U);
    }
}

// Appends the content up to frame end, from *position on.
static void append_until(capture_t *capture, content_t content, double hz, uint64_t *position,
                         uint64_t end) {
    while (*position < end) {
        append(capture, 1U, content, hz, position, end);
    }
}

static bool read_signal(const capture_t *capture, pp_audio_signal_t *signal, char *error,
                        size_t error_size) {
    return pp_audio_signal_read(capture->data, capture->length, false, signal, error, error_size);
}

static bool tone_passes(const capture_t *capture, char *error, size_t error_size) {
    pp_audio_signal_t signal;
    char summary[256] = "";
    PP_CHECK(read_signal(capture, &signal, error, error_size));
    const bool passed = pp_audio_check_tone(&signal, summary, sizeof summary, error, error_size);
    PP_CHECK(summary[0] != '\0');
    pp_audio_signal_free(&signal);
    return passed;
}

static capture_t tone_capture(double hz, uint64_t frames) {
    capture_t capture = capture_new();
    uint64_t position = 0U;
    append_silence(&capture, 1U, 5U);
    append_until(&capture, TONE, hz, &position, frames);
    append_silence(&capture, 1U, 5U);
    return capture;
}

static void pattern(void) {
    capture_t capture = capture_new();
    uint64_t position = 0U;
    char error[256] = "";
    pp_audio_signal_t signal;
    append_silence(&capture, 1U, 3U);
    append_until(&capture, PATTERN, 0.0, &position, PP_AUDIO_PATTERN_FRAMES);
    append_silence(&capture, 1U, 3U);
    PP_CHECK(read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(signal.rate == RATE && signal.channels == CHANNELS);
    PP_CHECK(pp_audio_check_pattern(&signal, error, sizeof error));
    // One value off is named.
    // The third record's first frame is the pattern's first.
    signal.samples[(((size_t)PERIOD * 3U) + 100U) * CHANNELS] += 0.0001F;
    PP_CHECK(!pp_audio_check_pattern(&signal, error, sizeof error));
    PP_CHECK(strstr(error, "frame 100") != NULL);
    pp_audio_signal_free(&signal);
    free(capture.data);

    // A pattern that is a frame short fails.
    capture = capture_new();
    position = 0U;
    append_until(&capture, PATTERN, 0.0, &position, PP_AUDIO_PATTERN_FRAMES - 1U);
    PP_CHECK(read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(!pp_audio_check_pattern(&signal, error, sizeof error));
    PP_CHECK(strstr(error, "frames of sound") != NULL);
    pp_audio_signal_free(&signal);
    free(capture.data);
}

static void tone(void) {
    char error[256] = "";
    capture_t capture = tone_capture(440.0, TWO_SECONDS);
    PP_CHECK(tone_passes(&capture, error, sizeof error));
    free(capture.data);

    // The frequency that a stream of 48 kHz played at 44.1 kHz would have.
    capture = tone_capture(478.9, TWO_SECONDS);
    PP_CHECK(!tone_passes(&capture, error, sizeof error));
    PP_CHECK(strstr(error, "frequency") != NULL);
    free(capture.data);

    capture = tone_capture(440.0, RATE);
    PP_CHECK(!tone_passes(&capture, error, sizeof error));
    PP_CHECK(strstr(error, "lasts") != NULL);
    free(capture.data);

    // A silence of 100 ms within two seconds of sound.
    capture = capture_new();
    uint64_t position = 0U;
    append_until(&capture, TONE, 440.0, &position, RATE);
    append_silence(&capture, 1U, 5U);
    position += (uint64_t)PERIOD * 5U;
    append_until(&capture, TONE, 440.0, &position, TWO_SECONDS);
    PP_CHECK(!tone_passes(&capture, error, sizeof error));
    PP_CHECK(strstr(error, "silence") != NULL);
    pp_audio_signal_t gapped;
    PP_CHECK(read_signal(&capture, &gapped, error, sizeof error));
    char gaps[256] = "";
    pp_audio_describe_gaps(&gapped, gaps, sizeof gaps);
    PP_CHECK(
        strstr(gaps, "silences: 100@999(20,20,20,20); 1 of them, 100 ms in all; 0 late pulls") !=
        NULL);
    pp_audio_signal_free(&gapped);
    free(capture.data);

    // Samples that never arrived leave no silence, only a break in the sine.
    capture = capture_new();
    uint64_t cut = 0U;
    append_until(&capture, TONE, 440.0, &cut, RATE);
    cut += 2928U;
    append_until(&capture, TONE, 440.0, &cut, TWO_SECONDS);
    pp_audio_signal_t short_one;
    PP_CHECK(read_signal(&capture, &short_one, error, sizeof error));
    char breaks[256] = "";
    pp_audio_describe_gaps(&short_one, breaks, sizeof breaks);
    PP_CHECK(strstr(breaks, "1 breaks in the tone, the first at 999 ms") != NULL);
    pp_audio_signal_free(&short_one);
    free(capture.data);
}

static void pauses(void) {
    char error[256] = "";
    pp_audio_signal_t signal;
    capture_t capture = capture_new();
    uint64_t position = 0U;
    // A pause before the first sound and one after the last do not count.
    append_silence(&capture, 1U, 1U);
    capture.time += 3000000000U;
    append_until(&capture, TONE, 440.0, &position, RATE);
    append_until(&capture, TONE, 440.0, &position, TWO_SECONDS);
    capture.time += 3000000000U;
    append_silence(&capture, 1U, 1U);
    PP_CHECK(read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(signal.longest_pause_ms == PERIOD_NS / 1000000U);
    PP_CHECK(!pp_audio_check_pause(&signal, error, sizeof error));
    pp_audio_signal_free(&signal);
    free(capture.data);

    capture = capture_new();
    position = 0U;
    append_until(&capture, TONE, 440.0, &position, RATE);
    capture.time += 1000000000U;
    append_until(&capture, TONE, 440.0, &position, TWO_SECONDS);
    PP_CHECK(read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(signal.longest_pause_ms >= 1000U);
    PP_CHECK(pp_audio_check_pause(&signal, error, sizeof error));
    // The pause is one late pull, which no silence goes with.
    // (The samples go on over it, so the sine has no break.)
    char gaps[256] = "";
    pp_audio_describe_gaps(&signal, gaps, sizeof gaps);
    PP_CHECK(strstr(gaps, "; 0 of them, 0 ms in all; 1 late pulls; 0 breaks in the tone") != NULL);
    pp_audio_signal_free(&signal);
    PP_CHECK(tone_passes(&capture, error, sizeof error));
    free(capture.data);
}

static void streams_and_bad_data(void) {
    char error[256] = "";
    pp_audio_signal_t signal;
    // A silent stream beside the one with sound is left out.
    capture_t capture = capture_new();
    uint64_t position = 0U;
    append_silence(&capture, 2U, 2U);
    append_until(&capture, TONE, 440.0, &position, PERIOD);
    append_silence(&capture, 2U, 2U);
    PP_CHECK(read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(signal.frames == PERIOD);
    pp_audio_signal_free(&signal);

    // A record that is cut off fails, unless the file is still being written.
    PP_CHECK(!pp_audio_signal_read(capture.data, capture.length - 1U, false, &signal, error,
                                   sizeof error));
    PP_CHECK(strstr(error, "no record") != NULL);
    PP_CHECK(pp_audio_signal_read(capture.data, capture.length - 1U, true, &signal, error,
                                  sizeof error));
    pp_audio_signal_free(&signal);

    // Two streams with sound.
    position = 0U;
    append(&capture, 2U, TONE, 440.0, &position, PERIOD);
    PP_CHECK(!read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(strstr(error, "both hold sound") != NULL);
    free(capture.data);

    capture = capture_new();
    append_silence(&capture, 1U, 2U);
    PP_CHECK(!read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(strstr(error, "holds sound") != NULL);
    capture.data[0] = 0U;
    PP_CHECK(!read_signal(&capture, &signal, error, sizeof error));
    PP_CHECK(strstr(error, "no record") != NULL);
    free(capture.data);
}

// A capture whose tone goes on for this many pulls, of 20 ms each, after the last pull of the
// silent stream 2.
static capture_t ended_capture(unsigned pulls) {
    capture_t capture = capture_new();
    uint64_t position = 0U;
    append_silence(&capture, 2U, 1U);
    append_until(&capture, TONE, 440.0, &position, (uint64_t)PERIOD * pulls);
    return capture;
}

static bool children_pass(const capture_t *capture, unsigned count, char *summary, char *error,
                          size_t size) {
    pp_audio_signal_t signal;
    PP_CHECK(read_signal(capture, &signal, error, size));
    const bool passed = pp_audio_check_children(&signal, count, summary, size, error, size);
    pp_audio_signal_free(&signal);
    return passed;
}

// kill_audio: the streams of children that were ended have stopped long before the program's own.
static void streams_of_children(void) {
    char error[256] = "";
    char summary[256] = "";
    capture_t capture = capture_new();
    uint64_t position = 0U;
    for (uint32_t child = 1U; child <= 3U; child++) {
        append_silence(&capture, child + 1U, 2U);
        append_until(&capture, TONE, 440.0, &position, (uint64_t)PERIOD * 10U * child);
    }
    PP_CHECK(children_pass(&capture, 3U, summary, error, sizeof error));
    PP_CHECK_TEXT(summary, "streams without sound: 3; stream 2 stopped 680 ms before the tone's; "
                           "stream 3 stopped 440 ms before the tone's; stream 4 stopped 200 ms "
                           "before the tone's");

    // The number of children must be right, or a stream that never was would pass unseen.
    PP_CHECK(!children_pass(&capture, 4U, summary, error, sizeof error));
    PP_CHECK(
        strstr(error, "holds 3 streams beside the program's, not one for each of 4 children") !=
        NULL);
    PP_CHECK(!children_pass(&capture, 2U, summary, error, sizeof error));
    PP_CHECK(strstr(error, "of 2 children") != NULL);

    // A device that goes on is pulled beside the program's own, or after it.
    append_silence(&capture, 3U, 1U);
    PP_CHECK(!children_pass(&capture, 3U, summary, error, sizeof error));
    PP_CHECK(strstr(error, "stream 3 of a child that was ended was still pulled 0 ms before") !=
             NULL);
    free(capture.data);

    capture = ended_capture(5U);
    PP_CHECK(children_pass(&capture, 1U, summary, error, sizeof error));
    free(capture.data);
    capture = ended_capture(4U);
    PP_CHECK(!children_pass(&capture, 1U, summary, error, sizeof error));
    PP_CHECK(strstr(error, "still pulled 80 ms before the last pull of the program's own") != NULL);
    free(capture.data);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"pattern", pattern},
        {"tone", tone},
        {"pauses", pauses},
        {"streams_and_bad_data", streams_and_bad_data},
        {"streams_of_children", streams_of_children},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
