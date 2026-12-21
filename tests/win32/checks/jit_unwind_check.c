// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// This file and seh_check.c are built with -fms-extensions, with which clang-tidy's
// readability-duplicate-include reports includes that are not repeated.
// NOLINTBEGIN(readability-duplicate-include)
#include "jit_unwind_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "jit_emit.h"
// NOLINTEND(readability-duplicate-include)

#ifdef __x86_64__

// The region of one check: code in page 0 (G_A, G_B, C0 and the handler stub), unwind data and
// the RUNTIME_FUNCTION array in page 1. Every RVA counts from the region's base, which is the
// base of each registration; the registered range is the two pages.
#define UNWIND_RANGE 0x2000U
#define UNWIND_CODE_A 0x000U
#define UNWIND_GAP 0x0F0U
#define UNWIND_CODE_B 0x100U
#define UNWIND_CODE_C0 0x200U
#define UNWIND_STUB 0x300U
#define UNWIND_INFO_A 0x1000U
#define UNWIND_INFO_B 0x1040U
#define UNWIND_INFO_C0 0x1080U
#define UNWIND_INFO_SIZE 0x40U
#define UNWIND_TABLE 0x1100U
#define UNWIND_FUNCTIONS 3U

// The exception that the table checks raise, and the flag of an unwinding call of a handler
// (EXCEPTION_UNWINDING in the exception record's flags).
#define UNWIND_EXCEPTION 0xE0505457U
#define UNWIND_UNWINDING 0x2U

// ExceptionContinueSearch, what the termination handler returns.
#define UNWIND_CONTINUE_SEARCH 1

// How many frames the walk unwinds at most, and the canary of the C caller.
#define UNWIND_WALK_STEPS 16U
#define UNWIND_CANARY 0x43414E4152593031ULL

// The bytes of G's frame from its recorded RSP up to its caller's, which the walk copies while
// the frame is live, in 8-byte words.
#define UNWIND_FRAME_WORDS 16U

// The register numbers of the two halves of XMM6's patterns.
#define UNWIND_XMM_LOW 16U
#define UNWIND_XMM_HIGH 17U
#define UNWIND_XMM 6U

enum unwind_function_index {
    FUNCTION_A = 0,
    FUNCTION_B = 1,
    FUNCTION_C0 = 2,
};

static const char *const k_function_names[UNWIND_FUNCTIONS] = {"G_A", "G_B", "C0"};
static const uint32_t k_function_offsets[UNWIND_FUNCTIONS] = {
    UNWIND_CODE_A,
    UNWIND_CODE_B,
    UNWIND_CODE_C0,
};
static const uint32_t k_info_offsets[UNWIND_FUNCTIONS] = {
    UNWIND_INFO_A,
    UNWIND_INFO_B,
    UNWIND_INFO_C0,
};

static const char *const k_register_names[16] = {
    "RAX", "RCX", "RDX", "RBX", "RSP", "RBP", "RSI", "RDI",
    "R8",  "R9",  "R10", "R11", "R12", "R13", "R14", "R15",
};

// A RUNTIME_FUNCTION, as Microsoft Learn documents it for x64: three RVAs.
struct runtime_function {
    uint32_t begin;
    uint32_t end;
    uint32_t unwind;
};

// The ntdll calls, resolved with GetProcAddress, so that a missing export fails the check that
// needs it with a line that names it.
typedef BOOLEAN (*add_table_function)(void *table, DWORD count, DWORD64 base);
typedef BOOLEAN (*delete_table_function)(void *table);
typedef void *(*table_callback)(DWORD64 control_pc, void *context);
typedef BOOLEAN (*install_callback_function)(DWORD64 identifier, DWORD64 base, DWORD length,
                                             table_callback callback, void *context,
                                             const WCHAR *dll);
typedef DWORD (*add_growable_function)(void **table, void *entries, DWORD count, DWORD maximum,
                                       ULONG_PTR range_base, ULONG_PTR range_end);
typedef void (*grow_function)(void *table, DWORD count);
typedef void (*delete_growable_function)(void *table);
typedef void *(*lookup_function)(DWORD64 control_pc, DWORD64 *image_base, void *history);
typedef void *(*virtual_unwind_function)(DWORD type, DWORD64 image_base, DWORD64 control_pc,
                                         void *entry, CONTEXT *context, void **handler_data,
                                         DWORD64 *establisher_frame, void *pointers);
typedef void (*capture_function)(CONTEXT *context);

struct unwind_api {
    lookup_function lookup;
    virtual_unwind_function unwind;
    capture_function capture;
    add_table_function add;
    delete_table_function remove;
    install_callback_function install;
    add_growable_function add_growable;
    grow_function grow;
    delete_growable_function delete_growable;
};

// The dispatcher context that a language handler gets, as Microsoft Learn documents it for x64.
struct dispatcher_context {
    DWORD64 control_pc;
    DWORD64 image_base;
    void *function_entry;
    DWORD64 establisher_frame;
    DWORD64 target_ip;
    CONTEXT *context_record;
    void *language_handler;
    void *handler_data;
};

_Static_assert(offsetof(struct dispatcher_context, handler_data) == 56U,
               "HandlerData is at offset 56 of DISPATCHER_CONTEXT");

