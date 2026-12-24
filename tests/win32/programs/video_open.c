// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// video_open.exe: opens a short MP4 file in the three ways in which games open their videos: a
// source reader, a media session whose source comes from a source resolver, and RenderFile of
// DirectShow. Paneport's Wine has no decoder, so each way has to end with an error, and soon: a
// game skips a video that it cannot open, but waits for one that never answers. Each way runs on a
// thread of its own with a time limit of its own, so a way that hangs is named with the call in
// which it hangs, and the others still run.
//
// Where a way opens the file, as on Windows, the program says so, and the source reader also counts
// the pictures and the sound. That shows that the clip is a good one.
//
// The clip is half a second of color fields and a tone. "video_open.exe --make-clip" made it on
// Windows, with the encoders of Windows, and prints it as the text of video_clip.h.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include <wchar.h>

#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The GUIDs of the headers below are defined in this file.
#include <initguid.h>

#include <dshow.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <mfreadwrite.h>

#include "test_output.h"
#include "video_clip.h"

// How long a way may take. A few seconds are enough, but the first call of each library also waits
// for its code to be translated, the list of devices that DirectShow makes starts the system's MIDI
// service, and in CI another case may run beside this one.
#define WAY_LIMIT_MS 30000U

// The clip of --make-clip.
#define CLIP_WIDTH 160U
#define CLIP_HEIGHT 120U
#define CLIP_FRAMES 5U
#define CLIP_FRAME_RATE 10U
#define CLIP_VIDEO_BITS 100000U
#define CLIP_SOUND_RATE 44100U
#define CLIP_SOUND_BYTES 12000U
#define CLIP_TONE_PERIOD 100U
#define CLIP_TONE_LEVEL 8000
#define CLIP_BYTES_PER_LINE 16U
// Times of Media Foundation are in units of 100 ns.
#define TICKS_PER_SECOND 10000000LL

// One way to open the file. Its thread alone writes it until "done" is set.
struct way {
    const char *name;
    HRESULT (*open)(struct way *way);
    // The apartment of the thread: games call DirectShow from the thread of their window.
    DWORD apartment;
    // The call that runs, for the line of a way that hangs.
    const char *volatile call;
    HANDLE done;
    HRESULT result;
    unsigned pictures;
    unsigned sounds;
    // Whether the result that a callback got has another status than the call that ends the way.
    bool status_differs;
};

static WCHAR s_clip_path[MAX_PATH];
// Whether a way passed its time limit. Its thread then still runs.
static bool s_any_way_hangs;

// The callback of the source resolver: it keeps the result and sets the event.
struct resolver_callback {
    IMFAsyncCallback base;
    HANDLE called;
    IMFAsyncResult *result;
};

static HRESULT STDMETHODCALLTYPE callback_query(IMFAsyncCallback *base, REFIID iid, void **object) {
    if (IsEqualIID(iid, &IID_IUnknown) || IsEqualIID(iid, &IID_IMFAsyncCallback)) {
        *object = base;
        return S_OK;
    }
    *object = NULL;
    return E_NOINTERFACE;
}

// The callback is static, so nobody counts its references.
static ULONG STDMETHODCALLTYPE callback_reference(IMFAsyncCallback *base) {
    (void)base;
    return 1U;
}

