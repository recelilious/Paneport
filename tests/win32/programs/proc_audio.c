// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_audio.exe, the program of the case kill_audio (S8.1.7, docs/design/pseudo-processes.md
// sections 7.5 and 11): it ends processes that play an event-driven stream through WASAPI, while
// the parent plays a stream of its own, which must go on.
//
//   proc_audio.exe kill [harness]
//
// The parent plays from its first line to its last, on a thread of its own, so that a call that
// hangs fails a check of the main thread instead of hanging the run. Three children play beside
// it. Once all of them do, a span of two seconds begins in the parent's stream, and the main
// thread terminates one child after another while the span is written: after a quarter, a half and
// three quarters of it. After each end it checks the child's exit code, that the events of the
// parent's stream go on coming and the position of its clock goes on moving, and that the children
// that are left go on getting their events. At the end none of the calls of the parent's stream may
// have failed, and they must have stayed quick.
//
// "harness" is for the case: the span is then a tone of 440 Hz, and the harness, which hears what
// the host plays, finds it two seconds long and without a gap. That says more than the events and
// the position, which a stream can have while its samples are lost. Without "harness", for a run
// by hand, every sample is zero and nothing is heard. The lines are the same.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

// The GUIDs of the headers that follow are defined in this file.
#include <initguid.h>

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <mmreg.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_audio"

// The exit code of a child that was terminated.
#define KILL_CODE 77U

#define CHILDREN 3U

// The buffer that a stream asks for, in units of 100 ns: 100 ms.
#define BUFFER_DURATION 1000000

// The events that a child's stream has had before the child says that it plays, those that the
// parent's stream and the children's must have after each end, and how far the clock of the
// parent's stream must have moved by then, in milliseconds.
#define EVENTS_TO_PLAY 10
#define EVENTS_AFTER_END 20
#define CHILD_EVENTS_AFTER_END 10
#define MILLISECONDS_AFTER_END 100

// The length of the span, and how much longer the stream plays after it, in milliseconds.
#define SPAN_SECONDS 2U
#define TAIL_MILLISECONDS 100

// The tone of the span. Its loudness is far above the smallest sample that the harness counts as
// sound.
#define TONE_HZ 440.0
#define TONE_AMPLITUDE 0.25
#define TWO_PI 6.283185307179586

// What a child writes to its page: how many events its stream has had.
struct report {
    volatile LONG events;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- a stream ----

// An event-driven stream of the default render endpoint, in its mix format.
struct stream {
    struct pp_calls *calls;
    IAudioClient *client;
    IAudioRenderClient *renderer;
    IAudioClock *clock;
    WAVEFORMATEX *format;
    HANDLE event;
    // The size of the buffer, the frames written so far, and how many units of the clock a second
    // has.
    UINT32 frames;
    UINT64 written;
    UINT64 clock_rate;
};

static bool activate_client(struct stream *stream) {
    IMMDeviceEnumerator *enumerator = NULL;
    IMMDevice *device = NULL;
    const bool activated =
        (PP_CALL(stream->calls, "CoCreateInstance",
                 CoCreateInstance(&CLSID_MMDeviceEnumerator, NULL, CLSCTX_ALL,
                                  &IID_IMMDeviceEnumerator, (void **)&enumerator)) &&
         PP_CALL(
             stream->calls, "IMMDeviceEnumerator::GetDefaultAudioEndpoint",
             IMMDeviceEnumerator_GetDefaultAudioEndpoint(enumerator, eRender, eConsole, &device)) &&
         PP_CALL(stream->calls, "IMMDevice::Activate",
                 IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL,
                                    (void **)&stream->client))) != 0;
    if (device != NULL) {
        (void)IMMDevice_Release(device);
    }
    if (enumerator != NULL) {
        (void)IMMDeviceEnumerator_Release(enumerator);
    }
    return activated;
}