// The generated code, by its C type: a block in RCX.
typedef uint32_t (*block_function)(void *block);

struct unwind_region {
    uint8_t *base;
    struct runtime_function *table;
    size_t prolog[UNWIND_FUNCTIONS];
    size_t end[UNWIND_FUNCTIONS];
    volatile LONG callback_calls;
};

// The block that the generated code reads and writes at +0 to +24, and what the callbacks and
// the termination handler record for the checks.
struct unwind_block {
    uint64_t g_rsp;
    uint64_t callback;
    uint64_t c0_rsp;
    uint64_t g_target;
    const struct unwind_api *api;
    uint64_t g_begin;
    uint64_t g_end;
    bool walked;
    bool reached;
    bool canary_kept;
    unsigned observer_calls;
    unsigned unwinding_calls;
    uint64_t observed_registers[16];
    uint64_t observed_xmm[2];
    uint64_t observed_rip;
    uint64_t observed_frame;
    uint64_t g_frame[UNWIND_FRAME_WORDS];
    CONTEXT in_g;
    CONTEXT in_caller;
};

_Static_assert(offsetof(struct unwind_block, g_rsp) == 0U, "G records RSP at [rcx]");
_Static_assert(offsetof(struct unwind_block, callback) == 8U, "G calls [rcx+8]");
_Static_assert(offsetof(struct unwind_block, c0_rsp) == 16U, "C0 records RSP at [rcx+16]");
_Static_assert(offsetof(struct unwind_block, g_target) == 24U, "C0 calls [rcx+24]");

// The patterns that G loads into the registers it saved, and those that C0 loads; the halves of
// XMM6 take the numbers 16 and 17.
static uint64_t g_pattern(unsigned number) {
    return 0x4700000000000000ULL | ((uint64_t)number * 0x0101010101ULL);
}

static uint64_t q_pattern(unsigned number) {
    return 0x5100000000000000ULL | ((uint64_t)number * 0x0101010101ULL);
}

static uint64_t slot_value(uint64_t address) {
    uint64_t value = 0U;
    memcpy(&value, pp_jit_pointer(address), sizeof value);
    return value;
}

// ---------------------------------------------------------------------------------------------
// The generated functions.

// A prologue: pushes, then a fixed allocation, then optionally movaps [rsp+0x20], xmm6, or
// lea rbp, [rsp+0x20] for a frame pointer.
struct prolog_plan {
    const enum pp_jit_register *pushes;
    size_t push_count;
    uint8_t allocation;
    bool save_xmm6;
    bool frame;
};

// The body: where it records RSP, the slot of the block it calls, the patterns it loads into the
// saved registers (all but RBP of a frame), and whether it allocates more stack after the
// prologue, which only RBP can then find.
struct body_plan {
    int32_t rsp_slot;
    int32_t call_slot;
    uint64_t (*pattern)(unsigned number);
    bool dynamic_allocation;
};

#define UNWIND_XMM_SLOT 0x20
#define UNWIND_FRAME_OFFSET 0x20
#define UNWIND_DYNAMIC 0x40U

static size_t emit_prolog(struct pp_jit_emitter *emitter, struct pp_jit_unwind_codes *codes,
                          const struct prolog_plan *plan) {
    const size_t start = pp_jit_mark(emitter);
    pp_jit_unwind_begin(codes);
    for (size_t index = 0U; index < plan->push_count; index++) {
        pp_jit_push(emitter, plan->pushes[index]); // 50+rd, 41 50+rd for R8 to R15
        pp_jit_unwind_push(codes, pp_jit_mark(emitter) - start, plan->pushes[index]);
    }
    pp_jit_sub_rsp(emitter, plan->allocation); // 48 83 EC ib
    pp_jit_unwind_alloc_small(codes, pp_jit_mark(emitter) - start, plan->allocation);
    if (plan->save_xmm6) {
        pp_jit_movaps_store(emitter, PP_JIT_RSP, UNWIND_XMM_SLOT, UNWIND_XMM); // 0F 29 74 24 20
        pp_jit_unwind_save_xmm128(codes, pp_jit_mark(emitter) - start, UNWIND_XMM, UNWIND_XMM_SLOT);
    }
    if (plan->frame) {
        pp_jit_lea(emitter, PP_JIT_RBP, PP_JIT_RSP, UNWIND_FRAME_OFFSET); // 48 8D 6C 24 20
        pp_jit_unwind_set_frame(codes, pp_jit_mark(emitter) - start);
    }
    return pp_jit_mark(emitter) - start;
}

static void load_xmm6(struct pp_jit_emitter *emitter, uint64_t (*pattern)(unsigned number)) {
    (void)pp_jit_mov_r64_imm64(emitter, PP_JIT_RAX, pattern(UNWIND_XMM_LOW)); // REX.W B8 io
    pp_jit_movq_xmm_r64(emitter, UNWIND_XMM, PP_JIT_RAX);                     // 66 48 0F 6E F0
    (void)pp_jit_mov_r64_imm64(emitter, PP_JIT_RAX, pattern(UNWIND_XMM_HIGH));
    pp_jit_movq_xmm_r64(emitter, 0U, PP_JIT_RAX); // 66 48 0F 6E C0
    pp_jit_punpcklqdq(emitter, UNWIND_XMM, 0U);   // 66 0F 6C F0
}