static HRESULT STDMETHODCALLTYPE callback_parameters(IMFAsyncCallback *base, DWORD *flags,
                                                     DWORD *queue) {
    (void)base;
    *flags = 0U;
    *queue = MFASYNC_CALLBACK_QUEUE_STANDARD;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE callback_invoke(IMFAsyncCallback *base, IMFAsyncResult *result) {
    struct resolver_callback *callback = CONTAINING_RECORD(base, struct resolver_callback, base);
    (void)IMFAsyncResult_AddRef(result);
    callback->result = result;
    (void)SetEvent(callback->called);
    return S_OK;
}

static IMFAsyncCallbackVtbl s_callback_calls = {
    callback_query, callback_reference, callback_reference, callback_parameters, callback_invoke,
};

// Counts the samples of one stream up to its end.
static HRESULT count_samples(IMFSourceReader *reader, DWORD stream, unsigned *count) {
    for (;;) {
        DWORD flags = 0U;
        IMFSample *sample = NULL;
        HRESULT result =
            IMFSourceReader_ReadSample(reader, stream, 0U, NULL, &flags, NULL, &sample);
        if (sample != NULL) {
            (*count)++;
            (void)IMFSample_Release(sample);
        }
        if (FAILED(result) || (flags & (DWORD)MF_SOURCE_READERF_ENDOFSTREAM) != 0U) {
            return result;
        }
    }
}

// As Unity and many smaller engines do.
static HRESULT open_with_source_reader(struct way *way) {
    IMFSourceReader *reader = NULL;
    way->call = "MFCreateSourceReaderFromURL";
    HRESULT result = MFCreateSourceReaderFromURL(s_clip_path, NULL, &reader);
    if (FAILED(result)) {
        return result;
    }
    way->call = "IMFSourceReader::ReadSample";
    result = count_samples(reader, (DWORD)MF_SOURCE_READER_FIRST_VIDEO_STREAM, &way->pictures);
    // The format of all zeros means units of 100 ns.
    static const GUID time_format = {0};
    PROPVARIANT start;
    memset(&start, 0, sizeof start);
    start.vt = VT_I8;
    if (SUCCEEDED(result)) {
        result = IMFSourceReader_SetCurrentPosition(reader, &time_format, &start);
    }
    if (SUCCEEDED(result)) {
        result = count_samples(reader, (DWORD)MF_SOURCE_READER_FIRST_AUDIO_STREAM, &way->sounds);
    }
    (void)IMFSourceReader_Release(reader);
    return result;
}

// Asks for the source without waiting inside the call, as a game does that shows something
// meanwhile. Such a game waits for the callback.
static HRESULT resolve(struct way *way, IMFSourceResolver *resolver) {
    static struct resolver_callback callback = {.base = {&s_callback_calls}};
    callback.called = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (callback.called == NULL) {
        return HRESULT_FROM_WIN32(GetLastError());
    }
    way->call = "IMFSourceResolver::BeginCreateObjectFromURL";
    HRESULT result = IMFSourceResolver_BeginCreateObjectFromURL(
        resolver, s_clip_path, (DWORD)MF_RESOLUTION_MEDIASOURCE, NULL, NULL, &callback.base, NULL);
    if (FAILED(result)) {
        return result;
    }
    way->call = "the callback of IMFSourceResolver::BeginCreateObjectFromURL";
    (void)WaitForSingleObject(callback.called, INFINITE);
    MF_OBJECT_TYPE type = MF_OBJECT_INVALID;
    IUnknown *source = NULL;
    way->call = "IMFSourceResolver::EndCreateObjectFromURL";
    result = IMFSourceResolver_EndCreateObjectFromURL(resolver, callback.result, &type, &source);
    // Windows gives the error in both, and a game may ask for the status alone.
    way->status_differs = IMFAsyncResult_GetStatus(callback.result) != result;
    (void)IMFAsyncResult_Release(callback.result);
    if (source != NULL) {
        (void)IUnknown_Release(source);
    }
    return result;
}

// Closes the session and waits for its last event, as a game does before it goes on.
static HRESULT close_session(struct way *way, IMFMediaSession *session) {
    way->call = "IMFMediaSession::Close";
    HRESULT result = IMFMediaSession_Close(session);
    MediaEventType type = MEUnknown;
    way->call = "the event MESessionClosed";
    while (SUCCEEDED(result) && type != MESessionClosed) {
        IMFMediaEvent *event = NULL;
        result = IMFMediaSession_GetEvent(session, 0U, &event);
        if (SUCCEEDED(result)) {
            result = IMFMediaEvent_GetType(event, &type);
            (void)IMFMediaEvent_Release(event);
        }
    }
    way->call = "IMFMediaSession::Shutdown";
    const HRESULT ended = IMFMediaSession_Shutdown(session);
    return FAILED(result) ? result : ended;
}

// As a player does that shows the video in its own window.
static HRESULT open_with_media_session(struct way *way) {
    IMFMediaSession *session = NULL;
    IMFSourceResolver *resolver = NULL;
    way->call = "MFCreateMediaSession";
    HRESULT result = MFCreateMediaSession(NULL, &session);
    if (FAILED(result)) {
        return result;
    }
    way->call = "MFCreateSourceResolver";
    result = MFCreateSourceResolver(&resolver);
    if (SUCCEEDED(result)) {
        result = resolve(way, resolver);
        (void)IMFSourceResolver_Release(resolver);
    }
    const HRESULT closed = close_session(way, session);
    (void)IMFMediaSession_Release(session);
    if (FAILED(closed)) {
        way->call = "the end of the session";
        return closed;
    }
    way->call = "IMFSourceResolver::EndCreateObjectFromURL";
    return result;
}

// As games from before Media Foundation do.
static HRESULT open_with_direct_show(struct way *way) {
    IGraphBuilder *graph = NULL;
    way->call = "CoCreateInstance(CLSID_FilterGraph)";
    HRESULT result = CoCreateInstance(&CLSID_FilterGraph, NULL, CLSCTX_INPROC_SERVER,
                                      &IID_IGraphBuilder, (void **)&graph);
    if (FAILED(result)) {
        return result;
    }
    way->call = "IGraphBuilder::RenderFile";
    result = IGraphBuilder_RenderFile(graph, s_clip_path, NULL);
    way->call = "IGraphBuilder::Release";
    (void)IGraphBuilder_Release(graph);
    way->call = "IGraphBuilder::RenderFile";
    return result;
}

static DWORD WINAPI run_way(void *parameter) {
    struct way *way = parameter;
    way->call = "CoInitializeEx";
    way->result = CoInitializeEx(NULL, way->apartment);
    if (SUCCEEDED(way->result)) {
        way->result = way->open(way);
        CoUninitialize();
    }
    (void)SetEvent(way->done);
    return 0U;
}

static void try_way(struct pp_test_run *run, struct way *way) {
    way->done = CreateEventW(NULL, TRUE, FALSE, NULL);
    const ULONGLONG start = GetTickCount64();
    HANDLE thread = CreateThread(NULL, 0U, run_way, way, 0U, NULL);
    if (way->done == NULL || thread == NULL) {
        (void)pp_test_check(run, false, "the thread of a way");
        return;
    }
    if (WaitForSingleObject(way->done, WAY_LIMIT_MS) != WAIT_OBJECT_0) {
        // The thread stays where it is, and ends with the process.
        pp_test_line(run, "video_open: %s: did not end within %u s, in %s", way->name,
                     WAY_LIMIT_MS / 1000U, way->call);
        s_any_way_hangs = true;
        (void)pp_test_check(run, false, way->name);
        return;
    }
    const unsigned took = (unsigned)(GetTickCount64() - start);
    if (FAILED(way->result)) {
        pp_test_line(run, "video_open: %s: %s gives the error 0x%08lx", way->name, way->call,
                     (unsigned long)way->result);
    } else if (way->pictures != 0U || way->sounds != 0U) {
        pp_test_line(run, "video_open: %s: opens the clip, with %u pictures and %u pieces of sound",
                     way->name, way->pictures, way->sounds);
    } else {
        pp_test_line(run, "video_open: %s: opens the clip", way->name);
    }
    if (way->status_differs) {
        (void)pp_test_check(run, false, "the callback's result has the status of the last call");
    }
    pp_test_line(run, "video_open: %s: took %u ms", way->name, took);
    (void)CloseHandle(thread);
}

// Gives path a file in the folder for temporary files.
static bool make_path(WCHAR path[MAX_PATH], const WCHAR *name) {
    const DWORD length = GetTempPathW(MAX_PATH, path);
    if (length == 0U || length + wcslen(name) >= MAX_PATH) {
        return false;
    }
    memcpy(path + length, name, (wcslen(name) + 1U) * sizeof(WCHAR));
    return true;
}

static bool write_clip(void) {
    if (!make_path(s_clip_path, L"paneport_video_open.mp4")) {
        return false;
    }
    HANDLE file = CreateFileW(s_clip_path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0U;
    const BOOL ended = WriteFile(file, pp_video_clip, sizeof pp_video_clip, &written, NULL);
    (void)CloseHandle(file);
    if (ended == FALSE) {
        return false;
    }
    return written == sizeof pp_video_clip;
}

// ---- --make-clip ----

// Puts a sample of size bytes, which fill writes for the frame number, into a stream.
static HRESULT write_sample(IMFSinkWriter *writer, DWORD stream, unsigned frame, DWORD size,
                            void (*fill)(BYTE *data, unsigned frame)) {
    IMFMediaBuffer *buffer = NULL;
    IMFSample *sample = NULL;
    BYTE *data = NULL;
    HRESULT result = MFCreateMemoryBuffer(size, &buffer);
    if (FAILED(result)) {
        return result;
    }
    result = IMFMediaBuffer_Lock(buffer, &data, NULL, NULL);
    if (SUCCEEDED(result)) {
        fill(data, frame);
        (void)IMFMediaBuffer_Unlock(buffer);
        (void)IMFMediaBuffer_SetCurrentLength(buffer, size);
        result = MFCreateSample(&sample);
    }
    if (SUCCEEDED(result)) {
        const LONGLONG length = TICKS_PER_SECOND / CLIP_FRAME_RATE;
        (void)IMFSample_AddBuffer(sample, buffer);
        (void)IMFSample_SetSampleTime(sample, (LONGLONG)frame * length);
        (void)IMFSample_SetSampleDuration(sample, length);
        result = IMFSinkWriter_WriteSample(writer, stream, sample);
        (void)IMFSample_Release(sample);
    }
    (void)IMFMediaBuffer_Release(buffer);
    return result;
}

// Every picture is one color.
static void fill_picture(BYTE *data, unsigned frame) {
    static const uint32_t colors[] = {
        0x00FF0000U, 0x0000FF00U, 0x000000FFU, 0x00FFFFFFU, 0x00000000U,
    };
    for (size_t index = 0U; index < (size_t)CLIP_WIDTH * CLIP_HEIGHT; index++) {
        memcpy(data + (index * sizeof(uint32_t)), &colors[frame % ARRAYSIZE(colors)],
               sizeof(uint32_t));
    }
}

// A square wave of 441 Hz.
static void fill_sound(BYTE *data, unsigned frame) {
    (void)frame;
    for (size_t index = 0U; index < CLIP_SOUND_RATE / CLIP_FRAME_RATE; index++) {
        const bool up = index % CLIP_TONE_PERIOD < CLIP_TONE_PERIOD / 2U;
        const int16_t level = (int16_t)(up ? CLIP_TONE_LEVEL : -CLIP_TONE_LEVEL);
        memcpy(data + (index * sizeof level), &level, sizeof level);
    }
}

// Adds a stream of the type, which the writer keeps, and puts a copy in its place that the caller
// can change.
static HRESULT add_stream(IMFSinkWriter *writer, IMFMediaType **type, DWORD *stream) {
    IMFMediaType *copy = NULL;
    HRESULT result = IMFSinkWriter_AddStream(writer, *type, stream);
    if (SUCCEEDED(result)) {
        result = MFCreateMediaType(&copy);
    }
    if (SUCCEEDED(result)) {
        result = IMFMediaType_CopyAllItems(*type, (IMFAttributes *)copy);
        (void)IMFMediaType_Release(*type);
        *type = copy;
    }
    return result;
}

static HRESULT add_picture_stream(IMFSinkWriter *writer, DWORD *stream) {
    const UINT64 size = ((UINT64)CLIP_WIDTH << 32U) | CLIP_HEIGHT;
    const UINT64 rate = ((UINT64)CLIP_FRAME_RATE << 32U) | 1U;
    IMFMediaType *type = NULL;
    HRESULT result = MFCreateMediaType(&type);
    if (FAILED(result)) {
        return result;
    }
    (void)IMFMediaType_SetGUID(type, &MF_MT_MAJOR_TYPE, &MFMediaType_Video);
    (void)IMFMediaType_SetGUID(type, &MF_MT_SUBTYPE, &MFVideoFormat_H264);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_AVG_BITRATE, CLIP_VIDEO_BITS);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    (void)IMFMediaType_SetUINT64(type, &MF_MT_FRAME_SIZE, size);
    (void)IMFMediaType_SetUINT64(type, &MF_MT_FRAME_RATE, rate);
    result = add_stream(writer, &type, stream);
    if (SUCCEEDED(result)) {
        (void)IMFMediaType_SetGUID(type, &MF_MT_SUBTYPE, &MFVideoFormat_RGB32);
        (void)IMFMediaType_DeleteItem(type, &MF_MT_AVG_BITRATE);
        result = IMFSinkWriter_SetInputMediaType(writer, *stream, type, NULL);
    }
    (void)IMFMediaType_Release(type);
    return result;
}

static HRESULT add_sound_stream(IMFSinkWriter *writer, DWORD *stream) {
    IMFMediaType *type = NULL;
    HRESULT result = MFCreateMediaType(&type);
    if (FAILED(result)) {
        return result;
    }
    (void)IMFMediaType_SetGUID(type, &MF_MT_MAJOR_TYPE, &MFMediaType_Audio);
    (void)IMFMediaType_SetGUID(type, &MF_MT_SUBTYPE, &MFAudioFormat_AAC);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_BITS_PER_SAMPLE, 16U);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_SAMPLES_PER_SECOND, CLIP_SOUND_RATE);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_NUM_CHANNELS, 1U);
    (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_AVG_BYTES_PER_SECOND, CLIP_SOUND_BYTES);
    result = add_stream(writer, &type, stream);
    if (SUCCEEDED(result)) {
        (void)IMFMediaType_SetGUID(type, &MF_MT_SUBTYPE, &MFAudioFormat_PCM);
        (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_BLOCK_ALIGNMENT, sizeof(int16_t));
        (void)IMFMediaType_SetUINT32(type, &MF_MT_AUDIO_AVG_BYTES_PER_SECOND,
                                     CLIP_SOUND_RATE * sizeof(int16_t));
        result = IMFSinkWriter_SetInputMediaType(writer, *stream, type, NULL);
    }
    (void)IMFMediaType_Release(type);
    return result;
}

