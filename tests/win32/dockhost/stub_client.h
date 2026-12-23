// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The exports of the stub client, a library of our own that stands in for the client's library in
// the tests. Its names, its functions and their order are ours, and nothing in it is taken from
// Valve's client or describes it.

#ifndef PP_STUB_CLIENT_H
#define PP_STUB_CLIENT_H

#include <stddef.h>
#include <stdint.h>

// What a function of the stub answers.
enum pp_stub_answer {
    PP_STUB_WAIT = 10,
    PP_STUB_YES = 11,
    PP_STUB_NO = 12,
    PP_STUB_ELSEWHERE = 13,
    PP_STUB_ENDED = 14,
    // An answer that the port does not know.
    PP_STUB_NONSENSE = 99,
};

// One run of the stub. pp_stub_open makes it and pp_stub_close frees it.
struct pp_stub;

typedef struct pp_stub *(*pp_stub_open_function)(void);
typedef int (*pp_stub_sign_in_function)(struct pp_stub *stub, const char *name, const char *token);
typedef int (*pp_stub_ask_function)(struct pp_stub *stub);
typedef int (*pp_stub_app_function)(struct pp_stub *stub, uint32_t app);
typedef void (*pp_stub_do_function)(struct pp_stub *stub);

// For the modes --try and --second-round the stub has three more exports. pp_stub_interface gives
// an object for this name, and a failure code for any other. The object starts with the address of
// a table of functions, of which the entry PP_STUB_END_ENTRY ends the client. The other two give
// messages of a session (stub_session.h). Without one they say that they are called, which they
// never should be.
#define PP_STUB_OBJECT_NAME "PP_STUB_OBJECT_001"
#define PP_STUB_ENTRIES 60
#define PP_STUB_END_ENTRY 49
#define PP_STUB_FAILURE_NAME 3U
#define PP_STUB_FAILURE_NONE 7U

#ifdef PP_STUB_CLIENT_BUILD
#define PP_STUB_EXPORT __declspec(dllexport)

PP_STUB_EXPORT struct pp_stub *pp_stub_open(void);
PP_STUB_EXPORT int pp_stub_sign_in(struct pp_stub *stub, const char *name, const char *token);
PP_STUB_EXPORT int pp_stub_sign_in_answer(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_license(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_prepare(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_prepare_answer(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_launch(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_title(struct pp_stub *stub);
PP_STUB_EXPORT void pp_stub_serve(struct pp_stub *stub);
PP_STUB_EXPORT void pp_stub_sign_off(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_close(struct pp_stub *stub);

PP_STUB_EXPORT void *pp_stub_interface(const char *name, uint32_t *failure);
PP_STUB_EXPORT uint64_t pp_stub_message(uint64_t pipe, void *block, uint64_t third,
                                        uint64_t fourth);
PP_STUB_EXPORT void pp_stub_message_done(uint64_t pipe, uint64_t second, uint64_t third,
                                         uint64_t fourth);
#endif

#endif