static void emit_body(struct pp_jit_emitter *emitter, const struct prolog_plan *prolog,
                      const struct body_plan *body) {
    pp_jit_store_r64(emitter, PP_JIT_RCX, body->rsp_slot, PP_JIT_RSP); // REX.W 89 /r
    if (body->dynamic_allocation) {
        pp_jit_sub_rsp(emitter, UNWIND_DYNAMIC);
    }
    for (size_t index = 0U; index < prolog->push_count; index++) {
        const enum pp_jit_register reg = prolog->pushes[index];
        if (!(prolog->frame && reg == PP_JIT_RBP)) {
            (void)pp_jit_mov_r64_imm64(emitter, reg, body->pattern((unsigned)reg));
        }
    }
    if (prolog->save_xmm6) {
        load_xmm6(emitter, body->pattern);
    }
    pp_jit_call_memory(emitter, PP_JIT_RCX, body->call_slot); // FF 51 disp8
}

static void emit_epilog(struct pp_jit_emitter *emitter, const struct prolog_plan *plan) {
    if (plan->frame) {
        // A non-epilog instruction at the return address, so that an unwind from there uses the
        // unwind codes and not the epilog's form: xor eax, eax (31 C0).
        pp_jit_xor_r32(emitter, PP_JIT_RAX, PP_JIT_RAX);
        // lea rsp, [rbp + 0x10] (48 8D 65 10), the documented epilog form with a frame pointer.
        pp_jit_lea(emitter, PP_JIT_RSP, PP_JIT_RBP,
                   (int32_t)plan->allocation - UNWIND_FRAME_OFFSET);
    } else {
        if (plan->save_xmm6) {
            pp_jit_movaps_load(emitter, UNWIND_XMM, PP_JIT_RSP, UNWIND_XMM_SLOT); // 0F 28 74 24 20
        }
        pp_jit_add_rsp(emitter, plan->allocation); // 48 83 C4 ib
    }
    for (size_t index = plan->push_count; index > 0U; index--) {
        pp_jit_pop(emitter, plan->pushes[index - 1U]); // 58+rd, 41 58+rd
    }
    pp_jit_ret(emitter);
}

static const enum pp_jit_register k_pushes_a[] = {
    PP_JIT_RBX, PP_JIT_RSI, PP_JIT_RDI, PP_JIT_R12, PP_JIT_R13, PP_JIT_R14, PP_JIT_R15,
};
static const enum pp_jit_register k_pushes_b[] = {
    PP_JIT_RBP, PP_JIT_RBX, PP_JIT_RSI, PP_JIT_RDI, PP_JIT_R12,
};
static const enum pp_jit_register k_pushes_c0[] = {
    PP_JIT_RBX, PP_JIT_RBP, PP_JIT_RSI, PP_JIT_RDI, PP_JIT_R12, PP_JIT_R13, PP_JIT_R14, PP_JIT_R15,
};

static const struct prolog_plan k_prologs[UNWIND_FUNCTIONS] = {
    {k_pushes_a, sizeof k_pushes_a / sizeof k_pushes_a[0], 0x40U, true, false},
    {k_pushes_b, sizeof k_pushes_b / sizeof k_pushes_b[0], 0x30U, false, true},
    {k_pushes_c0, sizeof k_pushes_c0 / sizeof k_pushes_c0[0], 0x38U, true, false},
};

static const struct body_plan k_bodies[UNWIND_FUNCTIONS] = {
    {0, 8, g_pattern, false},
    {0, 8, g_pattern, true},
    {16, 24, q_pattern, false},
};

__attribute__((noinline)) static int jit_unwind_observer(EXCEPTION_RECORD *record, void *frame,
                                                         CONTEXT *context, void *dispatcher);

// Writes the three functions and the handler stub, records their prologues and ends, and writes
// the unwind data and the table.
static bool emit_region(struct pp_jit_env *env, struct unwind_region *region,
                        const struct unwind_block *block) {
    struct pp_jit_unwind_codes codes[UNWIND_FUNCTIONS];
    struct pp_jit_emitter code;
    pp_jit_emitter_init(&code, region->base, PP_JIT_PAGE);
    for (size_t index = 0U; index < UNWIND_FUNCTIONS; index++) {
        pp_jit_pad_to(&code, k_function_offsets[index]);
        region->prolog[index] = emit_prolog(&code, &codes[index], &k_prologs[index]);
        emit_body(&code, &k_prologs[index], &k_bodies[index]);
        emit_epilog(&code, &k_prologs[index]);
        region->end[index] = pp_jit_mark(&code);
    }
    // The handler stub: jmp qword [rip + 0] (FF 25 00 00 00 00) and the observer's address.
    pp_jit_pad_to(&code, UNWIND_STUB);
    pp_jit_jmp_absolute(&code, (uint64_t)(uintptr_t)&jit_unwind_observer);
    bool fits = (!code.overflow && region->end[FUNCTION_A] <= UNWIND_GAP) != 0;
    for (size_t index = 0U; index < UNWIND_FUNCTIONS; index++) {
        struct pp_jit_emitter data;
        pp_jit_emitter_init(&data, region->base + k_info_offsets[index], UNWIND_INFO_SIZE);
        const struct prolog_plan *plan = &k_prologs[index];
        const unsigned flags = index == FUNCTION_C0 ? PP_JIT_UNW_FLAG_UHANDLER : 0U;
        unsigned frame_register = 0U;
        unsigned frame_offset = 0U;
        if (plan->frame) {
            frame_register = PP_JIT_RBP;
            frame_offset = UNWIND_FRAME_OFFSET / 16U;
        }
        pp_jit_unwind_info(&data, region->prolog[index], frame_register, frame_offset, flags,
                           &codes[index]);
        if (index == FUNCTION_C0) {
            // The handler's RVA and its data: the address of the block, which the observer reads.
            pp_jit_u32(&data, UNWIND_STUB);
            pp_jit_u64(&data, (uint64_t)(uintptr_t)block);
        }
        fits = (fits && !data.overflow) != 0;
        region->table[index].begin = k_function_offsets[index];
        region->table[index].end = (uint32_t)region->end[index];
        region->table[index].unwind = k_info_offsets[index];
    }
    if (!fits) {
        pp_jit_fail(env, "the generated functions or their unwind data did not fit their places");
    }
    return fits;
}