static HRESULT encode_clip(const WCHAR *path) {
    IMFSinkWriter *writer = NULL;
    HRESULT result = MFCreateSinkWriterFromURL(path, NULL, NULL, &writer);
    if (FAILED(result)) {
        return result;
    }
    DWORD pictures = 0U;
    DWORD sound = 0U;
    result = add_picture_stream(writer, &pictures);
    if (SUCCEEDED(result)) {
        result = add_sound_stream(writer, &sound);
    }
    if (SUCCEEDED(result)) {
        result = IMFSinkWriter_BeginWriting(writer);
    }
    for (unsigned frame = 0U; SUCCEEDED(result) && frame < CLIP_FRAMES; frame++) {
        result = write_sample(writer, pictures, frame,
                              CLIP_WIDTH * CLIP_HEIGHT * (DWORD)sizeof(uint32_t), fill_picture);
        if (SUCCEEDED(result)) {
            result = write_sample(writer, sound, frame,
                                  CLIP_SOUND_RATE / CLIP_FRAME_RATE * (DWORD)sizeof(int16_t),
                                  fill_sound);
        }
    }
    if (SUCCEEDED(result)) {
        result = IMFSinkWriter_Finalize(writer);
    }
    (void)IMFSinkWriter_Release(writer);
    return result;
}

