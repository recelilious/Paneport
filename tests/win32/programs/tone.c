// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// tone.exe, the test program of the audio stack (S6.2.4, docs/design/audio.md): it lists the
// audio endpoints and the default render endpoint's mix format, then plays a 440 Hz sine tone
// for 2 seconds through WASAPI shared mode. The arguments:
//
//   --xaudio2     plays the tone through XAudio2 2.9 instead, which on Wine is FAudio over WASAPI
//   --pattern     plays, instead of the tone, a quarter of a second of a known sequence of samples
//                 in the mix format, all written before the stream starts, so that the harness can
//                 compare what the capture back end received with it, value by value
//   --seconds N   plays the tone for N seconds, from 1 to 60, for a check by ear, such as of an
//                 interruption
//   --leave       plays the tone through WASAPI and ends the process in the middle of it, without
//                 stopping or releasing anything, as most games end
//
// --pattern and --leave go with neither of the others, but --leave takes --seconds. The tone is the
// same in both ways of playing it, and the harness computes its length and its frequency from what
// the capture back end received.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#define COBJMACROS
#include <windows.h>

// The GUIDs of the headers that follow are defined in this file.
#include <initguid.h>

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <mmreg.h>
#include <xaudio2.h>

#include "test_output.h"

#define TONE_HZ 440.0
#define TONE_AMPLITUDE 0.25
#define TWO_PI 6.283185307179586
#define DEFAULT_SECONDS 2U
#define MAX_SECONDS 60U

// The pattern is this part of a second, and its stream's buffer holds all of it.
#define PATTERN_PARTS_PER_SECOND 4U
// The values of the pattern are k / PATTERN_SCALE with k from 1 to PATTERN_PERIOD, so none is 0
// and each is exact as a 32-bit float.
#define PATTERN_PERIOD 32749U
#define PATTERN_SCALE 65536.0F

// The buffer that the stream asks for, in units of 100 ns: 100 ms for the tone, and 1 s for the
// pattern.
#define TONE_BUFFER_DURATION 1000000
#define PATTERN_BUFFER_DURATION 10000000

// How long a play may take beyond its own length, which covers an interruption, and the pause
// after the stream is empty, in which the device plays what it took last.
#define EXTRA_MILLISECONDS 120000U
#define EVENT_MILLISECONDS 100U
#define TAIL_MILLISECONDS 100U
// How long XAudio2's mode waits after the voice has played its buffer. The engine means by that
// that it has mixed the buffer: up to the stream's buffer of it still waits to be played, which
// releasing the engine would cut off, and nothing of XAudio2 tells when it has left.
#define MIXED_TAIL_MILLISECONDS 1000U
#define POLL_MILLISECONDS 5U

// The sample rate of the XAudio2 source voice; the engine converts to the mastering voice's.
#define VOICE_RATE 48000U
#define VOICE_CHANNELS 2U

static const GUID k_float_subtype = {
    0x00000003,
    0x0000,
    0x0010,
    {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71},
};

enum sample_kind { SAMPLE_OTHER, SAMPLE_FLOAT32, SAMPLE_INT16 };

enum mode { MODE_WASAPI, MODE_XAUDIO2, MODE_PATTERN, MODE_LEAVE };

struct options {
    enum mode mode;
    unsigned seconds;
};

// What a sample of the mix format is.
static enum sample_kind kind_of(const WAVEFORMATEX *format) {
    bool floating = format->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    bool integer = format->wFormatTag == WAVE_FORMAT_PCM;
    if (format->wFormatTag == WAVE_FORMAT_EXTENSIBLE &&
        format->cbSize >= sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX)) {
        const WAVEFORMATEXTENSIBLE *extensible = (const WAVEFORMATEXTENSIBLE *)(const void *)format;
        floating = memcmp(&extensible->SubFormat, &k_float_subtype, sizeof(GUID)) == 0;
        if (floating) {
            integer = false;
        } else {
            integer = true;
        }
    }
    if (floating && format->wBitsPerSample == 32U) {
        return SAMPLE_FLOAT32;
    }
    if (integer && format->wBitsPerSample == 16U) {
        return SAMPLE_INT16;
    }
    return SAMPLE_OTHER;
}