static bool protect_region(struct pp_jit_env *env, uint8_t *base) {
    DWORD old = 0U;
    if (VirtualProtect(base, PP_JIT_PAGE, PAGE_EXECUTE_READ, &old) == FALSE ||
        VirtualProtect(base + PP_JIT_PAGE, PP_JIT_PAGE, PAGE_READONLY, &old) == FALSE) {
        pp_jit_fail(env, "VirtualProtect of the region failed with error %lu",
                    (unsigned long)GetLastError());
        return false;
    }
    return true;
}

static bool build_region(struct pp_jit_env *env, struct unwind_region *region,
                         const struct unwind_block *block) {
    memset(region, 0, sizeof *region);
    region->base = VirtualAlloc(NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (region->base == NULL) {
        pp_jit_fail(env, "VirtualAlloc of 64 KiB of PAGE_READWRITE memory failed with error %lu",
                    (unsigned long)GetLastError());
        return false;
    }
    region->table = (struct runtime_function *)(region->base + UNWIND_TABLE);
    pp_jit_guard_add_range(env->name, region->base, UNWIND_RANGE);
    return (emit_region(env, region, block) && protect_region(env, region->base)) != 0;
}

static void release_region(struct pp_jit_env *env, struct unwind_region *region) {
    if (region->base != NULL && VirtualFree(region->base, 0U, MEM_RELEASE) == FALSE) {
        pp_jit_fail(env, "VirtualFree of the region failed with error %lu",
                    (unsigned long)GetLastError());
    }
    region->base = NULL;
}

// ---------------------------------------------------------------------------------------------
// The API.

static bool resolve(struct pp_jit_env *env, HMODULE ntdll, const char *name, void *function,
                    size_t size) {
    FARPROC address = ntdll != NULL ? GetProcAddress(ntdll, name) : NULL;
    if (address == NULL || size != sizeof address) {
        pp_jit_fail(env, "ntdll has no export %s", name);
        return false;
    }
    memcpy(function, (const void *)&address, size);
    return true;
}

// The calls that every form needs.
static bool resolve_common(struct pp_jit_env *env, HMODULE ntdll, struct unwind_api *api) {
    memset(api, 0, sizeof *api);
    return (resolve(env, ntdll, "RtlLookupFunctionEntry", (void *)&api->lookup,
                    sizeof api->lookup) &&
            resolve(env, ntdll, "RtlVirtualUnwind", (void *)&api->unwind, sizeof api->unwind) &&
            resolve(env, ntdll, "RtlCaptureContext", (void *)&api->capture, sizeof api->capture)) !=
           0;
}

static HMODULE ntdll_module(void) { return GetModuleHandleW(L"ntdll.dll"); }

// ---------------------------------------------------------------------------------------------
// The lookup view.

static bool entry_matches(const struct runtime_function *entry,
                          const struct runtime_function *expected) {
    return (entry == expected ||
            (entry != NULL && entry->begin == expected->begin && entry->end == expected->end &&
             entry->unwind == expected->unwind)) != 0;
}

// Looks up each function at the end of its prologue: the first found ones must give their entry
// and the region's base, the others nothing; and the int3 gap after G_A must give nothing.
static void lookup_view(struct pp_jit_env *env, const struct unwind_api *api,
                        const struct unwind_region *region, size_t found, const char *when) {
    pp_jit_guard_stage("the lookup %s", when);
    const uint64_t base = (uint64_t)(uintptr_t)region->base;
    for (size_t index = 0U; index < UNWIND_FUNCTIONS; index++) {
        DWORD64 image_base = 0U;
        const struct runtime_function *entry = api->lookup(
            base + k_function_offsets[index] + region->prolog[index], &image_base, NULL);
        if (index >= found) {
            if (entry != NULL) {
                pp_jit_fail(env, "lookup %s: %s has an entry, but it lies beyond the table's count",
                            when, k_function_names[index]);
            }
        } else if (!entry_matches(entry, &region->table[index]) || image_base != base) {
            pp_jit_fail(env, "lookup %s: %s gives %s and %s", when, k_function_names[index],
                        entry == NULL ? "no entry" : "an entry",
                        image_base == base ? "the region's base" : "another base");
        }
    }
    DWORD64 image_base = 0U;
    if (api->lookup(base + UNWIND_GAP, &image_base, NULL) != NULL) {
        pp_jit_fail(env, "lookup %s: the int3 gap at +0x%x gives an entry", when, UNWIND_GAP);
    }
}

// After a table is removed, G_A has no entry.
static void lookup_gone(struct pp_jit_env *env, const struct unwind_api *api,
                        const struct unwind_region *region) {
    pp_jit_guard_stage("the lookup after the removal");
    DWORD64 image_base = 0U;
    const uint64_t base = (uint64_t)(uintptr_t)region->base;
    if (api->lookup(base + region->prolog[FUNCTION_A], &image_base, NULL) != NULL) {
        pp_jit_fail(env, "lookup after the removal: G_A still has an entry");
    }
}

// ---------------------------------------------------------------------------------------------
// The walk view.

// Called by G through [rcx+8]: captures its own context and unwinds frame by frame. Before the
// step that leaves G it keeps the context as in_g, and after it as in_caller.
__attribute__((noinline)) static void jit_walk(struct unwind_block *block) {
    const struct unwind_api *api = block->api;
    CONTEXT context;
    memset(&context, 0, sizeof context);
    api->capture(&context);
    block->walked = true;
    for (unsigned step = 0U; step < UNWIND_WALK_STEPS; step++) {
        DWORD64 image_base = 0U;
        void *entry = api->lookup(context.Rip, &image_base, NULL);
        if (entry == NULL) {
            // A leaf function: its return address is at RSP.
            context.Rip = slot_value(context.Rsp);
            context.Rsp += 8U;
            continue;
        }
        const bool in_g = (context.Rip >= block->g_begin && context.Rip < block->g_end) != 0;
        if (in_g) {
            block->in_g = context;
        }
        void *handler_data = NULL;
        DWORD64 frame = 0U;
        (void)api->unwind(0U, image_base, context.Rip, entry, &context, &handler_data, &frame,
                          NULL);
        if (in_g) {
            block->in_caller = context;
            block->reached = true;
            memcpy(block->g_frame, pp_jit_pointer(block->g_rsp), sizeof block->g_frame);
            return;
        }
    }
}

// The C caller of G in the walk. The volatile store after the call keeps the call from becoming
// a tail call, so that this frame is there for the walk to reach.
__attribute__((noinline)) static uint32_t jit_walk_caller(struct unwind_block *block,
                                                          block_function function) {
    volatile uint32_t result = function(block);
    return result;
}

// Where G saved each register, from the RSP that it recorded after its prologue.
struct saved_slot {
    enum pp_jit_register reg;
    uint32_t offset;
};

static const struct saved_slot k_slots_a[] = {
    {PP_JIT_R15, 0x40U}, {PP_JIT_R14, 0x48U}, {PP_JIT_R13, 0x50U}, {PP_JIT_R12, 0x58U},
    {PP_JIT_RDI, 0x60U}, {PP_JIT_RSI, 0x68U}, {PP_JIT_RBX, 0x70U},
};

static const struct saved_slot k_slots_b[] = {
    {PP_JIT_R12, 0x30U}, {PP_JIT_RDI, 0x38U}, {PP_JIT_RSI, 0x40U},
    {PP_JIT_RBX, 0x48U}, {PP_JIT_RBP, 0x50U},
};

// What the walk through G must show: G's slots, the offset of its return address and of the
// caller's RSP from the recorded RSP, and RSP at G's call.
struct walk_plan {
    size_t function;
    const struct saved_slot *slots;
    size_t slot_count;
    uint32_t return_slot;
    uint32_t caller_rsp;
    int32_t rsp_at_call;
};

static const struct walk_plan k_walks[2] = {
    {FUNCTION_A, k_slots_a, sizeof k_slots_a / sizeof k_slots_a[0], 0x78U, 0x80U, 0},
    {
        FUNCTION_B,
        k_slots_b,
        sizeof k_slots_b / sizeof k_slots_b[0],
        0x58U,
        0x60U,
        -(int32_t)UNWIND_DYNAMIC,
    },
};

// A word of G's frame as the walk copied it, at an offset from the recorded RSP.
static uint64_t frame_value(const struct unwind_block *block, uint32_t offset) {
    return offset / 8U < UNWIND_FRAME_WORDS ? block->g_frame[offset / 8U] : 0U;
}

static uint64_t xmm6_half(const CONTEXT *context, unsigned half) {
    return half == 0U ? context->Xmm6.Low : (uint64_t)context->Xmm6.High;
}

// The context in G, at its call of the callback: RSP there, G's patterns in what it loaded, and
// for G_B RBP at the frame.
static void judge_in_g(struct pp_jit_env *env, const struct unwind_block *block,
                       const struct walk_plan *plan, const char *variant) {
    const CONTEXT *context = &block->in_g;
    if (context->Rsp != block->g_rsp + (uint64_t)(int64_t)plan->rsp_at_call) {
        pp_jit_fail(env, "walk through %s: in G, RSP is not where G called the callback", variant);
    }
    for (size_t index = 0U; index < plan->slot_count; index++) {
        const unsigned reg = (unsigned)plan->slots[index].reg;
        const uint64_t want =
            reg == PP_JIT_RBP ? block->g_rsp + UNWIND_FRAME_OFFSET : g_pattern(reg);
        if (pp_jit_context_register(context, reg) != want) {
            pp_jit_fail(env, "walk through %s: in G, %s does not hold %s", variant,
                        k_register_names[reg], reg == PP_JIT_RBP ? "the frame" : "G's pattern");
        }
    }
    if (plan->function == FUNCTION_A && (xmm6_half(context, 0U) != g_pattern(UNWIND_XMM_LOW) ||
                                         xmm6_half(context, 1U) != g_pattern(UNWIND_XMM_HIGH))) {
        pp_jit_fail(env, "walk through %s: in G, XMM6 does not hold G's patterns", variant);
    }
}

// The context in the caller, after the unwind of G: RSP past G's frame, each saved register and
// XMM6 equal to its slot, RIP equal to the return address, in jit_walk_caller. The slots are
// those of the copy that the walk made, because G's frame is gone by now.
static void judge_in_caller(struct pp_jit_env *env, const struct unwind_block *block,
                            const struct walk_plan *plan, const char *variant) {
    const CONTEXT *context = &block->in_caller;
    if (context->Rsp != block->g_rsp + plan->caller_rsp) {
        pp_jit_fail(env, "walk through %s: in the caller, RSP is %s", variant,
                    context->Rsp > block->g_rsp ? "elsewhere above G's frame" : "inside G's frame");
    }
    for (size_t index = 0U; index < plan->slot_count; index++) {
        const unsigned reg = (unsigned)plan->slots[index].reg;
        if (pp_jit_context_register(context, reg) !=
            frame_value(block, plan->slots[index].offset)) {
            pp_jit_fail(env, "walk through %s: in the caller, %s differs from its slot at +0x%x",
                        variant, k_register_names[reg], plan->slots[index].offset);
        }
    }
    if (plan->function == FUNCTION_A &&
        (xmm6_half(context, 0U) != frame_value(block, UNWIND_XMM_SLOT) ||
         xmm6_half(context, 1U) != frame_value(block, UNWIND_XMM_SLOT + 8U))) {
        pp_jit_fail(env, "walk through %s: in the caller, XMM6 differs from its slot", variant);
    }
    const struct unwind_api *api = block->api;
    DWORD64 image_base = 0U;
    const void *found = api->lookup(context->Rip, &image_base, NULL);
    const void *caller = api->lookup((DWORD64)(uintptr_t)&jit_walk_caller, &image_base, NULL);
    if (context->Rip != frame_value(block, plan->return_slot)) {
        pp_jit_fail(env, "walk through %s: in the caller, RIP is not G's return address", variant);
    }
    if (found == NULL || found != caller) {
        pp_jit_fail(env, "walk through %s: in the caller, RIP lies outside the C caller", variant);
    }
}

static void walk_view(struct pp_jit_env *env, const struct unwind_region *region,
                      struct unwind_block *block, const struct walk_plan *plan) {
    const char *variant = k_function_names[plan->function];
    pp_jit_guard_stage("the walk through %s", variant);
    const uint8_t *g = region->base + k_function_offsets[plan->function];
    block->callback = (uint64_t)(uintptr_t)&jit_walk;
    block->g_begin = (uint64_t)(uintptr_t)g;
    block->g_end = (uint64_t)(uintptr_t)(region->base + region->end[plan->function]);
    block->walked = false;
    block->reached = false;
    block_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, g);
    (void)jit_walk_caller(block, function);
    if (!block->walked || !block->reached) {
        const char *what = "G did not call the callback";
        if (block->walked) {
            what = "the walk did not reach G within 16 frames";
        }
        pp_jit_fail(env, "walk through %s: %s", variant, what);
        return;
    }
    judge_in_g(env, block, plan, variant);
    judge_in_caller(env, block, plan, variant);
}

