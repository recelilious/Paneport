// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// sockets.exe: Winsock over the loopback address only, for both targets (S7.3.4). Winsock hands
// its pointers to the system in structs with fields of 64 bits, a path of their own through the
// layer of 32-bit programs, so each kind of pointer is used once here: single and scattered
// buffers, the flags, the address and its length, the control data, an overlapped request that
// ends with an event and one that ends with a completion routine, and the head and tail of
// TransmitFile. No wait is longer than 30 seconds. An argument from 0 to 255 sets the exit code of
// a passing run.

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
// The order matters: ws2tcpip.h, mswsock.h and windows.h need winsock2.h before them.
#include <mswsock.h>
#include <windows.h>
#include <ws2tcpip.h>

#include "test_output.h"

#define WAIT_MS 30000U
#define STREAM_BYTES 65536U
#define PART_BYTES 1000U
// Room for one control message with an IN_PKTINFO. WSA_CMSG_SPACE is no constant in C17.
#define CONTROL_BYTES 64U

struct pair {
    SOCKET near_end;
    SOCKET far_end;
    struct sockaddr_in near_address;
    struct sockaddr_in far_address;
};

static bool succeeded(struct pp_test_run *run, bool passed, const char *what) {
    if (!passed) {
        pp_test_line(run, "sockets: error %d", WSAGetLastError());
    }
    return pp_test_check(run, passed, what);
}

static void fill(uint8_t *bytes, size_t size, uint8_t seed) {
    for (size_t index = 0U; index < size; index++) {
        bytes[index] = (uint8_t)((index * 7U) + (index >> 8U) + seed);
    }
}

static bool is_filled(const uint8_t *bytes, size_t size, uint8_t seed) {
    for (size_t index = 0U; index < size; index++) {
        if (bytes[index] != (uint8_t)((index * 7U) + (index >> 8U) + seed)) {
            return false;
        }
    }
    return true;
}

// A socket on the loopback address with a port that the system chose, which the address gets.
static SOCKET open_socket(struct pp_test_run *run, int type, struct sockaddr_in *address) {
    const SOCKET opened = WSASocketW(AF_INET, type, 0, NULL, 0U, WSA_FLAG_OVERLAPPED);
    if (!succeeded(run, opened != INVALID_SOCKET, "WSASocketW")) {
        return INVALID_SOCKET;
    }
    const DWORD timeout = WAIT_MS;
    memset(address, 0, sizeof *address);
    address->sin_family = AF_INET;
    address->sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    int size = (int)sizeof *address;
    if (!succeeded(run,
                   setsockopt(opened, SOL_SOCKET, SO_RCVTIMEO, (const char *)&timeout,
                              (int)sizeof timeout) == 0,
                   "setsockopt with SO_RCVTIMEO") ||
        !succeeded(run, bind(opened, (const struct sockaddr *)address, size) == 0, "bind") ||
        !succeeded(run, getsockname(opened, (struct sockaddr *)address, &size) == 0,
                   "getsockname")) {
        (void)closesocket(opened);
        return INVALID_SOCKET;
    }
    return opened;
}

// A socket is a handle that the system calls take, too.
static HANDLE socket_handle(SOCKET number) {
    return (HANDLE)number; // NOLINT(performance-no-int-to-ptr): Winsock declares it a number.
}

static bool same_address(const struct sockaddr_in *left, const struct sockaddr_in *right) {
    return (left->sin_family == right->sin_family && left->sin_port == right->sin_port &&
            left->sin_addr.s_addr == right->sin_addr.s_addr) != 0;
}

static bool connect_pair(struct pp_test_run *run, struct pair *pair) {
    struct sockaddr_in listener_address;
    const SOCKET listener = open_socket(run, SOCK_STREAM, &listener_address);
    pair->near_end = open_socket(run, SOCK_STREAM, &pair->near_address);
    pair->far_end = INVALID_SOCKET;
    bool passed = (listener != INVALID_SOCKET && pair->near_end != INVALID_SOCKET) != 0;
    passed = (passed && succeeded(run, listen(listener, 1) == 0, "listen")) != 0;
    passed =
        (passed && succeeded(run,
                             connect(pair->near_end, (const struct sockaddr *)&listener_address,
                                     (int)sizeof listener_address) == 0,
                             "connect")) != 0;
    if (passed) {
        struct sockaddr_in caller;
        int size = (int)sizeof caller;
        memset(&caller, 0, sizeof caller);
        pair->far_end = accept(listener, (struct sockaddr *)&caller, &size);
        passed = succeeded(run, pair->far_end != INVALID_SOCKET, "accept");
        passed =
            (pp_test_check(run, size == (int)sizeof caller, "accept's length of the address") &&
             pp_test_check(run, same_address(&caller, &pair->near_address), "accept's address") &&
             passed) != 0;
        size = (int)sizeof pair->far_address;
        passed = (passed &&
                  succeeded(run,
                            getpeername(pair->near_end, (struct sockaddr *)&pair->far_address,
                                        &size) == 0,
                            "getpeername") &&
                  pp_test_check(run, same_address(&pair->far_address, &listener_address),
                                "getpeername's address")) != 0;
    }
    if (listener != INVALID_SOCKET) {
        (void)closesocket(listener);
    }
    return passed;
}