// Prints the file as the bytes of video_clip.h.
static bool print_clip(struct pp_test_run *run, const WCHAR *path) {
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    BYTE bytes[CLIP_BYTES_PER_LINE];
    DWORD count = 0U;
    BOOL ended = ReadFile(file, bytes, sizeof bytes, &count, NULL);
    while (ended != FALSE && count != 0U) {
        char line[CLIP_BYTES_PER_LINE * sizeof "0x00, "] = "";
        size_t length = 0U;
        for (DWORD index = 0U; index < count; index++) {
            static const char digits[] = "0123456789ABCDEF";
            const char text[] = {
                '0', 'x', digits[bytes[index] / 16U], digits[bytes[index] % 16U], ',', ' ',
            };
            memcpy(line + length, text, sizeof text);
            length += sizeof text;
        }
        line[length - 1U] = '\0';
        pp_test_line(run, "    %s", line);
        ended = ReadFile(file, bytes, sizeof bytes, &count, NULL);
    }
    (void)CloseHandle(file);
    return ended != FALSE;
}

static int make_clip(struct pp_test_run *run) {
    WCHAR path[MAX_PATH];
    if (!pp_test_check(run, make_path(path, L"paneport_make_clip.mp4"), "a path for the clip")) {
        return PP_TEST_EXIT_FAILURE;
    }
    (void)CoInitializeEx(NULL, COINIT_MULTITHREADED);
    const HRESULT result = encode_clip(path);
    if (FAILED(result)) {
        pp_test_line(run, "video_open: the clip gives the error 0x%08lx", (unsigned long)result);
        return PP_TEST_EXIT_FAILURE;
    }
    const bool printed = print_clip(run, path);
    (void)DeleteFileW(path);
    CoUninitialize();
    return printed ? 0 : PP_TEST_EXIT_FAILURE;
}