// ---------------------------------------------------------------------------------------------
// The exception view.

// Called by G through [rcx+8] in the exception view.
__attribute__((noinline)) static void jit_raise(struct unwind_block *block) {
    (void)block;
    RaiseException(UNWIND_EXCEPTION, 0U, 0U, NULL);
}

// C0's termination handler, reached through the stub. Its block comes from the handler data that
// follows the handler's RVA in C0's unwind data. It records the context of the unwinding call,
// the context of C0's frame before its own unwind.
__attribute__((noinline)) static int jit_unwind_observer(EXCEPTION_RECORD *record, void *frame,
                                                         CONTEXT *context, void *dispatcher) {
    const struct dispatcher_context *dispatch = dispatcher;
    uint64_t address = 0U;
    memcpy(&address, dispatch->handler_data, sizeof address);
    struct unwind_block *block = pp_jit_pointer(address);
    block->observer_calls++;
    if ((record->ExceptionFlags & UNWIND_UNWINDING) != 0U) {
        block->unwinding_calls++;
        for (unsigned reg = 0U; reg < 16U; reg++) {
            block->observed_registers[reg] = pp_jit_context_register(context, reg);
        }
        block->observed_xmm[0] = xmm6_half(context, 0U);
        block->observed_xmm[1] = xmm6_half(context, 1U);
        block->observed_rip = context->Rip;
        block->observed_frame = (uint64_t)(uintptr_t)frame;
    }
    return UNWIND_CONTINUE_SEARCH;
}