// Receives exactly size bytes in one buffer.
static bool receive_all(struct pp_test_run *run, SOCKET from, uint8_t *bytes, size_t size) {
    size_t done = 0U;
    while (done < size) {
        const int got = recv(from, (char *)bytes + done, (int)(size - done), 0);
        if (!succeeded(run, got > 0, "recv")) {
            return false;
        }
        done += (size_t)got;
    }
    return true;
}

static DWORD WINAPI send_stream(void *argument) {
    static uint8_t bytes[STREAM_BYTES];
    const SOCKET *to = argument;
    fill(bytes, sizeof bytes, 1U);
    size_t done = 0U;
    while (done < sizeof bytes) {
        const int sent = send(*to, (const char *)bytes + done, (int)(sizeof bytes - done), 0);
        if (sent <= 0) {
            return 1U;
        }
        done += (size_t)sent;
    }
    return 0U;
}

static bool check_stream(struct pp_test_run *run, const struct pair *pair) {
    static uint8_t bytes[STREAM_BYTES];
    SOCKET to = pair->near_end;
    HANDLE sender = CreateThread(NULL, 0U, send_stream, &to, 0U, NULL);
    if (!pp_test_check(run, sender != NULL, "CreateThread")) {
        return false;
    }
    const bool passed = receive_all(run, pair->far_end, bytes, sizeof bytes);
    DWORD code = 1U;
    const bool sent = (WaitForSingleObject(sender, WAIT_MS) == WAIT_OBJECT_0 &&
                       GetExitCodeThread(sender, &code) != FALSE && code == 0U) != 0;
    (void)CloseHandle(sender);
    return (pp_test_check(run, sent, "send on a second thread") && passed &&
            pp_test_check(run, is_filled(bytes, sizeof bytes, 1U), "the bytes of the stream")) != 0;
}

// Waits until so many bytes have arrived. A receive may return the first part of what was sent, and
// Wine does not support MSG_WAITALL.
static bool wait_for_bytes(struct pp_test_run *run, SOCKET at, size_t size) {
    const ULONGLONG end = GetTickCount64() + WAIT_MS;
    u_long waiting = 0U;
    do {
        if (!succeeded(run, ioctlsocket(at, (long)FIONREAD, &waiting) == 0,
                       "ioctlsocket with FIONREAD")) {
            return false;
        }
        if (waiting >= size) {
            return true;
        }
        Sleep(1U);
    } while (GetTickCount64() < end);
    return pp_test_check(run, false, "the bytes within 30 seconds");
}

static bool check_scattered(struct pp_test_run *run, const struct pair *pair) {
    uint8_t out[PART_BYTES * 3U];
    uint8_t first[PART_BYTES / 2U];
    uint8_t rest[PART_BYTES * 3U];
    fill(out, sizeof out, 2U);
    memset(first, 0, sizeof first);
    memset(rest, 0, sizeof rest);
    WSABUF parts[3];
    for (size_t part = 0U; part < 3U; part++) {
        parts[part].buf = (char *)out + (part * PART_BYTES);
        parts[part].len = PART_BYTES;
    }
    DWORD sent = 0U;
    bool passed = (succeeded(run, WSASend(pair->near_end, parts, 3U, &sent, 0U, NULL, NULL) == 0,
                             "WSASend of three buffers") &&
                   pp_test_check(run, sent == sizeof out, "WSASend's count")) != 0;
    passed = (passed && wait_for_bytes(run, pair->far_end, sizeof out)) != 0;
    // WSARecv also writes the flags back.
    WSABUF halves[2] = {
        {.len = (ULONG)sizeof first, .buf = (char *)first},
        {.len = (ULONG)(sizeof out - sizeof first), .buf = (char *)rest},
    };
    DWORD got = 0U;
    DWORD flags = 0U;
    passed = (passed &&
              succeeded(run, WSARecv(pair->far_end, halves, 2U, &got, &flags, NULL, NULL) == 0,
                        "WSARecv into two buffers") &&
              pp_test_check(run, got == sizeof out, "WSARecv's count")) != 0;
    return (passed &&
            pp_test_check(run,
                          (memcmp(first, out, sizeof first) == 0 &&
                           memcmp(rest, out + sizeof first, sizeof out - sizeof first) == 0) != 0,
                          "the bytes of the two buffers")) != 0;
}