int main(int argc, char **argv) {
    static struct way ways[] = {
        {
            .name = "source reader",
            .open = open_with_source_reader,
            .apartment = COINIT_MULTITHREADED,
        },
        {
            .name = "media session",
            .open = open_with_media_session,
            .apartment = COINIT_MULTITHREADED,
        },
        {
            .name = "DirectShow",
            .open = open_with_direct_show,
            .apartment = COINIT_APARTMENTTHREADED,
        },
    };
    struct pp_test_run run = {"video_open", 0U, false};
    const HRESULT started = MFStartup(MF_VERSION, MFSTARTUP_FULL);
    if (argc > 1 && strcmp(argv[1], "--make-clip") == 0) {
        return make_clip(&run);
    }
    pp_test_line(&run, "video_open: an %s build", PP_TEST_ARCHITECTURE);
    (void)pp_test_check(&run, started == S_OK, "MFStartup");
    if (pp_test_check(&run, write_clip(), "the clip is written")) {
        for (size_t index = 0U; index < ARRAYSIZE(ways); index++) {
            try_way(&run, &ways[index]);
        }
        (void)DeleteFileW(s_clip_path);
    }
    // MFShutdown is not called: a way that hangs would still use Media Foundation.
    const int code = pp_test_finish(&run, 0);
    if (s_any_way_hangs) {
        // An ordinary end would wait for a lock of the loader that the hanging thread may hold.
        (void)TerminateProcess(GetCurrentProcess(), (UINT)code);
    }
    return code;
}
