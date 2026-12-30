// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "sound.h"

#include <stdbool.h>
#include <stdlib.h>

#define COBJMACROS
#include <windows.h>

// The GUIDs of the headers that follow are defined in this file.
#include <initguid.h>

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <mmreg.h>

#include "beep.h"

// The length of the stream's buffer, in units of 100 ns: 100 ms.
#define BUFFER_DURATION 1000000LL
// How long the thread waits for the stream before it looks at the position again.
#define WAIT_MILLISECONDS 50U
// How long sound_stop waits for the thread. The program has to end within half a second.
#define JOIN_MILLISECONDS 250U

struct sound {
    HANDLE thread;
    HANDLE stop;
    float volume;
    sound_sample sample;
    // Written by the thread and read by the caller, each as one whole value.
    volatile LONG state;
    volatile LONG64 played_ms;
};

enum sample_kind { SAMPLE_OTHER, SAMPLE_FLOAT32, SAMPLE_INT16 };

// What the thread holds, and nobody else touches.
struct stream {
    IAudioClient *client;
    IAudioRenderClient *renderer;
    IAudioClock *clock;
    WAVEFORMATEX *format;
    HANDLE event;
    enum sample_kind kind;
    UINT32 frames;
    UINT64 written;
    UINT64 clock_rate;
};

static const GUID float_subtype = {
    0x00000003,
    0x0000,
    0x0010,
    {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71},
};
static const GUID integer_subtype = {
    0x00000001,
    0x0000,
    0x0010,
    {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71},
};

static enum sample_kind kind_of(const WAVEFORMATEX *format) {
    bool floating = format->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    bool integer = format->wFormatTag == WAVE_FORMAT_PCM;
    if (format->wFormatTag == WAVE_FORMAT_EXTENSIBLE) {
        const WAVEFORMATEXTENSIBLE *extensible = (const WAVEFORMATEXTENSIBLE *)format;
        floating = IsEqualGUID(&extensible->SubFormat, &float_subtype);
        integer = IsEqualGUID(&extensible->SubFormat, &integer_subtype);
    }
    if (floating && format->wBitsPerSample == 32U) {
        return SAMPLE_FLOAT32;
    }
    return integer && format->wBitsPerSample == 16U ? SAMPLE_INT16 : SAMPLE_OTHER;
}

// ---- Opening --------------------------------------------------------------------------------

static bool activate_client(struct stream *stream) {
    IMMDeviceEnumerator *enumerator = NULL;
    IMMDevice *device = NULL;
    bool good = SUCCEEDED(CoCreateInstance(&CLSID_MMDeviceEnumerator, NULL, CLSCTX_ALL,
                                           &IID_IMMDeviceEnumerator, (void **)&enumerator));
    good = ((good && SUCCEEDED(IMMDeviceEnumerator_GetDefaultAudioEndpoint(
                         enumerator, eRender, eConsole, &device))) != 0);
    good = ((good && SUCCEEDED(IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL,
                                                  (void **)&stream->client))) != 0);
    if (device != NULL) {
        (void)IMMDevice_Release(device);
    }
    if (enumerator != NULL) {
        (void)IMMDeviceEnumerator_Release(enumerator);
    }
    return good;
}

// A shared stream in the mix format that says when it wants more.
static bool initialize_client(struct stream *stream) {
    if (FAILED(IAudioClient_GetMixFormat(stream->client, &stream->format))) {
        return false;
    }
    stream->kind = kind_of(stream->format);
    if (stream->kind == SAMPLE_OTHER ||
        FAILED(IAudioClient_Initialize(stream->client, AUDCLNT_SHAREMODE_SHARED,
                                       AUDCLNT_STREAMFLAGS_EVENTCALLBACK, BUFFER_DURATION, 0,
                                       stream->format, NULL))) {
        return false;
    }
    stream->event = CreateEventW(NULL, FALSE, FALSE, NULL);
    return (stream->event != NULL &&
            SUCCEEDED(IAudioClient_SetEventHandle(stream->client, stream->event)) &&
            SUCCEEDED(IAudioClient_GetBufferSize(stream->client, &stream->frames))) != 0;
}

static bool get_services(struct stream *stream) {
    return SUCCEEDED(IAudioClient_GetService(stream->client, &IID_IAudioRenderClient,
                                             (void **)&stream->renderer)) &&
           SUCCEEDED(IAudioClient_GetService(stream->client, &IID_IAudioClock,
                                             (void **)&stream->clock)) &&
           SUCCEEDED(IAudioClock_GetFrequency(stream->clock, &stream->clock_rate)) &&
           stream->clock_rate > 0U;
}

static void close_stream(struct stream *stream) {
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
}

// ---- Playing --------------------------------------------------------------------------------