#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wlanguage-extension-token"

// The C caller above C0: a __try block around the call, which catches only the table checks'
// own exception. A volatile canary shows that its frame came back intact.
__attribute__((noinline)) static bool jit_unwind_caller(struct unwind_block *block,
                                                        block_function c0) {
    volatile uint64_t canary = UNWIND_CANARY;
    bool caught = false;
    __try {
        (void)c0(block);
    } __except (_exception_code() == UNWIND_EXCEPTION ? EXCEPTION_EXECUTE_HANDLER
                                                      : EXCEPTION_CONTINUE_SEARCH) {
        caught = true;
    }
    block->canary_kept = canary == UNWIND_CANARY;
    return caught;
}

#pragma clang diagnostic pop

static const enum pp_jit_register k_c0_registers[] = {
    PP_JIT_RBX, PP_JIT_RBP, PP_JIT_RSI, PP_JIT_RDI, PP_JIT_R12, PP_JIT_R13, PP_JIT_R14, PP_JIT_R15,
};

static void judge_observed(struct pp_jit_env *env, const struct unwind_region *region,
                           const struct unwind_block *block, const char *variant) {
    const uint64_t c0 = (uint64_t)(uintptr_t)(region->base + UNWIND_CODE_C0);
    const uint64_t c0_end = (uint64_t)(uintptr_t)(region->base + region->end[FUNCTION_C0]);
    if (block->observed_rip < c0 || block->observed_rip >= c0_end) {
        pp_jit_fail(env, "exception through %s: the handler's RIP lies outside C0", variant);
    }
    if (block->observed_frame != block->c0_rsp) {
        pp_jit_fail(env, "exception through %s: the establisher frame is not C0's RSP", variant);
    }
    for (size_t index = 0U; index < sizeof k_c0_registers / sizeof k_c0_registers[0]; index++) {
        const unsigned reg = (unsigned)k_c0_registers[index];
        if (block->observed_registers[reg] != q_pattern(reg)) {
            pp_jit_fail(env,
                        "exception through %s: in the handler's context, %s does not hold "
                        "C0's pattern",
                        variant, k_register_names[reg]);
        }
    }
    if (block->observed_xmm[0] != q_pattern(UNWIND_XMM_LOW) ||
        block->observed_xmm[1] != q_pattern(UNWIND_XMM_HIGH)) {
        pp_jit_fail(env,
                    "exception through %s: in the handler's context, XMM6 does not hold "
                    "C0's patterns",
                    variant);
    }
}