// The tone's value at a frame, from -TONE_AMPLITUDE to TONE_AMPLITUDE.
static double tone_value(uint64_t frame, uint32_t rate) {
    return TONE_AMPLITUDE * sin(TWO_PI * TONE_HZ * (double)frame / (double)rate);
}

// Writes count frames from frame first on into the buffer, in the format's kind of samples: the
// tone, or the pattern, whose values only a float format holds.
static void fill(void *buffer, const WAVEFORMATEX *format, enum mode mode, uint64_t first,
                 uint32_t count) {
    const uint32_t channels = format->nChannels;
    const enum sample_kind kind = kind_of(format);
    for (uint32_t frame = 0U; frame < count; frame++) {
        const uint64_t position = first + frame;
        for (uint32_t channel = 0U; channel < channels; channel++) {
            const size_t index = ((size_t)frame * channels) + channel;
            if (mode == MODE_PATTERN) {
                const uint64_t value = 1U + (((position * channels) + channel) % PATTERN_PERIOD);
                ((float *)buffer)[index] = (float)value / PATTERN_SCALE;
            } else if (kind == SAMPLE_FLOAT32) {
                ((float *)buffer)[index] = (float)tone_value(position, format->nSamplesPerSec);
            } else {
                ((int16_t *)buffer)[index] =
                    (int16_t)(tone_value(position, format->nSamplesPerSec) * 32767.0);
            }
        }
    }
}

// Counts the active endpoints of one direction. Returns false when the count could not be read.
static bool count_endpoints(IMMDeviceEnumerator *enumerator, EDataFlow flow, UINT *count) {
    IMMDeviceCollection *collection = NULL;
    if (FAILED(IMMDeviceEnumerator_EnumAudioEndpoints(enumerator, flow, DEVICE_STATE_ACTIVE,
                                                      &collection))) {
        return false;
    }
    const bool counted = SUCCEEDED(IMMDeviceCollection_GetCount(collection, count));
    (void)IMMDeviceCollection_Release(collection);
    return counted;
}

// Whether the default render endpoint is one of the listed active ones.
static bool is_listed(IMMDeviceEnumerator *enumerator, IMMDevice *device) {
    IMMDeviceCollection *collection = NULL;
    LPWSTR wanted = NULL;
    UINT count = 0U;
    bool listed = false;
    if (SUCCEEDED(IMMDevice_GetId(device, &wanted)) &&
        SUCCEEDED(IMMDeviceEnumerator_EnumAudioEndpoints(enumerator, eRender, DEVICE_STATE_ACTIVE,
                                                         &collection)) &&
        SUCCEEDED(IMMDeviceCollection_GetCount(collection, &count))) {
        for (UINT index = 0U; index < count; index++) {
            IMMDevice *item = NULL;
            LPWSTR id = NULL;
            if (SUCCEEDED(IMMDeviceCollection_Item(collection, index, &item)) &&
                SUCCEEDED(IMMDevice_GetId(item, &id)) && wcscmp(id, wanted) == 0) {
                listed = true;
            }
            CoTaskMemFree(id);
            if (item != NULL) {
                (void)IMMDevice_Release(item);
            }
        }
    }
    CoTaskMemFree(wanted);
    if (collection != NULL) {
        (void)IMMDeviceCollection_Release(collection);
    }
    return listed;
}

