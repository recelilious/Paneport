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
typedef int (*pp_stub_sign_in_function)(struct pp_stub *stub, const char *token, size_t length);
typedef int (*pp_stub_ask_function)(struct pp_stub *stub);
typedef int (*pp_stub_app_function)(struct pp_stub *stub, uint32_t app);
typedef void (*pp_stub_do_function)(struct pp_stub *stub);

#ifdef PP_STUB_CLIENT_BUILD
#define PP_STUB_EXPORT __declspec(dllexport)

PP_STUB_EXPORT struct pp_stub *pp_stub_open(void);
PP_STUB_EXPORT int pp_stub_sign_in(struct pp_stub *stub, const char *token, size_t length);
PP_STUB_EXPORT int pp_stub_sign_in_answer(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_license(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_prepare(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_prepare_answer(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_launch(struct pp_stub *stub, uint32_t app);
PP_STUB_EXPORT int pp_stub_title(struct pp_stub *stub);
PP_STUB_EXPORT void pp_stub_serve(struct pp_stub *stub);
PP_STUB_EXPORT void pp_stub_sign_off(struct pp_stub *stub);
PP_STUB_EXPORT int pp_stub_close(struct pp_stub *stub);
#endif

#endif