static void exception_view(struct pp_jit_env *env, const struct unwind_region *region,
                           struct unwind_block *block, size_t function_index) {
    const char *variant = k_function_names[function_index];
    pp_jit_guard_stage("the exception through %s", variant);
    block->callback = (uint64_t)(uintptr_t)&jit_raise;
    block->g_target = (uint64_t)(uintptr_t)(region->base + k_function_offsets[function_index]);
    block->observer_calls = 0U;
    block->unwinding_calls = 0U;
    block->canary_kept = false;
    block_function c0 = NULL;
    pp_jit_function((void *)&c0, sizeof c0, region->base + UNWIND_CODE_C0);
    const bool caught = jit_unwind_caller(block, c0);
    if (!caught) {
        pp_jit_fail(env, "exception through %s: the __except block of the C caller did not run",
                    variant);
    }
    if (!block->canary_kept) {
        pp_jit_fail(env, "exception through %s: the C caller's canary changed", variant);
    }
    if (block->observer_calls != 1U || block->unwinding_calls != 1U) {
        pp_jit_fail(env,
                    "exception through %s: C0's termination handler ran %u times, %u of them "
                    "unwinding, not once",
                    variant, block->observer_calls, block->unwinding_calls);
        return;
    }
    judge_observed(env, region, block, variant);
}

// The walk and then, only when the walk passed, the exception through each of G_A and G_B: an
// exception through unwind data that a walk could not follow would end the program.
static void run_views(struct pp_jit_env *env, const struct unwind_region *region,
                      struct unwind_block *block) {
    for (size_t index = 0U; index < 2U; index++) {
        const unsigned failures = env->run->failures;
        walk_view(env, region, block, &k_walks[index]);
        if (env->run->failures != failures) {
            pp_jit_fail(env, "exception through %s: not run, because the walk through it failed",
                        k_function_names[k_walks[index].function]);
            continue;
        }
        exception_view(env, region, block, k_walks[index].function);
    }
}

// ---------------------------------------------------------------------------------------------
// The three forms.

void pp_jit_table_add(struct pp_jit_env *env) {
    const HMODULE ntdll = ntdll_module();
    struct unwind_api api;
    if (!resolve_common(env, ntdll, &api) ||
        !resolve(env, ntdll, "RtlAddFunctionTable", (void *)&api.add, sizeof api.add) ||
        !resolve(env, ntdll, "RtlDeleteFunctionTable", (void *)&api.remove, sizeof api.remove)) {
        return;
    }
    struct unwind_block block;
    memset(&block, 0, sizeof block);
    block.api = &api;
    struct unwind_region region;
    if (build_region(env, &region, &block)) {
        const DWORD64 base = (DWORD64)(uintptr_t)region.base;
        pp_jit_guard_stage("the registration");
        if (api.add(region.table, UNWIND_FUNCTIONS, base) == FALSE) {
            pp_jit_fail(env, "RtlAddFunctionTable returned FALSE");
        } else {
            lookup_view(env, &api, &region, UNWIND_FUNCTIONS, "after the registration");
            run_views(env, &region, &block);
            pp_jit_guard_stage("the removal");
            if (api.remove(region.table) == FALSE) {
                pp_jit_fail(env, "RtlDeleteFunctionTable returned FALSE");
            } else {
                lookup_gone(env, &api, &region);
            }
        }
    }
    release_region(env, &region);
}