static void report_format(struct pp_test_run *run, IMMDevice *device) {
    IAudioClient *client = NULL;
    WAVEFORMATEX *format = NULL;
    if (pp_test_check(run,
                      SUCCEEDED(IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL,
                                                   (void **)&client)),
                      "the endpoint activates an audio client") &&
        pp_test_check(run, SUCCEEDED(IAudioClient_GetMixFormat(client, &format)),
                      "the audio client has a mix format")) {
        const enum sample_kind kind = kind_of(format);
        const char *name = kind == SAMPLE_FLOAT32 ? "float" : "integer";
        pp_test_line(run, "audio: mix format = %lu Hz, %u channels, %u-bit %s",
                     (unsigned long)format->nSamplesPerSec, (unsigned)format->nChannels,
                     (unsigned)format->wBitsPerSample, name);
    }
    CoTaskMemFree(format);
    if (client != NULL) {
        (void)IAudioClient_Release(client);
    }
}

// Prints the endpoints and the default render endpoint's mix format.
static void report_endpoints(struct pp_test_run *run, IMMDeviceEnumerator *enumerator) {
    UINT render = 0U;
    UINT capture = 0U;
    pp_test_check(run, count_endpoints(enumerator, eRender, &render),
                  "the render endpoints are listed");
    pp_test_check(run, count_endpoints(enumerator, eCapture, &capture),
                  "the capture endpoints are listed");
    pp_test_line(run, "audio: render endpoints = %u", render);
    pp_test_line(run, "audio: capture endpoints = %u", capture);
    IMMDevice *device = NULL;
    if (!pp_test_check(run,
                       SUCCEEDED(IMMDeviceEnumerator_GetDefaultAudioEndpoint(enumerator, eRender,
                                                                             eConsole, &device)),
                       "there is a default render endpoint")) {
        return;
    }
    pp_test_line(run, "audio: default render endpoint is listed = %s",
                 is_listed(enumerator, device) ? "yes" : "no");
    report_format(run, device);
    (void)IMMDevice_Release(device);
}

// A render stream of the default endpoint, in its mix format.
struct stream {
    IAudioClient *client;
    IAudioRenderClient *renderer;
    WAVEFORMATEX *format;
    HANDLE event;
    UINT32 frames;
};

static void close_stream(struct stream *stream) {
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
}

// Initializes the activated client for the mode: event-driven for the tone, and without events
// with a buffer that holds all of it for the pattern.
static bool initialize_stream(struct pp_test_run *run, struct stream *stream, enum mode mode) {
    const DWORD flags = mode == MODE_PATTERN ? 0U : AUDCLNT_STREAMFLAGS_EVENTCALLBACK;
    const REFERENCE_TIME duration =
        mode == MODE_PATTERN ? PATTERN_BUFFER_DURATION : TONE_BUFFER_DURATION;
    if (!pp_test_check(run,
                       SUCCEEDED(IAudioClient_Initialize(stream->client, AUDCLNT_SHAREMODE_SHARED,
                                                         flags, duration, 0, stream->format, NULL)),
                       "the shared stream initializes")) {
        return false;
    }
    if (mode != MODE_PATTERN) {
        stream->event = CreateEventW(NULL, FALSE, FALSE, NULL);
        if (!pp_test_check(run, stream->event != NULL, "the stream's event is created") ||
            !pp_test_check(run,
                           SUCCEEDED(IAudioClient_SetEventHandle(stream->client, stream->event)),
                           "the stream takes an event")) {
            return false;
        }
    }
    return pp_test_check(
        run,
        SUCCEEDED(IAudioClient_GetBufferSize(stream->client, &stream->frames)) &&
            SUCCEEDED(IAudioClient_GetService(stream->client, &IID_IAudioRenderClient,
                                              (void **)&stream->renderer)),
        "the stream has a buffer and a render client");
}

static bool open_stream(struct pp_test_run *run, IMMDeviceEnumerator *enumerator, enum mode mode,
                        struct stream *stream) {
    IMMDevice *device = NULL;
    if (!pp_test_check(run,
                       SUCCEEDED(IMMDeviceEnumerator_GetDefaultAudioEndpoint(enumerator, eRender,
                                                                             eConsole, &device)),
                       "there is a default render endpoint")) {
        return false;
    }
    const bool activated = SUCCEEDED(
        IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL, (void **)&stream->client));
    (void)IMMDevice_Release(device);
    if (!pp_test_check(run, activated, "the endpoint activates an audio client") ||
        !pp_test_check(run, SUCCEEDED(IAudioClient_GetMixFormat(stream->client, &stream->format)),
                       "the audio client has a mix format")) {
        return false;
    }
    const enum sample_kind kind = kind_of(stream->format);
    bool holds = false;
    if (mode == MODE_PATTERN) {
        holds = kind == SAMPLE_FLOAT32;
    } else {
        holds = kind != SAMPLE_OTHER;
    }
    if (!pp_test_check(run, holds, "the mix format holds the samples of this program")) {
        return false;
    }
    return initialize_stream(run, stream, mode);
}