static bool check_peek(struct pp_test_run *run, const struct pair *pair) {
    char peeked[4] = {0};
    char taken[4] = {0};
    u_long waiting = 0U;
    fd_set readable;
    FD_ZERO(&readable);
    // FD_SET compares sockets in a loop of its own, so the set gets its one member by hand.
    readable.fd_count = 1U;
    readable.fd_array[0] = pair->far_end;
    const struct timeval limit = {30, 0};
    return (succeeded(run, send(pair->near_end, "ping", 4, 0) == 4, "send of four bytes") &&
            succeeded(run, select(0, &readable, NULL, NULL, &limit) == 1, "select") &&
            succeeded(run, ioctlsocket(pair->far_end, (long)FIONREAD, &waiting) == 0,
                      "ioctlsocket with FIONREAD") &&
            pp_test_check(run, waiting == 4U, "the number of bytes that wait") &&
            succeeded(run, recv(pair->far_end, peeked, 4, MSG_PEEK) == 4, "recv with MSG_PEEK") &&
            succeeded(run, recv(pair->far_end, taken, 4, 0) == 4, "recv after the peek") &&
            pp_test_check(run,
                          (memcmp(peeked, "ping", 4U) == 0 && memcmp(taken, "ping", 4U) == 0) != 0,
                          "the peeked and the taken bytes")) != 0;
}

static bool check_event(struct pp_test_run *run, const struct pair *pair) {
    uint8_t bytes[PART_BYTES];
    uint8_t out[PART_BYTES];
    memset(bytes, 0, sizeof bytes);
    fill(out, sizeof out, 3U);
    WSAOVERLAPPED request;
    memset(&request, 0, sizeof request);
    request.hEvent = WSACreateEvent();
    if (!succeeded(run, request.hEvent != WSA_INVALID_EVENT, "WSACreateEvent")) {
        return false;
    }
    WSABUF buffer = {.len = (ULONG)sizeof bytes, .buf = (char *)bytes};
    DWORD got = 0U;
    DWORD flags = 0U;
    const int started = WSARecv(pair->far_end, &buffer, 1U, NULL, &flags, &request, NULL);
    bool passed =
        succeeded(run, (started == SOCKET_ERROR && WSAGetLastError() == WSA_IO_PENDING) != 0,
                  "WSARecv, which has to wait");
    if (passed) {
        passed =
            (succeeded(run,
                       send(pair->near_end, (const char *)out, (int)sizeof out, 0) ==
                           (int)sizeof out,
                       "send to the waiting request") &&
             pp_test_check(run, WaitForSingleObject(request.hEvent, WAIT_MS) == WAIT_OBJECT_0,
                           "the event of the request") &&
             succeeded(
                 run, WSAGetOverlappedResult(pair->far_end, &request, &got, FALSE, &flags) != FALSE,
                 "WSAGetOverlappedResult")) != 0;
        if (!passed) {
            // The request must not write into this frame after it is gone.
            (void)CancelIoEx(socket_handle(pair->far_end), &request);
            (void)WaitForSingleObject(request.hEvent, WAIT_MS);
        }
    }
    (void)WSACloseEvent(request.hEvent);
    return (passed && pp_test_check(run, got == sizeof out, "the count of the request") &&
            pp_test_check(run, memcmp(bytes, out, sizeof out) == 0, "the bytes of the request")) !=
           0;
}

// What the completion routine saw. The routine runs on the thread that waits, so it is no race.
struct completion {
    WSAOVERLAPPED request;
    DWORD error;
    DWORD count;
    bool called;
};

static void CALLBACK completed(DWORD error, DWORD count, LPWSAOVERLAPPED request, DWORD flags) {
    struct completion *completion = CONTAINING_RECORD(request, struct completion, request);
    (void)flags;
    completion->error = error;
    completion->count = count;
    completion->called = true;
}