static bool initialize_client(struct stream *stream) {
    if (!PP_CALL(stream->calls, "IAudioClient::GetMixFormat",
                 IAudioClient_GetMixFormat(stream->client, &stream->format)) ||
        !PP_CALL(stream->calls, "IAudioClient::Initialize",
                 IAudioClient_Initialize(stream->client, AUDCLNT_SHAREMODE_SHARED,
                                         AUDCLNT_STREAMFLAGS_EVENTCALLBACK, BUFFER_DURATION, 0,
                                         stream->format, NULL))) {
        return false;
    }
    pp_calls_begin(stream->calls);
    stream->event = CreateEventW(NULL, FALSE, FALSE, NULL);
    const HRESULT result = stream->event != NULL ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    return (pp_calls_note(stream->calls, "CreateEventW", result) &&
            PP_CALL(stream->calls, "IAudioClient::SetEventHandle",
                    IAudioClient_SetEventHandle(stream->client, stream->event)) &&
            PP_CALL(stream->calls, "IAudioClient::GetBufferSize",
                    IAudioClient_GetBufferSize(stream->client, &stream->frames))) != 0;
}

static bool get_services(struct stream *stream) {
    return (PP_CALL(stream->calls, "IAudioClient::GetService of IAudioRenderClient",
                    IAudioClient_GetService(stream->client, &IID_IAudioRenderClient,
                                            (void **)&stream->renderer)) &&
            PP_CALL(stream->calls, "IAudioClient::GetService of IAudioClock",
                    IAudioClient_GetService(stream->client, &IID_IAudioClock,
                                            (void **)&stream->clock)) &&
            PP_CALL(stream->calls, "IAudioClock::GetFrequency",
                    IAudioClock_GetFrequency(stream->clock, &stream->clock_rate))) != 0;
}

// Opens a stream that has not started yet. COM has been set up on the calling thread. What a
// failure leaves is for stream_close.
static bool stream_open(struct stream *stream, struct pp_calls *calls) {
    memset(stream, 0, sizeof *stream);
    stream->calls = calls;
    return (activate_client(stream) && initialize_client(stream) && get_services(stream)) != 0;
}

static void stream_close(struct stream *stream) {
    pp_calls_begin(stream->calls);
    if (stream->clock != NULL) {
        (void)IAudioClock_Release(stream->clock);
    }
    if (stream->renderer != NULL) {
        (void)IAudioRenderClient_Release(stream->renderer);
    }
    if (stream->client != NULL) {
        (void)IAudioClient_Release(stream->client);
    }
    CoTaskMemFree(stream->format);
    if (stream->event != NULL) {
        (void)CloseHandle(stream->event);
    }
    (void)pp_calls_note(stream->calls, "the release of a stream", S_OK);
}

// Waits for the stream's next event, which counts as a call: one that is late makes it slow, and
// one that does not come within the bound of a counter makes it fail.
static bool stream_wait(const struct stream *stream) {
    pp_calls_begin(stream->calls);
    const DWORD waited = WaitForSingleObject(stream->event, PP_CHILD_COUNT_BOUND_MS);
    const DWORD error = waited == WAIT_FAILED ? GetLastError() : ERROR_TIMEOUT;
    return pp_calls_note(stream->calls, "the wait for an event of the stream",
                         waited == WAIT_OBJECT_0 ? S_OK : HRESULT_FROM_WIN32(error));
}

// Gets the free part of the stream's buffer, filled with zeroes, which are silence in a mix
// format. The part may have no frame, and the buffer is NULL then.
static bool stream_get_room(const struct stream *stream, BYTE **buffer, UINT32 *count) {
    UINT32 padding = 0U;
    *buffer = NULL;
    *count = 0U;
    if (!PP_CALL(stream->calls, "IAudioClient::GetCurrentPadding",
                 IAudioClient_GetCurrentPadding(stream->client, &padding))) {
        return false;
    }
    if (padding >= stream->frames) {
        return true;
    }
    *count = stream->frames - padding;
    if (!PP_CALL(stream->calls, "IAudioRenderClient::GetBuffer",
                 IAudioRenderClient_GetBuffer(stream->renderer, *count, buffer))) {
        return false;
    }
    memset(*buffer, 0, (size_t)*count * stream->format->nBlockAlign);
    return true;
}

// Hands the frames that stream_get_room gave back to the stream, which plays them.
static bool stream_give(struct stream *stream, UINT32 count) {
    if (count == 0U) {
        return true;
    }
    stream->written += count;
    return PP_CALL(stream->calls, "IAudioRenderClient::ReleaseBuffer",
                   IAudioRenderClient_ReleaseBuffer(stream->renderer, count, 0U));
}