void sound_fill(const struct sound_format *format, float volume, sound_sample sample,
                uint64_t first, void *buffer, uint32_t count) {
    const unsigned channels = format->channels;
    for (uint32_t frame = 0U; frame < count; frame++) {
        for (unsigned channel = 0U; channel < channels; channel++) {
            enum beep_side side = BEEP_NONE;
            if (channel < 2U) {
                side = channel == 0U ? BEEP_LEFT : BEEP_RIGHT;
            }
            const float value = volume * sample(first + frame, format->rate, side);
            const size_t at = ((size_t)frame * channels) + channel;
            if (format->is_float) {
                ((float *)buffer)[at] = value;
            } else {
                ((int16_t *)buffer)[at] = (int16_t)(value * 32767.0F);
            }
        }
    }
}

// Writes as many frames as the buffer takes now.
static bool feed(const struct sound *sound, struct stream *stream) {
    UINT32 padding = 0U;
    BYTE *buffer = NULL;
    if (FAILED(IAudioClient_GetCurrentPadding(stream->client, &padding))) {
        return false;
    }
    const UINT32 count = padding < stream->frames ? stream->frames - padding : 0U;
    if (count == 0U) {
        return true;
    }
    if (FAILED(IAudioRenderClient_GetBuffer(stream->renderer, count, &buffer))) {
        return false;
    }
    const struct sound_format format = {
        .channels = stream->format->nChannels,
        .rate = stream->format->nSamplesPerSec,
        .is_float = stream->kind == SAMPLE_FLOAT32,
    };
    sound_fill(&format, sound->volume, sound->sample, stream->written, buffer, count);
    stream->written += count;
    return SUCCEEDED(IAudioRenderClient_ReleaseBuffer(stream->renderer, count, 0U));
}

static bool note_position(struct sound *sound, const struct stream *stream) {
    UINT64 position = 0U;
    if (FAILED(IAudioClock_GetPosition(stream->clock, &position, NULL))) {
        return false;
    }
    (void)InterlockedExchange64(&sound->played_ms, (LONG64)(position * 1000U / stream->clock_rate));
    return true;
}

// Feeds the stream and notes its position until the stop event is set. False when a call failed.
static bool play_until_stopped(struct sound *sound, struct stream *stream) {
    const HANDLE waits[2] = {sound->stop, stream->event};
    for (;;) {
        if (WaitForMultipleObjects(2U, waits, FALSE, WAIT_MILLISECONDS) == WAIT_OBJECT_0) {
            return true;
        }
        if (!feed(sound, stream) || !note_position(sound, stream)) {
            return false;
        }
    }
}

// The buffer is full before the stream starts, so that it starts without a gap.
static bool play(struct sound *sound, struct stream *stream) {
    if (!activate_client(stream) || !initialize_client(stream) || !get_services(stream) ||
        !feed(sound, stream) || FAILED(IAudioClient_Start(stream->client))) {
        return false;
    }
    (void)InterlockedExchange(&sound->state, SOUND_PLAYING);
    const bool good = play_until_stopped(sound, stream);
    (void)IAudioClient_Stop(stream->client);
    return good;
}

static DWORD WINAPI sound_thread(LPVOID parameter) {
    struct sound *sound = parameter;
    const bool has_com = SUCCEEDED(CoInitializeEx(NULL, COINIT_MULTITHREADED));
    struct stream stream = {0};
    if (!has_com || !play(sound, &stream)) {
        (void)InterlockedExchange(&sound->state, SOUND_FAILED);
    }
    close_stream(&stream);
    if (has_com) {
        CoUninitialize();
    }
    return 0U;
}

// ---- The caller's side ----------------------------------------------------------------------

struct sound *sound_start(float volume, sound_sample sample) {
    struct sound *sound = calloc(1U, sizeof *sound);
    if (sound == NULL) {
        return NULL;
    }
    sound->volume = volume;
    sound->sample = sample != NULL ? sample : beep_sample;
    sound->state = SOUND_OPENING;
    sound->stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (sound->stop != NULL) {
        sound->thread = CreateThread(NULL, 0U, sound_thread, sound, 0U, NULL);
    }
    if (sound->thread == NULL) {
        sound_stop(sound);
        return NULL;
    }
    return sound;
}

void sound_read(struct sound *sound, enum sound_state *state, uint64_t *played_ms) {
    *state = (enum sound_state)InterlockedCompareExchange(&sound->state, 0, 0);
    *played_ms = (uint64_t)InterlockedCompareExchange64(&sound->played_ms, 0, 0);
}

void sound_stop(struct sound *sound) {
    if (sound == NULL) {
        return;
    }
    if (sound->thread != NULL) {
        (void)SetEvent(sound->stop);
        if (WaitForSingleObject(sound->thread, JOIN_MILLISECONDS) != WAIT_OBJECT_0) {
            return;
        }
        (void)CloseHandle(sound->thread);
    }
    if (sound->stop != NULL) {
        (void)CloseHandle(sound->stop);
    }
    free(sound);
}