// A datagram that an overlapped WSARecvFrom receives, with the address of its sender.
static bool check_datagram(struct pp_test_run *run) {
    struct sockaddr_in near_address;
    struct sockaddr_in far_address;
    struct sockaddr_in sender;
    int sender_size = (int)sizeof sender;
    uint8_t bytes[PART_BYTES];
    uint8_t out[PART_BYTES];
    memset(&sender, 0, sizeof sender);
    memset(bytes, 0, sizeof bytes);
    fill(out, sizeof out, 4U);
    const SOCKET near_end = open_socket(run, SOCK_DGRAM, &near_address);
    const SOCKET far_end = open_socket(run, SOCK_DGRAM, &far_address);
    bool passed = (near_end != INVALID_SOCKET && far_end != INVALID_SOCKET) != 0;
    struct completion completion;
    memset(&completion, 0, sizeof completion);
    WSABUF buffer = {.len = (ULONG)sizeof bytes, .buf = (char *)bytes};
    DWORD flags = 0U;
    if (passed) {
        const int started =
            WSARecvFrom(far_end, &buffer, 1U, NULL, &flags, (struct sockaddr *)&sender,
                        &sender_size, &completion.request, completed);
        passed = succeeded(run, (started == 0 || WSAGetLastError() == WSA_IO_PENDING) != 0,
                           "WSARecvFrom with a completion routine");
    }
    if (passed) {
        passed = succeeded(run,
                           sendto(near_end, (const char *)out, (int)sizeof out, 0,
                                  (const struct sockaddr *)&far_address,
                                  (int)sizeof far_address) == (int)sizeof out,
                           "sendto");
        const ULONGLONG end = GetTickCount64() + WAIT_MS;
        while (!completion.called && GetTickCount64() < end) {
            (void)SleepEx(100U, TRUE);
        }
        if (!completion.called) {
            (void)CancelIoEx(socket_handle(far_end), &completion.request);
            while (!completion.called) {
                (void)SleepEx(100U, TRUE);
            }
            (void)pp_test_check(run, false, "the completion routine within 30 seconds");
            passed = false;
        }
    }
    passed =
        (passed && pp_test_check(run, completion.error == 0U, "the error of the request") &&
         pp_test_check(run, completion.count == sizeof out, "the count of the datagram") &&
         pp_test_check(run, memcmp(bytes, out, sizeof out) == 0, "the bytes of the datagram") &&
         pp_test_check(run, sender_size == (int)sizeof sender, "the length of the address") &&
         pp_test_check(run, same_address(&sender, &near_address), "the sender's address")) != 0;
    if (near_end != INVALID_SOCKET) {
        (void)closesocket(near_end);
    }
    if (far_end != INVALID_SOCKET) {
        (void)closesocket(far_end);
    }
    return passed;
}

// WSARecvMsg with the address that the datagram went to, which arrives as control data.
static bool check_control(struct pp_test_run *run) {
    struct sockaddr_in near_address;
    struct sockaddr_in far_address;
    const SOCKET near_end = open_socket(run, SOCK_DGRAM, &near_address);
    const SOCKET far_end = open_socket(run, SOCK_DGRAM, &far_address);
    bool passed = (near_end != INVALID_SOCKET && far_end != INVALID_SOCKET) != 0;
    LPFN_WSARECVMSG receive_message = NULL;
    GUID identifier = WSAID_WSARECVMSG;
    DWORD size = 0U;
    const DWORD wanted = 1U;
    passed = (passed &&
              succeeded(run,
                        WSAIoctl(far_end, SIO_GET_EXTENSION_FUNCTION_POINTER, &identifier,
                                 (DWORD)sizeof identifier, (void *)&receive_message,
                                 (DWORD)sizeof receive_message, &size, NULL, NULL) == 0,
                        "WSAIoctl for WSARecvMsg") &&
              succeeded(run,
                        setsockopt(far_end, IPPROTO_IP, IP_PKTINFO, (const char *)&wanted,
                                   (int)sizeof wanted) == 0,
                        "setsockopt with IP_PKTINFO") &&
              succeeded(run,
                        sendto(near_end, "pong", 4, 0, (const struct sockaddr *)&far_address,
                               (int)sizeof far_address) == 4,
                        "sendto")) != 0;
    if (passed) {
        char bytes[8] = {0};
        struct sockaddr_in sender;
        union {
            WSACMSGHDR header;
            char bytes[CONTROL_BYTES];
        } control;
        memset(&sender, 0, sizeof sender);
        memset(&control, 0, sizeof control);
        WSABUF buffer = {.len = (ULONG)sizeof bytes, .buf = bytes};
        WSAMSG message = {
            .name = (struct sockaddr *)&sender,
            .namelen = (INT)sizeof sender,
            .lpBuffers = &buffer,
            .dwBufferCount = 1U,
            .Control = {.len = (ULONG)sizeof control, .buf = control.bytes},
            .dwFlags = 0U,
        };
        DWORD got = 0U;
        passed = (succeeded(run, receive_message(far_end, &message, &got, NULL, NULL) == 0,
                            "WSARecvMsg") &&
                  pp_test_check(run, (got == 4U && memcmp(bytes, "pong", 4U) == 0) != 0,
                                "the bytes of WSARecvMsg") &&
                  pp_test_check(run, same_address(&sender, &near_address),
                                "the sender's address of WSARecvMsg")) != 0;
        const WSACMSGHDR *header = WSA_CMSG_FIRSTHDR(&message);
        IN_PKTINFO information;
        memset(&information, 0, sizeof information);
        if (header != NULL) {
            memcpy(&information, WSA_CMSG_DATA(header), sizeof information);
        }
        passed = (pp_test_check(run,
                                (header != NULL && header->cmsg_level == IPPROTO_IP &&
                                 header->cmsg_type == IP_PKTINFO &&
                                 information.ipi_addr.s_addr == htonl(INADDR_LOOPBACK)) != 0,
                                "the destination address in the control data") &&
                  passed) != 0;
    }
    if (near_end != INVALID_SOCKET) {
        (void)closesocket(near_end);
    }
    if (far_end != INVALID_SOCKET) {
        (void)closesocket(far_end);
    }
    return passed;
}