static bool stream_give_silence(struct stream *stream) {
    BYTE *buffer = NULL;
    UINT32 count = 0U;
    return (stream_get_room(stream, &buffer, &count) && stream_give(stream, count)) != 0;
}

// ---- the tone ----

enum sample_kind { SAMPLE_OTHER, SAMPLE_FLOAT32, SAMPLE_INT16 };

// What a sample of the mix format is. The first field of an extended format's GUID is the tag that
// a plain format has.
static enum sample_kind kind_of(const WAVEFORMATEX *format) {
    DWORD tag = format->wFormatTag;
    if (tag == WAVE_FORMAT_EXTENSIBLE) {
        const WAVEFORMATEXTENSIBLE *extended = (const WAVEFORMATEXTENSIBLE *)(const void *)format;
        tag = extended->SubFormat.Data1;
    }
    if (tag == WAVE_FORMAT_IEEE_FLOAT && format->wBitsPerSample == 32U) {
        return SAMPLE_FLOAT32;
    }
    if (tag == WAVE_FORMAT_PCM && format->wBitsPerSample == 16U) {
        return SAMPLE_INT16;
    }
    return SAMPLE_OTHER;
}

// Writes the tone's frame of this number into all channels of the frame at samples.
static void write_tone_frame(BYTE *samples, const WAVEFORMATEX *format, uint32_t number) {
    const double angle = TWO_PI * TONE_HZ * (double)number / (double)format->nSamplesPerSec;
    const double value = TONE_AMPLITUDE * sin(angle);
    const bool floating = kind_of(format) == SAMPLE_FLOAT32;
    for (WORD channel = 0U; channel < format->nChannels; channel++) {
        if (floating) {
            ((float *)(void *)samples)[channel] = (float)value;
        } else {
            ((int16_t *)(void *)samples)[channel] = (int16_t)(value * 32767.0);
        }
    }
}

// ---- the parent's stream ----

// The thread that plays for the parent. The main thread owns it, and leaves it to the process's
// end when the thread does not end.
struct player {
    HANDLE thread;
    // Whether the span is a tone.
    bool tone;
    // The main thread sets these: begin the span, and end.
    volatile LONG begin;
    volatile LONG stop;
    // The thread raises these: the events that it got, the position of the stream's clock in
    // milliseconds, how many permille of the span are written, and, once all are, the position at
    // which the span will have been played.
    volatile LONG events;
    volatile LONG position_ms;
    volatile LONG span_permille;
    volatile LONG span_end_ms;
    // The thread's, for the main thread to read once the thread has ended.
    struct pp_calls calls;
};

// Counts the frames that the part of the buffer adds to the span, and writes the tone into them.
// The first frame of a new span is the first of the part.
static void fill_span(struct player *player, const struct stream *stream, BYTE *buffer,
                      UINT32 count, uint32_t *span_frames) {
    const WAVEFORMATEX *format = stream->format;
    const uint32_t total = format->nSamplesPerSec * SPAN_SECONDS;
    if (player->begin == 0 || *span_frames >= total) {
        return;
    }
    for (UINT32 frame = 0U; frame < count && *span_frames < total; frame++) {
        if (player->tone) {
            write_tone_frame(buffer + ((size_t)frame * format->nBlockAlign), format, *span_frames);
        }
        (*span_frames)++;
        if (*span_frames == total) {
            const UINT64 end = stream->written + frame + 1U;
            (void)InterlockedExchange(&player->span_end_ms,
                                      (LONG)(end * 1000U / format->nSamplesPerSec));
        }
    }
    (void)InterlockedExchange(&player->span_permille, (LONG)((UINT64)*span_frames * 1000U / total));
}