// The callback of table-callback: the entry whose range holds the address, as a one-entry table
// relative to the region's base, or NULL.
static void *jit_table_callback(DWORD64 control_pc, void *context) {
    struct unwind_region *region = context;
    InterlockedIncrement(&region->callback_calls);
    const DWORD64 offset = control_pc - (DWORD64)(uintptr_t)region->base;
    for (size_t index = 0U; index < UNWIND_FUNCTIONS; index++) {
        if (offset >= region->table[index].begin && offset < region->table[index].end) {
            return &region->table[index];
        }
    }
    return NULL;
}

void pp_jit_table_callback(struct pp_jit_env *env) {
    const HMODULE ntdll = ntdll_module();
    struct unwind_api api;
    if (!resolve_common(env, ntdll, &api) ||
        !resolve(env, ntdll, "RtlInstallFunctionTableCallback", (void *)&api.install,
                 sizeof api.install) ||
        !resolve(env, ntdll, "RtlDeleteFunctionTable", (void *)&api.remove, sizeof api.remove)) {
        return;
    }
    struct unwind_block block;
    memset(&block, 0, sizeof block);
    block.api = &api;
    struct unwind_region region;
    if (build_region(env, &region, &block)) {
        const DWORD64 base = (DWORD64)(uintptr_t)region.base;
        // The identifier is the base with its two low bits set, as the call requires.
        pp_jit_guard_stage("the registration");
        if (api.install(base | 3U, base, UNWIND_RANGE, jit_table_callback, &region, NULL) ==
            FALSE) {
            pp_jit_fail(env, "RtlInstallFunctionTableCallback returned FALSE");
        } else {
            const LONG calls = region.callback_calls;
            lookup_view(env, &api, &region, UNWIND_FUNCTIONS, "through the callback");
            if (region.callback_calls == calls) {
                pp_jit_fail(env, "the lookups did not call the callback");
            }
            run_views(env, &region, &block);
            pp_jit_guard_stage("the removal");
            if (api.remove(region.base + 3) == FALSE) {
                pp_jit_fail(env, "RtlDeleteFunctionTable of the callback returned FALSE");
            } else {
                lookup_gone(env, &api, &region);
            }
        }
    }
    release_region(env, &region);
}

static bool resolve_growable(struct pp_jit_env *env, HMODULE ntdll, struct unwind_api *api) {
    return (resolve_common(env, ntdll, api) &&
            resolve(env, ntdll, "RtlAddGrowableFunctionTable", (void *)&api->add_growable,
                    sizeof api->add_growable) &&
            resolve(env, ntdll, "RtlGrowFunctionTable", (void *)&api->grow, sizeof api->grow) &&
            resolve(env, ntdll, "RtlDeleteGrowableFunctionTable", (void *)&api->delete_growable,
                    sizeof api->delete_growable)) != 0;
}

void pp_jit_table_growable(struct pp_jit_env *env) {
    struct unwind_api api;
    if (!resolve_growable(env, ntdll_module(), &api)) {
        return;
    }
    struct unwind_block block;
    memset(&block, 0, sizeof block);
    block.api = &api;
    struct unwind_region region;
    if (build_region(env, &region, &block)) {
        const ULONG_PTR base = (ULONG_PTR)region.base;
        void *table = NULL;
        pp_jit_guard_stage("the registration");
        const DWORD status =
            api.add_growable(&table, region.table, 1U, UNWIND_FUNCTIONS, base, base + UNWIND_RANGE);
        if (status != 0U || table == NULL) {
            pp_jit_fail(env, "RtlAddGrowableFunctionTable returned 0x%08lx", (unsigned long)status);
        } else {
            lookup_view(env, &api, &region, 1U, "with one entry");
            pp_jit_guard_stage("RtlGrowFunctionTable");
            api.grow(table, UNWIND_FUNCTIONS);
            lookup_view(env, &api, &region, UNWIND_FUNCTIONS, "after RtlGrowFunctionTable");
            run_views(env, &region, &block);
            pp_jit_guard_stage("the removal");
            api.delete_growable(table);
            lookup_gone(env, &api, &region);
        }
    }
    release_region(env, &region);
}

#else

// 32-bit Windows has no function tables, and the generated code is x86-64; stage M7.3 decides
// what a 32-bit version of the jit checks covers.
static void needs_m7_3(struct pp_jit_env *env) {
    pp_test_check(env->run, false, "the jit checks have no i686 version before M7.3");
}

void pp_jit_table_add(struct pp_jit_env *env) { needs_m7_3(env); }

void pp_jit_table_callback(struct pp_jit_env *env) { needs_m7_3(env); }

void pp_jit_table_growable(struct pp_jit_env *env) { needs_m7_3(env); }

#endif