// TransmitFile without a file sends its head and its tail.
static bool check_transmit(struct pp_test_run *run, const struct pair *pair) {
    LPFN_TRANSMITFILE transmit = NULL;
    GUID identifier = WSAID_TRANSMITFILE;
    DWORD size = 0U;
    char bytes[8] = {0};
    char head[] = "head";
    char tail[] = "tail";
    TRANSMIT_FILE_BUFFERS buffers = {
        .Head = head,
        .HeadLength = 4U,
        .Tail = tail,
        .TailLength = 4U,
    };
    return (succeeded(run,
                      WSAIoctl(pair->near_end, SIO_GET_EXTENSION_FUNCTION_POINTER, &identifier,
                               (DWORD)sizeof identifier, (void *)&transmit, (DWORD)sizeof transmit,
                               &size, NULL, NULL) == 0,
                      "WSAIoctl for TransmitFile") &&
            succeeded(run, transmit(pair->near_end, NULL, 0U, 0U, NULL, &buffers, 0U) != FALSE,
                      "TransmitFile") &&
            receive_all(run, pair->far_end, (uint8_t *)bytes, sizeof bytes) &&
            pp_test_check(run, memcmp(bytes, "headtail", sizeof bytes) == 0,
                          "the head and the tail")) != 0;
}

static void report(struct pp_test_run *run, bool passed, const char *what) {
    pp_test_line(run, "sockets: %s: %s", what, pp_test_verdict(passed));
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"sockets", 0U, false};
    const int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "sockets: an %s build", PP_TEST_ARCHITECTURE);
    WSADATA data;
    memset(&data, 0, sizeof data);
    const int error = WSAStartup(MAKEWORD(2, 2), &data);
    if (error != 0) {
        pp_test_line(&run, "sockets: WSAStartup failed with error %d", error);
        (void)pp_test_check(&run, false, "WSAStartup");
        return pp_test_finish(&run, exit_code);
    }
    struct pair pair;
    memset(&pair, 0, sizeof pair);
    const bool connected = connect_pair(&run, &pair);
    report(&run, connected,
           "a connection over the loopback address, with the addresses of both ends");
    if (connected) {
        report(&run, check_stream(&run, &pair), "64 KiB sent by a second thread");
        report(&run, check_scattered(&run, &pair), "three buffers sent, two received");
        report(&run, check_peek(&run, &pair), "select, FIONREAD and a peek");
        report(&run, check_event(&run, &pair), "a request that waits and sets an event");
        report(&run, check_transmit(&run, &pair), "the head and tail of TransmitFile");
    }
    if (pair.near_end != INVALID_SOCKET) {
        (void)closesocket(pair.near_end);
    }
    if (pair.far_end != INVALID_SOCKET) {
        (void)closesocket(pair.far_end);
    }
    report(&run, check_datagram(&run), "a datagram, its sender and a completion routine");
    report(&run, check_control(&run), "a datagram with control data");
    (void)WSACleanup();
    return pp_test_finish(&run, exit_code);
}