static bool play_next(struct player *player, struct stream *stream, uint32_t *span_frames) {
    BYTE *buffer = NULL;
    UINT32 count = 0U;
    UINT64 position = 0U;
    if (!stream_wait(stream) || !stream_get_room(stream, &buffer, &count)) {
        return false;
    }
    (void)InterlockedIncrement(&player->events);
    fill_span(player, stream, buffer, count, span_frames);
    if (!stream_give(stream, count) ||
        !PP_CALL(stream->calls, "IAudioClock::GetPosition",
                 IAudioClock_GetPosition(stream->clock, &position, NULL))) {
        return false;
    }
    (void)InterlockedExchange(&player->position_ms, (LONG)(position * 1000U / stream->clock_rate));
    return true;
}

static void play_stream(struct player *player) {
    struct stream stream;
    uint32_t span_frames = 0U;
    bool good = stream_open(&stream, &player->calls);
    if (good && player->tone) {
        good = PP_CALL(&player->calls, "the search for the mix format's samples",
                       kind_of(stream.format) != SAMPLE_OTHER ? S_OK : E_FAIL);
    }
    // The buffer is full before the stream starts, so that it starts without a gap.
    if (good && stream_give_silence(&stream) &&
        PP_CALL(&player->calls, "IAudioClient::Start", IAudioClient_Start(stream.client))) {
        while (player->stop == 0 && play_next(player, &stream, &span_frames)) {
            // The work is in the condition.
        }
        (void)PP_CALL(&player->calls, "IAudioClient::Stop", IAudioClient_Stop(stream.client));
    }
    stream_close(&stream);
}

static DWORD WINAPI play_until_stopped(LPVOID parameter) {
    struct player *player = parameter;
    if (PP_CALL(&player->calls, "CoInitializeEx", CoInitializeEx(NULL, COINIT_MULTITHREADED))) {
        play_stream(player);
        CoUninitialize();
    }
    return 0U;
}

static struct player *player_start(struct pp_test_run *run, bool tone) {
    struct player *player = HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(struct player));
    if (player == NULL) {
        (void)pp_test_check(run, false, "there is memory for the parent's playing thread");
        return NULL;
    }
    player->tone = tone;
    player->thread = CreateThread(NULL, 0U, play_until_stopped, player, 0U, NULL);
    if (!pp_test_check(run, player->thread != NULL, "the parent's playing thread starts")) {
        (void)HeapFree(GetProcessHeap(), 0U, player);
        return NULL;
    }
    return player;
}

// Ends the thread and checks its calls. Returns whether all of them were as they should.
static bool player_stop(struct pp_test_run *run, struct player *player) {
    (void)InterlockedExchange(&player->stop, 1);
    const DWORD waited = WaitForSingleObject(player->thread, PP_CHILD_END_BOUND_MS);
    if (!pp_test_check(run, waited == WAIT_OBJECT_0, "the parent's playing thread ends")) {
        return false;
    }
    const bool good = pp_calls_check(run, &player->calls);
    (void)CloseHandle(player->thread);
    (void)HeapFree(GetProcessHeap(), 0U, player);
    return good;
}

// ---- a child ----