// Writes as many of the frames from written on as the buffer takes now, and returns how many
// frames are written afterwards.
static bool feed(struct stream *stream, enum mode mode, uint64_t total, uint64_t *written) {
    UINT32 padding = 0U;
    if (FAILED(IAudioClient_GetCurrentPadding(stream->client, &padding))) {
        return false;
    }
    const uint64_t room = stream->frames - padding;
    const uint64_t left = total - *written;
    const UINT32 count = (UINT32)(room < left ? room : left);
    if (count == 0U) {
        return true;
    }
    BYTE *buffer = NULL;
    if (FAILED(IAudioRenderClient_GetBuffer(stream->renderer, count, &buffer))) {
        return false;
    }
    fill(buffer, stream->format, mode, *written, count);
    if (FAILED(IAudioRenderClient_ReleaseBuffer(stream->renderer, count, 0U))) {
        return false;
    }
    *written += count;
    return true;
}

// Waits until the device took every frame of the stream's buffer.
static bool drain(struct stream *stream, ULONGLONG deadline) {
    for (;;) {
        UINT32 padding = 0U;
        if (FAILED(IAudioClient_GetCurrentPadding(stream->client, &padding))) {
            return false;
        }
        if (padding == 0U) {
            return true;
        }
        if (GetTickCount64() >= deadline) {
            return false;
        }
        Sleep(POLL_MILLISECONDS);
    }
}

static void run_stream(struct pp_test_run *run, struct stream *stream, enum mode mode,
                       uint64_t total, ULONGLONG deadline) {
    uint64_t written = 0U;
    // The buffer is full before the stream starts, so that it starts without a gap.
    if (!pp_test_check(run, feed(stream, mode, total, &written), "the first frames are written")) {
        return;
    }
    if (mode == MODE_PATTERN &&
        !pp_test_check(run, written == total, "the buffer holds the whole pattern")) {
        return;
    }
    if (!pp_test_check(run, SUCCEEDED(IAudioClient_Start(stream->client)), "the stream starts")) {
        return;
    }
    bool healthy = true;
    while (healthy && written < total && GetTickCount64() < deadline) {
        (void)WaitForSingleObject(stream->event, EVENT_MILLISECONDS);
        healthy = feed(stream, mode, total, &written);
        if (mode == MODE_LEAVE && written >= total / 2U) {
            pp_test_line(run, "tone: leaving the stream playing");
            ExitProcess((UINT)pp_test_finish(run, 0));
        }
    }
    pp_test_check(run, healthy, "the stream takes every write");
    pp_test_check(run, written == total, "every frame is written");
    pp_test_check(run, drain(stream, deadline), "the device takes every frame");
    Sleep(TAIL_MILLISECONDS);
    pp_test_check(run, SUCCEEDED(IAudioClient_Stop(stream->client)), "the stream stops");
    pp_test_line(run, "tone: wrote %llu frames", (unsigned long long)written);
}

static void play_wasapi(struct pp_test_run *run, IMMDeviceEnumerator *enumerator,
                        const struct options *options) {
    struct stream stream = {NULL, NULL, NULL, NULL, 0U};
    if (open_stream(run, enumerator, options->mode, &stream)) {
        const uint64_t rate = stream.format->nSamplesPerSec;
        const uint64_t total = options->mode == MODE_PATTERN ? rate / PATTERN_PARTS_PER_SECOND
                                                             : rate * options->seconds;
        const ULONGLONG deadline =
            GetTickCount64() + ((ULONGLONG)options->seconds * 1000U) + EXTRA_MILLISECONDS;
        run_stream(run, &stream, options->mode, total, deadline);
    }
    close_stream(&stream);
}