// Plays silence until it is ended, and counts the events of its stream.
static int child_play(const struct pp_child_self *self) {
    struct report *report = self->page;
    struct pp_calls calls = {0};
    struct stream stream;
    if (!PP_CALL(&calls, "CoInitializeEx", CoInitializeEx(NULL, COINIT_MULTITHREADED)) ||
        !stream_open(&stream, &calls) || !stream_give_silence(&stream) ||
        !PP_CALL(&calls, "IAudioClient::Start", IAudioClient_Start(stream.client))) {
        return pp_child_self_fail(self, &calls);
    }
    while (!pp_child_self_over(self)) {
        if (!stream_wait(&stream) || !stream_give_silence(&stream)) {
            return pp_child_self_fail(self, &calls);
        }
        if (InterlockedIncrement(&report->events) == EVENTS_TO_PLAY && !pp_child_self_ready(self)) {
            return PP_CHILD_EXIT_SETUP;
        }
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// ---- the parent ----

struct parent {
    struct pp_test_run *run;
    struct player *player;
    // The children from the first that still plays on.
    struct pp_child children[CHILDREN];
    unsigned first;
};

// Waits until a counter of the parent's playing thread has reached the value.
static bool player_reaches(const struct parent *parent, const volatile LONG *counter, LONG value,
                           const char *what) {
    return pp_test_check(parent->run, pp_wait_for_count(parent->player->thread, counter, value),
                         what);
}

static bool start_children(struct parent *parent) {
    for (unsigned index = 0U; index < CHILDREN; index++) {
        if (!pp_child_start(parent->run, &parent->children[index], "play-child", index + 1U,
                            NULL)) {
            return false;
        }
    }
    for (unsigned index = 0U; index < CHILDREN; index++) {
        if (!pp_child_wait_ready(parent->run, &parent->children[index])) {
            return false;
        }
    }
    return true;
}

// Checks that the streams that are left go on from now on.
static bool audio_goes_on(const struct parent *parent) {
    const struct player *player = parent->player;
    const LONG events = player->events + EVENTS_AFTER_END;
    const LONG position = player->position_ms + MILLISECONDS_AFTER_END;
    LONG child_events[CHILDREN] = {0};
    for (unsigned index = parent->first; index < CHILDREN; index++) {
        const struct report *report = parent->children[index].page;
        child_events[index] = report->events + CHILD_EVENTS_AFTER_END;
    }
    if (!player_reaches(parent, &player->events, events,
                        "the events of the parent's stream go on") ||
        !player_reaches(parent, &player->position_ms, position,
                        "the position of the parent's stream goes on")) {
        return false;
    }
    for (unsigned index = parent->first; index < CHILDREN; index++) {
        const struct pp_child *child = &parent->children[index];
        const struct report *report = child->page;
        if (!pp_test_check(parent->run,
                           pp_wait_for_count(child->process, &report->events, child_events[index]),
                           "the events of the children that are left go on")) {
            return false;
        }
    }
    return true;
}

// Terminates one child after another in the span of the parent's stream.
static bool kill_children(struct parent *parent) {
    struct pp_test_run *run = parent->run;
    struct player *player = parent->player;
    (void)InterlockedExchange(&player->begin, 1);
    while (parent->first < CHILDREN) {
        const unsigned number = parent->first + 1U;
        const LONG permille = (LONG)(number * 1000U / (CHILDREN + 1U));
        if (!player_reaches(parent, &player->span_permille, permille,
                            "the parent's stream takes the span") ||
            !pp_child_kill(run, &parent->children[parent->first], KILL_CODE)) {
            return false;
        }
        parent->first++;
        if (!audio_goes_on(parent)) {
            return false;
        }
        pp_test_line(run, PROGRAM ": child %u was terminated, and the other streams went on",
                     number);
    }
    // The span has been played once the clock is past its end.
    return (player_reaches(parent, &player->span_permille, 1000,
                           "the parent's stream takes the whole span") &&
            player_reaches(parent, &player->position_ms, player->span_end_ms + TAIL_MILLISECONDS,
                           "the parent's stream plays the whole span")) != 0;
}

static void run_kill(struct pp_test_run *run, bool harness) {
    struct parent parent;
    memset(&parent, 0, sizeof parent);
    parent.run = run;
    parent.player = player_start(run, harness);
    if (parent.player == NULL) {
        return;
    }
    bool good =
        (player_reaches(&parent, &parent.player->events, EVENTS_TO_PLAY, "the parent plays") &&
         start_children(&parent)) != 0;
    if (good) {
        pp_test_line(run, PROGRAM ": the parent and three children play");
        good = kill_children(&parent);
    }
    for (unsigned index = 0U; index < CHILDREN; index++) {
        pp_child_release(&parent.children[index]);
    }
    if (player_stop(run, parent.player) && good) {
        pp_test_line(run, PROGRAM ": the parent played to its end, and its calls stayed quick");
    }
}

// ---- main ----

int main(int argc, char **argv) {
    if (argc >= 2 && strcmp(argv[1], "play-child") == 0) {
        struct pp_child_self self;
        if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
            return PP_CHILD_EXIT_SETUP;
        }
        return child_play(&self);
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    const bool harness = (argc == 3 && strcmp(argv[2], "harness") == 0) != 0;
    if (pp_test_check(&run, ((argc == 2 || harness) && strcmp(argv[1], "kill") == 0) != 0,
                      "the arguments are kill, and maybe harness")) {
        run_kill(&run, harness);
    }
    return pp_test_finish(&run, 0);
}