typedef HRESULT(WINAPI *create_engine_function)(IXAudio2 **engine, UINT32 flags,
                                                XAUDIO2_PROCESSOR processor);

// Plays the samples through a source voice of the engine and waits until it took them.
static void play_voice(struct pp_test_run *run, IXAudio2 *engine, const float *samples,
                       uint32_t frames, ULONGLONG deadline) {
    const WAVEFORMATEX format = {
        .wFormatTag = WAVE_FORMAT_IEEE_FLOAT,
        .nChannels = VOICE_CHANNELS,
        .nSamplesPerSec = VOICE_RATE,
        .nAvgBytesPerSec = VOICE_RATE * VOICE_CHANNELS * (UINT32)sizeof(float),
        .nBlockAlign = VOICE_CHANNELS * (WORD)sizeof(float),
        .wBitsPerSample = 32U,
        .cbSize = 0U,
    };
    IXAudio2SourceVoice *voice = NULL;
    if (!pp_test_check(
            run,
            SUCCEEDED(IXAudio2_CreateSourceVoice(engine, &voice, &format, 0U,
                                                 XAUDIO2_DEFAULT_FREQ_RATIO, NULL, NULL, NULL)),
            "the engine creates a source voice") ||
        voice == NULL) {
        return;
    }
    const XAUDIO2_BUFFER buffer = {
        .Flags = XAUDIO2_END_OF_STREAM,
        .AudioBytes = frames * VOICE_CHANNELS * (UINT32)sizeof(float),
        .pAudioData = (const BYTE *)samples,
    };
    if (pp_test_check(run,
                      SUCCEEDED(voice->lpVtbl->SubmitSourceBuffer(voice, &buffer, NULL)) &&
                          SUCCEEDED(voice->lpVtbl->Start(voice, 0U, XAUDIO2_COMMIT_NOW)),
                      "the voice takes the tone and starts")) {
        XAUDIO2_VOICE_STATE state = {0};
        do {
            Sleep(POLL_MILLISECONDS);
            voice->lpVtbl->GetState(voice, &state, 0U);
        } while (state.BuffersQueued != 0U && GetTickCount64() < deadline);
        pp_test_check(run, state.BuffersQueued == 0U, "the voice plays every frame");
        Sleep(MIXED_TAIL_MILLISECONDS);
        pp_test_line(run, "tone: wrote %u frames", frames);
    }
    voice->lpVtbl->DestroyVoice(voice);
}

static void play_engine(struct pp_test_run *run, IXAudio2 *engine, unsigned seconds) {
    IXAudio2MasteringVoice *master = NULL;
    if (seconds == 0U ||
        !pp_test_check(run,
                       SUCCEEDED(IXAudio2_CreateMasteringVoice(
                           engine, &master, XAUDIO2_DEFAULT_CHANNELS, XAUDIO2_DEFAULT_SAMPLERATE,
                           0U, NULL, NULL, AudioCategory_GameEffects)),
                       "the engine creates a mastering voice") ||
        master == NULL) {
        return;
    }
    const uint32_t frames = VOICE_RATE * seconds;
    float *samples = malloc((size_t)frames * VOICE_CHANNELS * sizeof(float));
    (void)pp_test_check(run, samples != NULL, "memory for the tone");
    if (samples != NULL) {
        const WAVEFORMATEX format = {
            .wFormatTag = WAVE_FORMAT_IEEE_FLOAT,
            .nChannels = VOICE_CHANNELS,
            .nSamplesPerSec = VOICE_RATE,
            .wBitsPerSample = 32U,
        };
        fill(samples, &format, MODE_XAUDIO2, 0U, frames);
        play_voice(run, engine, samples, frames,
                   GetTickCount64() + ((ULONGLONG)seconds * 1000U) + EXTRA_MILLISECONDS);
        free(samples);
    }
    master->lpVtbl->DestroyVoice(master);
}

static void play_xaudio2(struct pp_test_run *run, unsigned seconds) {
    HMODULE library = LoadLibraryW(L"xaudio2_9.dll");
    if (!pp_test_check(run, library != NULL, "xaudio2_9.dll loads")) {
        return;
    }
    create_engine_function create =
        (create_engine_function)(void (*)(void))GetProcAddress(library, "XAudio2Create");
    (void)pp_test_check(run, create != NULL, "xaudio2_9.dll exports XAudio2Create");
    if (create == NULL) {
        (void)FreeLibrary(library);
        return;
    }
    IXAudio2 *engine = NULL;
    if (pp_test_check(run, SUCCEEDED(create(&engine, 0U, XAUDIO2_DEFAULT_PROCESSOR)),
                      "XAudio2Create creates an engine") &&
        engine != NULL) {
        play_engine(run, engine, seconds);
        (void)IXAudio2_Release(engine);
    }
    (void)FreeLibrary(library);
}

// The number of seconds of the --seconds argument, or 0.
static unsigned seconds_of(const char *text) {
    char *end = NULL;
    const unsigned long value = strtoul(text, &end, 10);
    if (end == text || *end != '\0' || value < 1UL || value > MAX_SECONDS) {
        return 0U;
    }
    return (unsigned)value;
}

static bool read_options(int argc, char *const *argv, struct options *options) {
    bool seconds_given = false;
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--xaudio2") == 0 && options->mode == MODE_WASAPI) {
            options->mode = MODE_XAUDIO2;
        } else if (strcmp(argv[index], "--pattern") == 0 && options->mode == MODE_WASAPI) {
            options->mode = MODE_PATTERN;
        } else if (strcmp(argv[index], "--leave") == 0 && options->mode == MODE_WASAPI) {
            options->mode = MODE_LEAVE;
        } else if (strcmp(argv[index], "--seconds") == 0 && index + 1 < argc && !seconds_given) {
            index++;
            options->seconds = seconds_of(argv[index]);
            seconds_given = true;
        } else {
            return false;
        }
    }
    if (options->seconds == 0U) {
        return false;
    }
    if (seconds_given && options->mode == MODE_PATTERN) {
        return false;
    }
    return true;
}

static const char *mode_name(enum mode mode) {
    if (mode == MODE_XAUDIO2) {
        return "xaudio2";
    }
    if (mode == MODE_LEAVE) {
        return "leave";
    }
    return mode == MODE_PATTERN ? "pattern" : "wasapi";
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"tone", 0U, false};
    struct options options = {MODE_WASAPI, DEFAULT_SECONDS};
    if (!pp_test_check(&run, read_options(argc, argv, &options),
                       "the arguments are --xaudio2, --pattern or --leave, and --seconds N")) {
        return pp_test_finish(&run, 0);
    }
    if (!pp_test_check(&run, SUCCEEDED(CoInitializeEx(NULL, COINIT_MULTITHREADED)),
                       "CoInitializeEx works")) {
        return pp_test_finish(&run, 0);
    }
    IMMDeviceEnumerator *enumerator = NULL;
    if (pp_test_check(&run,
                      SUCCEEDED(CoCreateInstance(&CLSID_MMDeviceEnumerator, NULL, CLSCTX_ALL,
                                                 &IID_IMMDeviceEnumerator, (void **)&enumerator)),
                      "the device enumerator is created")) {
        report_endpoints(&run, enumerator);
        pp_test_line(&run, "tone: mode = %s", mode_name(options.mode));
        if (options.mode == MODE_XAUDIO2) {
            play_xaudio2(&run, options.seconds);
        } else {
            play_wasapi(&run, enumerator, &options);
        }
        (void)IMMDeviceEnumerator_Release(enumerator);
    }
    CoUninitialize();
    return pp_test_finish(&run, 0);
}
