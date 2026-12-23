// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "jit_emit.h"
#include "jit_guard.h"
#ifdef __x86_64__
#include "jit_unwind_check.h"
#endif

// The convention of the generated functions. fastcall passes the first two arguments of an i686
// function in ECX and EDX, as x86-64 passes them in RCX and RDX, so that both targets run the same
// instructions but for the operands of the program's width.
#ifdef __x86_64__
#define JIT_CALL
#else
#define JIT_CALL __attribute__((fastcall))
#endif

// The functions that the checks generate, by their C types: one argument in ECX, none, a result of
// the program's width, a block in RCX, and a block in RCX with a count in RDX.
typedef uint32_t(JIT_CALL *unary_function)(uint32_t argument);
typedef uint32_t (*nullary_function)(void);
typedef uintptr_t (*wide_function)(void);
typedef uint32_t(JIT_CALL *block_function)(void *block);
typedef uint32_t(JIT_CALL *loop_function)(void *block, uintptr_t limit);

// The names of the general registers by their encoding numbers, for failure lines.
#ifdef __x86_64__
static const char *const k_register_names[] = {
    "RAX", "RCX", "RDX", "RBX", "RSP", "RBP", "RSI", "RDI",
    "R8",  "R9",  "R10", "R11", "R12", "R13", "R14", "R15",
};
#else
static const char *const k_register_names[] = {
    "EAX", "ECX", "EDX", "EBX", "ESP", "EBP", "ESI", "EDI",
};
#endif

static unary_function unary_at(const uint8_t *code) {
    unary_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, code);
    return function;
}

static nullary_function nullary_at(const uint8_t *code) {
    nullary_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, code);
    return function;
}

static wide_function wide_at(const uint8_t *code) {
    wide_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, code);
    return function;
}

static block_function block_at(const uint8_t *code) {
    block_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, code);
    return function;
}

static loop_function loop_at(const uint8_t *code) {
    loop_function function = NULL;
    pp_jit_function((void *)&function, sizeof function, code);
    return function;
}

// The absolute address of a byte, for generated code that names it.
static uint64_t address_of(const uint8_t *byte) { return (uint64_t)(uintptr_t)byte; }

// VirtualAlloc with a failure line that says what the memory was for.
static uint8_t *allocate(struct pp_jit_env *env, uint8_t *address, SIZE_T size, DWORD type,
                         DWORD protection, const char *what) {
    uint8_t *memory = VirtualAlloc(address, size, type, protection);
    if (memory == NULL) {
        pp_jit_fail(env, "VirtualAlloc of %s failed with error %lu", what,
                    (unsigned long)GetLastError());
    }
    return memory;
}

static void release(struct pp_jit_env *env, uint8_t *memory) {
    if (memory != NULL && VirtualFree(memory, 0U, MEM_RELEASE) == FALSE) {
        pp_jit_fail(env, "VirtualFree of the check's memory failed with error %lu",
                    (unsigned long)GetLastError());
    }
}

// Whether the emitter wrote everything; a failure line otherwise.
static bool emitted(struct pp_jit_env *env, const struct pp_jit_emitter *emitter,
                    const char *what) {
    if (emitter->overflow) {
        pp_jit_fail(env, "the generated %s did not fit its place or did not reach its target",
                    what);
        return false;
    }
    return true;
}

static bool flush(struct pp_jit_env *env, const uint8_t *code, unsigned round) {
    if (FlushInstructionCache(GetCurrentProcess(), code, 16U) == FALSE) {
        pp_jit_fail(env, "round %u: FlushInstructionCache failed with error %lu", round,
                    (unsigned long)GetLastError());
        return false;
    }
    return true;
}

// ---------------------------------------------------------------------------------------------
// patch-flush, patch-noflush and protect-cycle: F(a) = imm32 + a, with the immediate patched.

#define PATCH_WARM_CALLS 10000U
#define PATCH_STEP 0x101U
#define PROTECT_WARM_CALLS 1000U
#define PROTECT_ROUNDS 200U
#define PROTECT_CALLS 10U
#define PROTECT_FIRST 0x3000U

// Writes F and returns the offset of its immediate.
static size_t write_add_function(struct pp_jit_emitter *emitter, uint32_t value) {
    const size_t immediate = pp_jit_mov_r32_imm32(emitter, PP_JIT_RAX, value); // B8 id
    pp_jit_add_r32(emitter, PP_JIT_RAX, PP_JIT_RCX); // 01 C8: add eax, ecx
    pp_jit_ret(emitter);                             // C3
    return immediate;
}

static bool warm_up(struct pp_jit_env *env, unary_function function, uint32_t value,
                    unsigned calls) {
    for (uint32_t call = 0U; call < calls; call++) {
        const uint32_t got = function(call);
        if (got != call + value) {
            pp_jit_fail(env, "warm-up call %u: returned 0x%x, not 0x%x", call, got, call + value);
            return false;
        }
    }
    return true;
}

// The calls after a patch: one with the argument 7, then calls more with 1, 2 and so on, each of
// which must see the new immediate.
static bool check_calls(struct pp_jit_env *env, unary_function function, unsigned round,
                        uint32_t before, uint32_t after, unsigned calls) {
    for (unsigned call = 0U; call <= calls; call++) {
        const uint32_t argument = call == 0U ? 7U : call;
        const uint32_t got = function(argument);
        if (got != argument + after) {
            pp_jit_fail(env,
                        "round %u, call %u: returned 0x%x, the patched value gives 0x%x; the "
                        "value before the patch gives 0x%x",
                        round, call, got, argument + after, argument + before);
            return false;
        }
    }
    return true;
}

struct patch_plan {
    uint32_t first;
    unsigned rounds;
    unsigned calls;
    bool flush;
};

static void run_patch(struct pp_jit_env *env, const struct patch_plan *plan) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    const size_t immediate = write_add_function(&emitter, plan->first);
    if (emitted(env, &emitter, "function")) {
        unary_function function = unary_at(code);
        uint32_t current = plan->first;
        pp_jit_guard_stage("the warm-up");
        bool passed = warm_up(env, function, current, PATCH_WARM_CALLS);
        for (unsigned round = 1U; passed && round <= plan->rounds; round++) {
            pp_jit_guard_stage("round %u", round);
            const uint32_t next = plan->first + (round * PATCH_STEP);
            memcpy(code + immediate, &next, sizeof next);
            passed = ((!plan->flush || flush(env, code, round)) &&
                      check_calls(env, function, round, current, next, plan->calls)) != 0;
            current = next;
        }
    }
    release(env, code);
}

static void check_patch_flush(struct pp_jit_env *env) {
    const struct patch_plan plan = {0x1000U, 100U, 100U, true};
    run_patch(env, &plan);
}

// More rounds than the 1024 trapped writes after which FEX stops watching a host page and has the
// code check itself instead, so that both ways run, and the switch between them.
static void check_patch_noflush(struct pp_jit_env *env) {
    const struct patch_plan plan = {0x2000U, 3000U, 10U, false};
    run_patch(env, &plan);
}

static const char *protection_name(DWORD protection) {
    return protection == PAGE_EXECUTE_READ ? "PAGE_EXECUTE_READ" : "PAGE_READWRITE";
}

static bool protect(struct pp_jit_env *env, uint8_t *page, DWORD protection, DWORD expected_old,
                    unsigned round) {
    DWORD old = 0U;
    if (VirtualProtect(page, PP_JIT_PAGE, protection, &old) == FALSE) {
        pp_jit_fail(env, "round %u: VirtualProtect to %s failed with error %lu", round,
                    protection_name(protection), (unsigned long)GetLastError());
        return false;
    }
    if (old != expected_old) {
        pp_jit_fail(env, "round %u: VirtualProtect to %s reported the old protection 0x%lx, not %s",
                    round, protection_name(protection), (unsigned long)old,
                    protection_name(expected_old));
        return false;
    }
    return true;
}

static bool reports_execute_read(struct pp_jit_env *env, const uint8_t *page) {
    MEMORY_BASIC_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (VirtualQuery(page, &information, sizeof information) == 0U ||
        information.Protect != PAGE_EXECUTE_READ) {
        pp_jit_fail(env, "VirtualQuery reports the protection 0x%lx, not PAGE_EXECUTE_READ",
                    (unsigned long)information.Protect);
        return false;
    }
    return true;
}

static void check_protect_cycle(struct pp_jit_env *env) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE,
                             "64 KiB of PAGE_READWRITE memory");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    const size_t immediate = write_add_function(&emitter, PROTECT_FIRST);
    unary_function function = unary_at(code);
    uint32_t current = PROTECT_FIRST;
    pp_jit_guard_stage("the warm-up");
    bool passed = (emitted(env, &emitter, "function") &&
                   protect(env, code, PAGE_EXECUTE_READ, PAGE_READWRITE, 0U) &&
                   reports_execute_read(env, code) &&
                   warm_up(env, function, current, PROTECT_WARM_CALLS)) != 0;
    for (unsigned round = 1U; passed && round <= PROTECT_ROUNDS; round++) {
        pp_jit_guard_stage("round %u", round);
        const uint32_t next = PROTECT_FIRST + (round * PATCH_STEP);
        passed = protect(env, code, PAGE_READWRITE, PAGE_EXECUTE_READ, round);
        if (passed) {
            memcpy(code + immediate, &next, sizeof next);
            passed = (protect(env, code, PAGE_EXECUTE_READ, PAGE_READWRITE, round) &&
                      check_calls(env, function, round, current, next, PROTECT_CALLS)) != 0;
        }
        current = next;
    }
    release(env, code);
}

// ---------------------------------------------------------------------------------------------
// patch-call: a rel32 call and a call through a pointer slot, retargeted between A and B.

#define CALL_REL32 0x008U
// D starts so that its rel32, after a sub of 4 bytes, or of 3 in i686, and the opcode of the call,
// is 4-byte aligned.
#ifdef __x86_64__
#define CALL_CALLER_D 0x003U
#else
#define CALL_CALLER_D 0x004U
#endif
#define CALL_CALLER_E 0x040U
#define CALL_TARGET_A 0x100U
#define CALL_TARGET_B 0x140U
#define CALL_SLOT 0x1000U
#define CALL_VALUE_A 0xA1U
#define CALL_VALUE_B 0xB2U
#define CALL_FRAME 0x28U
#define CALL_WARM_CALLS 1000U
#define CALL_ROUNDS 100U
#define CALL_CALLS 10U

static bool write_call_code(struct pp_jit_env *env, uint8_t *code) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    // D: sub rsp, 0x28 (48 83 EC 28); call rel32 A (E8 cd, its rel32 4-byte aligned at 0x008);
    // add rsp, 0x28 (48 83 C4 28); ret. An i686 program has no 48 in them.
    pp_jit_pad_to(&emitter, CALL_CALLER_D);
    pp_jit_sub_rsp(&emitter, CALL_FRAME);
    const size_t rel32 = pp_jit_call_rel32(&emitter, address_of(code + CALL_TARGET_A));
    pp_jit_add_rsp(&emitter, CALL_FRAME);
    pp_jit_ret(&emitter);
    // E: the same around a call through the pointer in the slot at 0x1000 (FF 15 cd).
    pp_jit_pad_to(&emitter, CALL_CALLER_E);
    pp_jit_sub_rsp(&emitter, CALL_FRAME);
    pp_jit_call_slot(&emitter, address_of(code + CALL_SLOT));
    pp_jit_add_rsp(&emitter, CALL_FRAME);
    pp_jit_ret(&emitter);
    // A and B: mov eax, imm32 (B8 id); ret.
    pp_jit_pad_to(&emitter, CALL_TARGET_A);
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, CALL_VALUE_A);
    pp_jit_ret(&emitter);
    pp_jit_pad_to(&emitter, CALL_TARGET_B);
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, CALL_VALUE_B);
    pp_jit_ret(&emitter);
    if (rel32 != CALL_REL32) {
        emitter.overflow = true;
    }
    return emitted(env, &emitter, "callers and targets");
}

// Points a caller at a target, with one aligned store: the rel32 of D, or the slot of E.
static void point_rel32(uint8_t *code, size_t target) {
    const int32_t rel32 = (int32_t)target - (int32_t)(CALL_REL32 + 4U);
    InterlockedExchange((volatile LONG *)(code + CALL_REL32), (LONG)rel32);
}

static void point_slot(uint8_t *code, size_t target) {
    InterlockedExchangePointer((void *volatile *)(code + CALL_SLOT), code + target);
}

struct call_form {
    const char *name;
    size_t caller;
    void (*point)(uint8_t *code, size_t target);
};

static uint32_t target_value(size_t target) {
    return target == CALL_TARGET_A ? CALL_VALUE_A : CALL_VALUE_B;
}

static bool run_call_form(struct pp_jit_env *env, uint8_t *code, const struct call_form *form) {
    pp_jit_guard_stage("the %s, warm-up", form->name);
    form->point(code, CALL_TARGET_A);
    const nullary_function function = nullary_at(code + form->caller);
    for (unsigned call = 0U; call < CALL_WARM_CALLS; call++) {
        const uint32_t got = function();
        if (got != CALL_VALUE_A) {
            pp_jit_fail(env, "the %s, warm-up call %u: returned 0x%x, not 0x%x", form->name, call,
                        got, CALL_VALUE_A);
            return false;
        }
    }
    size_t old = CALL_TARGET_A;
    for (unsigned round = 1U; round <= CALL_ROUNDS; round++) {
        pp_jit_guard_stage("the %s, round %u", form->name, round);
        const size_t target = (round % 2U) != 0U ? CALL_TARGET_B : CALL_TARGET_A;
        form->point(code, target);
        for (unsigned call = 0U; call < CALL_CALLS; call++) {
            const uint32_t got = function();
            if (got != target_value(target)) {
                pp_jit_fail(env,
                            "the %s, round %u, call %u: returned 0x%x; the new target returns "
                            "0x%x, the old one 0x%x",
                            form->name, round, call, got, target_value(target), target_value(old));
                return false;
            }
        }
        old = target;
    }
    return true;
}

static void check_patch_call(struct pp_jit_env *env) {
    uint8_t *code =
        allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE, PAGE_NOACCESS, "a reservation of 64 KiB");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    if (allocate(env, code, PP_JIT_PAGE, MEM_COMMIT, PAGE_EXECUTE_READWRITE, "the code page") !=
            NULL &&
        allocate(env, code + CALL_SLOT, PP_JIT_PAGE, MEM_COMMIT, PAGE_READWRITE,
                 "the page of the slot") != NULL &&
        write_call_code(env, code)) {
        const struct call_form rel32 = {"rel32 call", CALL_CALLER_D, point_rel32};
        const struct call_form slot = {"call through the pointer slot", CALL_CALLER_E, point_slot};
        (void)run_call_form(env, code, &rel32);
        (void)run_call_form(env, code, &slot);
    }
    release(env, code);
}

// ---------------------------------------------------------------------------------------------
// page-span: mov rax, imm64 from page0+0xFFC across into page 1, patched on page 1 only. In an i686
// program it is mov eax, imm32 from page0+0xFFD.

// REX.W B8+rd or B8+rd, which stands with the first two bytes of the immediate on page 0.
#ifdef __x86_64__
static const uint8_t k_span_opcode[] = {0x48U, 0xB8U};
#else
static const uint8_t k_span_opcode[] = {0xB8U};
#endif

#define SPAN_START (PP_JIT_PAGE - sizeof k_span_opcode - 2U)
#define SPAN_WARM_CALLS 1000U
#define SPAN_ROUNDS 100U
#define SPAN_CALLS 10U

// The value of a round: 0x5AA5 in bits 0-15, which stay on page 0, and the round in the rest.
static uintptr_t span_value(unsigned round) {
    return (uintptr_t)(0x5AA5U | ((((uint64_t)round + 1U) * 0x000100010001ULL) << 16U));
}

static bool page_size_is_4096(struct pp_jit_env *env) {
    SYSTEM_INFO information;
    memset(&information, 0, sizeof information);
    GetSystemInfo(&information);
    if (information.dwPageSize != PP_JIT_PAGE) {
        pp_jit_fail(env, "the page size is %lu bytes, not 4096",
                    (unsigned long)information.dwPageSize);
        return false;
    }
    return true;
}

// Writes the start of the instruction on page 0, commits page 1, and writes the rest there.
static bool write_span(struct pp_jit_env *env, uint8_t *region) {
    const uintptr_t value = span_value(0U);
    uint8_t bytes[sizeof value];
    memcpy(bytes, &value, sizeof bytes);
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, region + SPAN_START, PP_JIT_PAGE - SPAN_START);
    pp_jit_bytes(&emitter, k_span_opcode, sizeof k_span_opcode);
    pp_jit_bytes(&emitter, bytes, 2U);
    if (!emitted(env, &emitter, "start of the instruction") ||
        allocate(env, region + PP_JIT_PAGE, PP_JIT_PAGE, MEM_COMMIT, PAGE_EXECUTE_READWRITE,
                 "the second page") == NULL) {
        return false;
    }
    pp_jit_emitter_init(&emitter, region + PP_JIT_PAGE, PP_JIT_PAGE);
    pp_jit_bytes(&emitter, bytes + 2, sizeof bytes - 2U);
    pp_jit_ret(&emitter); // C3
    return emitted(env, &emitter, "end of the instruction");
}

// "the value of round <n>" or the value itself.
static void describe_span(char *buffer, size_t size, uintptr_t got) {
    for (unsigned round = 0U; round <= SPAN_ROUNDS; round++) {
        if (got == span_value(round)) {
            pp_jit_format(buffer, size, "the value of round %u", round);
            return;
        }
    }
    pp_jit_format(buffer, size, "0x%llx", (unsigned long long)got);
}

static bool span_calls(struct pp_jit_env *env, wide_function function, unsigned round,
                       unsigned calls) {
    for (unsigned call = 0U; call < calls; call++) {
        const uintptr_t got = function();
        if (got != span_value(round)) {
            char seen[64];
            describe_span(seen, sizeof seen, got);
            pp_jit_fail(env, "round %u, call %u: returned %s", round, call, seen);
            return false;
        }
    }
    return true;
}

static void check_page_span(struct pp_jit_env *env) {
    if (!page_size_is_4096(env)) {
        return;
    }
    uint8_t *region =
        allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE, PAGE_NOACCESS, "a reservation of 64 KiB");
    if (region == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, region, PP_JIT_GRANULE);
    const wide_function function = wide_at(region + SPAN_START);
    pp_jit_guard_stage("the warm-up");
    bool passed = (allocate(env, region, PP_JIT_PAGE, MEM_COMMIT, PAGE_EXECUTE_READWRITE,
                            "the first page") != NULL &&
                   write_span(env, region) && span_calls(env, function, 0U, SPAN_WARM_CALLS)) != 0;
    for (unsigned round = 1U; passed && round <= SPAN_ROUNDS; round++) {
        pp_jit_guard_stage("round %u", round);
        const uintptr_t value = span_value(round);
        memcpy(region + PP_JIT_PAGE, (const uint8_t *)&value + 2, sizeof value - 2U);
        passed = span_calls(env, function, round, SPAN_CALLS + 1U);
    }
    release(env, region);
}

// ---------------------------------------------------------------------------------------------
// exec-fault and span-fault: instruction fetches that must fault, recovered by a hook.

#define FETCH_RETURN 0x0E0E0E0EU
#define FETCH_EXECUTE 8U

// What the hook saw of the access violation of one fetch, within [low, high).
struct fetch_watch {
    uintptr_t low;
    uintptr_t high;
    LONG seen;
    DWORD code;
    DWORD parameters;
    uint64_t information[2];
    uint64_t address;
    uint64_t pc;
};

// Records the fault and simulates a return from the function that could not run: the instruction
// pointer takes the return address on the stack, the stack pointer moves past it and EAX holds
// FETCH_RETURN.
static LONG fetch_hook(void *exception, void *context) {
    EXCEPTION_POINTERS *pointers = exception;
    struct fetch_watch *watch = context;
    const EXCEPTION_RECORD *record = pointers->ExceptionRecord;
    const uintptr_t address = (uintptr_t)record->ExceptionAddress;
    if (record->ExceptionCode != EXCEPTION_ACCESS_VIOLATION || address < watch->low ||
        address >= watch->high) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    if (watch->seen != 0) {
        // The simulated return did not take: the guard ends the check with this note.
        pp_jit_guard_note("the fault came again after the handler's simulated return");
        return EXCEPTION_CONTINUE_SEARCH;
    }
    CONTEXT *registers = pointers->ContextRecord;
    watch->seen++;
    watch->code = record->ExceptionCode;
    watch->parameters = record->NumberParameters;
    watch->information[0] = record->NumberParameters > 0U ? record->ExceptionInformation[0] : 0U;
    watch->information[1] = record->NumberParameters > 1U ? record->ExceptionInformation[1] : 0U;
    watch->address = address;
    watch->pc = pp_jit_context_pc(registers);
    const uint64_t stack = pp_jit_context_register(registers, PP_JIT_RSP);
    uintptr_t return_address = 0U;
    memcpy(&return_address, pp_jit_pointer(stack), sizeof return_address);
    pp_jit_context_set_pc(registers, return_address);
    pp_jit_context_set_register(registers, PP_JIT_RSP, stack + sizeof return_address);
    pp_jit_context_set_register(registers, PP_JIT_RAX, FETCH_RETURN);
    return EXCEPTION_CONTINUE_EXECUTION;
}

// "<name>", "+0x<n> from <name>", "-0x<n> from <name>" or "another address".
static void describe_offset(char *buffer, size_t size, uint64_t value, uint64_t origin,
                            const char *name) {
    if (value == origin) {
        pp_jit_format(buffer, size, "%s", name);
    } else if (value > origin && value - origin < PP_JIT_GRANULE) {
        pp_jit_format(buffer, size, "+0x%llx from %s", (unsigned long long)(value - origin), name);
    } else if (value < origin && origin - value < PP_JIT_GRANULE) {
        pp_jit_format(buffer, size, "-0x%llx from %s", (unsigned long long)(origin - value), name);
    } else {
        pp_jit_format(buffer, size, "another address");
    }
}

// One fetch: start is where the call goes and the instruction starts, page the address that the
// access violation must name.
struct fetch_plan {
    const char *what;
    uintptr_t start;
    uintptr_t page;
    const char *page_name;
    uintptr_t high;
};

static void judge_fetch(struct pp_jit_env *env, const struct fetch_plan *plan,
                        const struct fetch_watch *watch, uint32_t result) {
    char text[128];
    if (watch->seen != 1) {
        pp_jit_fail(env, "%s: the handler saw %ld access violations, not 1", plan->what,
                    (long)watch->seen);
        return;
    }
    if (result != FETCH_RETURN) {
        pp_jit_fail(env, "%s: the call returned 0x%x, not the handler's 0x%x", plan->what, result,
                    FETCH_RETURN);
    }
    if (watch->parameters != 2U || watch->information[0] != FETCH_EXECUTE) {
        pp_jit_fail(env,
                    "%s: the access violation has %lu parameters and access kind %llu, not 2 "
                    "and 8 (execute)",
                    plan->what, (unsigned long)watch->parameters,
                    (unsigned long long)watch->information[0]);
    }
    if (watch->information[1] != plan->page) {
        describe_offset(text, sizeof text, watch->information[1], plan->page, plan->page_name);
        pp_jit_fail(env, "%s: the access violation names %s, not %s", plan->what, text,
                    plan->page_name);
    }
    if (watch->address != plan->start || watch->pc != plan->start) {
        describe_offset(text, sizeof text, watch->address, plan->start, "the instruction's start");
        char pc[128];
        describe_offset(pc, sizeof pc, watch->pc, plan->start, "the instruction's start");
        pp_jit_fail(env, "%s: the exception address is %s and " PP_JIT_PC_NAME " is %s", plan->what,
                    text, pc);
    }
}

static void run_fetch(struct pp_jit_env *env, const struct fetch_plan *plan) {
    struct fetch_watch watch;
    memset(&watch, 0, sizeof watch);
    watch.low = plan->start;
    watch.high = plan->high;
    const nullary_function function = nullary_at(pp_jit_pointer(plan->start));
    pp_jit_guard_stage("%s", plan->what);
    pp_jit_guard_set_hook(fetch_hook, &watch);
    const uint32_t result = function();
    pp_jit_guard_clear_hook();
    judge_fetch(env, plan, &watch, result);
}

// Writes mov eax, 1 (B8 01 00 00 00); ret (C3) at code.
static bool write_return_one(struct pp_jit_env *env, uint8_t *code) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, 1U);
    pp_jit_ret(&emitter);
    return emitted(env, &emitter, "function");
}

static void fetch_pages(struct pp_jit_env *env, uint8_t *readwrite, uint8_t *noaccess) {
    DWORD old = 0U;
    if (!write_return_one(env, readwrite) || !write_return_one(env, noaccess)) {
        return;
    }
    if (VirtualProtect(noaccess, PP_JIT_PAGE, PAGE_NOACCESS, &old) == FALSE) {
        pp_jit_fail(env, "VirtualProtect to PAGE_NOACCESS failed with error %lu",
                    (unsigned long)GetLastError());
        return;
    }
    const struct fetch_plan first = {
        "the read-write page", (uintptr_t)readwrite,       (uintptr_t)readwrite,
        "the page start",      (uintptr_t)readwrite + 16U,
    };
    run_fetch(env, &first);
    const struct fetch_plan second = {
        "the no-access page", (uintptr_t)noaccess,       (uintptr_t)noaccess,
        "the page start",     (uintptr_t)noaccess + 16U,
    };
    run_fetch(env, &second);
    // The refused page, once executable, runs: no translation remembers it as refused.
    if (VirtualProtect(readwrite, PP_JIT_PAGE, PAGE_EXECUTE_READ, &old) == FALSE) {
        pp_jit_fail(env, "VirtualProtect to PAGE_EXECUTE_READ failed with error %lu",
                    (unsigned long)GetLastError());
        return;
    }
    pp_jit_guard_stage("the read-write page made PAGE_EXECUTE_READ");
    const uint32_t result = nullary_at(readwrite)();
    if (result != 1U) {
        pp_jit_fail(env, "the read-write page, made PAGE_EXECUTE_READ, returned 0x%x, not 1",
                    result);
    }
}

static void check_exec_fault(struct pp_jit_env *env) {
    uint8_t *readwrite = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                                  PAGE_READWRITE, "64 KiB of PAGE_READWRITE memory");
    uint8_t *noaccess = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                                 PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (readwrite != NULL && noaccess != NULL) {
        pp_jit_guard_add_range("exec-fault read-write", readwrite, PP_JIT_GRANULE);
        pp_jit_guard_add_range("exec-fault no-access", noaccess, PP_JIT_GRANULE);
        fetch_pages(env, readwrite, noaccess);
    }
    release(env, readwrite);
    release(env, noaccess);
}

static void check_span_fault(struct pp_jit_env *env) {
    uint8_t *region =
        allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE, PAGE_NOACCESS, "a reservation of 64 KiB");
    if (region == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, region, PP_JIT_GRANULE);
    if (allocate(env, region, PP_JIT_PAGE, MEM_COMMIT, PAGE_EXECUTE_READWRITE, "the first page") !=
        NULL) {
        // The opcode and two bytes of the immediate of page-span's instruction, whose other bytes
        // would lie on the reserved page.
        static const uint8_t immediate[] = {0x11U, 0x22U};
        memcpy(region + SPAN_START, k_span_opcode, sizeof k_span_opcode);
        memcpy(region + SPAN_START + sizeof k_span_opcode, immediate, sizeof immediate);
        const struct fetch_plan plan = {
            "the instruction across the page boundary",
            (uintptr_t)region + SPAN_START,
            (uintptr_t)region + PP_JIT_PAGE,
            "the start of the reserved page",
            (uintptr_t)region + PP_JIT_PAGE + 16U,
        };
        run_fetch(env, &plan);
    }
    release(env, region);
}

// ---------------------------------------------------------------------------------------------
// cross-thread-flush and cross-thread-noflush: a runner loops on P while the writer patches it.

// The rounds pass FEX's switch from watching a page to code that checks itself, as those of
// patch-noflush do.
#define CROSS_ROUNDS 3000U
#define CROSS_LOOPS_BEFORE 1000
#define CROSS_LIMIT ((uintptr_t)1U << 20U)
// P lies on another page than R, of 4 KiB and of 16 KiB. A translator that drops the code of the
// whole host page of a patch then keeps its translation of R, and with it a direct branch to its
// translation of P, which it has to undo also when R's thread makes it while P is patched.
#define CROSS_PATCHED 0x5003U
#define CROSS_IMMEDIATE 0x5004U
#define CROSS_BLOCK 0x8000U
#define CROSS_EXHAUSTED 0xFFFFFFFFU

// How the runner ended a round.
enum cross_end {
    CROSS_SAW_VALUE = 1,
    CROSS_STALE,
    CROSS_GAVE_UP,
};

// The block that R reads and writes at +0, +8 and +12, and the handshake of the two threads. It
// lies in the check's own memory, at CROSS_BLOCK, which outlives the worker when the guard ends
// it, so that the runner never works on a stack that is gone.
struct cross_block {
    volatile LONG wanted;
    LONG unused;
    volatile LONG counter;
    volatile LONG last;
    loop_function runner;
    HANDLE runner_thread;
    volatile LONG round;
    volatile LONG entered;
    volatile LONG done;
    volatile LONG result;
    volatile LONG end;
    volatile LONG patched;
    volatile LONG stop;
};

_Static_assert(offsetof(struct cross_block, wanted) == 0U, "R compares EAX with [rcx]");
_Static_assert(offsetof(struct cross_block, counter) == 8U, "R counts its loops at [rcx+8]");
_Static_assert(offsetof(struct cross_block, last) == 12U, "R keeps P's last value at [rcx+12]");

static uint32_t cross_value(unsigned round) { return 0x5A000000U | round; }

// R at 0: top: call P; mov [rcx+12], eax; inc dword [rcx+8]; cmp eax, [rcx]; je done; dec rdx;
// jnz top; mov eax, -1; ret; done: ret. P at 0x5003: mov eax, imm32 (the immediate 4-byte
// aligned at 0x5004); ret.
static bool write_cross_code(struct pp_jit_env *env, uint8_t *code) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, CROSS_BLOCK);
    const size_t top = pp_jit_mark(&emitter);
    (void)pp_jit_call_rel32(&emitter, address_of(code + CROSS_PATCHED)); // E8 cd
    pp_jit_store_r32(&emitter, PP_JIT_RCX, 12, PP_JIT_RAX);              // 89 41 0C
    pp_jit_inc_m32(&emitter, PP_JIT_RCX, 8);                             // FF 41 08
    pp_jit_cmp_r32_m32(&emitter, PP_JIT_RAX, PP_JIT_RCX, 0);             // 3B 01
    const size_t to_done = pp_jit_jcc8(&emitter, PP_JIT_CC_E);           // 74 cb
    pp_jit_dec_reg(&emitter, PP_JIT_RDX);                                // 48 FF CA, FF CA
    pp_jit_link8(&emitter, pp_jit_jcc8(&emitter, PP_JIT_CC_NE), top);    // 75 cb
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, CROSS_EXHAUSTED);   // B8 FF FF FF FF
    pp_jit_ret(&emitter);                                                // C3
    pp_jit_link8(&emitter, to_done, pp_jit_mark(&emitter));
    pp_jit_ret(&emitter); // C3
    pp_jit_pad_to(&emitter, CROSS_PATCHED);
    const size_t immediate = pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, cross_value(0U));
    pp_jit_ret(&emitter);
    if (immediate != CROSS_IMMEDIATE) {
        emitter.overflow = true;
    }
    return emitted(env, &emitter, "loop and patched function");
}

static bool runner_ended(const struct cross_block *block) {
    return WaitForSingleObject(block->runner_thread, 0U) == WAIT_OBJECT_0;
}

static bool cross_round_ready(void *context) {
    const struct cross_block *block = context;
    return (block->round != block->done || block->stop != 0) != 0;
}

static bool cross_looping(void *context) {
    const struct cross_block *block = context;
    return (block->entered == block->round && block->counter >= CROSS_LOOPS_BEFORE) != 0;
}

static bool cross_finished(void *context) {
    const struct cross_block *block = context;
    return block->done == block->round;
}

// The runner's round: calls R until it sees the wanted value. The writer stores the patch before
// it sets patched, so a call of R that began after the runner read patched as 1 must see the new
// value at its first call of P; if instead it runs through all of its 2^20 loops on the old
// value, the round is stale. Before the patch the runner yields between calls, and it gives up
// when the writer stops it or has not patched within the handshake bound. Returns what R saw
// last, and stores how the round ended.
static uint32_t cross_run_round(struct cross_block *block) {
    const ULONGLONG entered_at = GetTickCount64();
    for (;;) {
        const bool after_patch = block->patched != 0;
        const uint32_t value = block->runner(block, CROSS_LIMIT);
        if (value != CROSS_EXHAUSTED) {
            block->end = CROSS_SAW_VALUE;
            return value;
        }
        if (after_patch) {
            block->end = CROSS_STALE;
            return (uint32_t)block->last;
        }
        if (block->stop != 0 || GetTickCount64() - entered_at > PP_JIT_HANDSHAKE_MS) {
            block->end = CROSS_GAVE_UP;
            return (uint32_t)block->last;
        }
        (void)SwitchToThread();
    }
}

static unsigned long cross_runner(void *argument) {
    struct cross_block *block = argument;
    while (block->done < (LONG)CROSS_ROUNDS) {
        if (!pp_jit_wait(cross_round_ready, block, PP_JIT_HANDSHAKE_MS, NULL) || block->stop != 0) {
            return 1U;
        }
        const LONG round = block->round;
        pp_jit_guard_stage("the runner's round %ld", (long)round);
        block->counter = 0;
        InterlockedExchange(&block->entered, round);
        block->result = (LONG)cross_run_round(block);
        InterlockedExchange(&block->done, round);
    }
    return 0U;
}

// "the value before the patch, 0x<v>" or "0x<v>".
static void describe_cross(char *buffer, size_t size, uint32_t seen, unsigned round) {
    if (seen == cross_value(round - 1U)) {
        pp_jit_format(buffer, size, "the value before the patch, 0x%x", seen);
    } else {
        pp_jit_format(buffer, size, "0x%x", seen);
    }
}

static bool cross_round(struct pp_jit_env *env, struct cross_block *block, uint8_t *code,
                        unsigned round, bool with_flush) {
    pp_jit_guard_stage("round %u", round);
    const uint32_t value = cross_value(round);
    InterlockedExchange(&block->patched, 0);
    InterlockedExchange(&block->wanted, (LONG)value);
    InterlockedExchange(&block->round, (LONG)round);
    if (!pp_jit_wait(cross_looping, block, PP_JIT_HANDSHAKE_MS, block->runner_thread) ||
        block->entered != (LONG)round) {
        const char *what = "did not loop in the generated code within 30 s";
        if (runner_ended(block)) {
            what = "ended before it looped in the generated code";
        }
        pp_jit_fail(env, "round %u: the runner %s", round, what);
        return false;
    }
    InterlockedExchange((volatile LONG *)(code + CROSS_IMMEDIATE), (LONG)value);
    if (with_flush && !flush(env, code + CROSS_PATCHED, round)) {
        return false;
    }
    InterlockedExchange(&block->patched, 1);
    if (!pp_jit_wait(cross_finished, block, PP_JIT_HANDSHAKE_MS, block->runner_thread) ||
        block->done != (LONG)round) {
        const char *what = "did not finish the round within 30 s";
        if (runner_ended(block)) {
            what = "ended before it finished the round";
        }
        pp_jit_fail(env, "round %u: the runner %s", round, what);
        return false;
    }
    const uint32_t seen = (uint32_t)block->result;
    if (seen != value || block->end != CROSS_SAW_VALUE) {
        char text[64];
        describe_cross(text, sizeof text, seen, round);
        if (block->end == CROSS_STALE) {
            pp_jit_fail(env,
                        "round %u: a run of the loop that began after the patch still saw %s in "
                        "all of its 2^20 calls",
                        round, text);
        } else {
            pp_jit_fail(env, "round %u: the runner gave up before it saw the patch, at %s", round,
                        text);
        }
        return false;
    }
    return true;
}

static void run_cross(struct pp_jit_env *env, uint8_t *code, bool with_flush) {
    void *place = code + CROSS_BLOCK;
    struct cross_block *block = place;
    block->runner = loop_at(code);
    const int slot = pp_jit_guard_start(env, cross_runner, block, &block->stop);
    if (slot < 0) {
        return;
    }
    block->runner_thread = pp_jit_guard_handle(slot);
    bool passed = true;
    for (unsigned round = 1U; passed && round <= CROSS_ROUNDS; round++) {
        passed = cross_round(env, block, code, round, with_flush);
    }
    if (!passed) {
        InterlockedExchange(&block->stop, 1);
    }
    unsigned long exit_code = 0U;
    if (!pp_jit_guard_join(env, slot, PP_JIT_HANDSHAKE_MS, &exit_code)) {
        // The memory stays: the runner may still run in it as long as the program lives.
        pp_jit_fail(env, "the runner did not end within 30 s");
        return;
    }
    if (passed && exit_code != 0U) {
        pp_jit_fail(env, "the runner ended with %lu", exit_code);
    }
    release(env, code);
}

static void check_cross_thread(struct pp_jit_env *env, bool with_flush) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    if (!write_cross_code(env, code)) {
        release(env, code);
        return;
    }
    run_cross(env, code, with_flush);
}

static void check_cross_thread_flush(struct pp_jit_env *env) { check_cross_thread(env, true); }

static void check_cross_thread_noflush(struct pp_jit_env *env) { check_cross_thread(env, false); }

// ---------------------------------------------------------------------------------------------
// fault-context: a null read and a divide by zero with patterned registers, seen by a hook.

#define FAULT_RUNS 10U
#define FAULT_RESULT 0x600DU
#define FAULT_XMM_LOW 16U
#define FAULT_XMM_HIGH 17U
#define FAULT_PATTERNS 18U
#define FAULT_XMM 5U
#define FAULT_SAVED 4U

// The patterned registers in the order of their stores, RAX first, and the nonvolatile ones among
// them, which the function saves and restores. In an i686 program they are all but ESP and the two
// that the code uses, ECX and EDX.
#ifdef __x86_64__
#define FAULT_REGISTERS 9U
static const enum pp_jit_register k_fault_registers[FAULT_REGISTERS] = {
    PP_JIT_RAX, PP_JIT_R8,  PP_JIT_R9,  PP_JIT_R10, PP_JIT_R11,
    PP_JIT_R12, PP_JIT_R13, PP_JIT_R14, PP_JIT_R15,
};
static const enum pp_jit_register k_fault_saved[FAULT_SAVED] = {
    PP_JIT_R12,
    PP_JIT_R13,
    PP_JIT_R14,
    PP_JIT_R15,
};
#else
#define FAULT_REGISTERS 5U
static const enum pp_jit_register k_fault_registers[FAULT_REGISTERS] = {
    PP_JIT_RAX, PP_JIT_RBX, PP_JIT_RBP, PP_JIT_RSI, PP_JIT_RDI,
};
static const enum pp_jit_register k_fault_saved[FAULT_SAVED] = {
    PP_JIT_RBX,
    PP_JIT_RBP,
    PP_JIT_RSI,
    PP_JIT_RDI,
};
#endif

static uint64_t fault_pattern(unsigned number) {
    return 0x0F1E2D3C4B5A6978ULL + ((uint64_t)number * 0x0101010101010101ULL);
}

// The pattern of a general register: as much of it as the register holds.
static uintptr_t register_pattern(enum pp_jit_register reg) {
    return (uintptr_t)fault_pattern((unsigned)reg);
}

// The block in RCX: a zero divisor at +0x40, the stored registers at +0x48 and XMM5 at +0xA0.
struct fault_block {
    uint64_t unused[8];
    uint64_t divisor;
    uintptr_t stored[FAULT_REGISTERS];
    uint8_t gap[0x58U - (FAULT_REGISTERS * sizeof(uintptr_t))];
    uint64_t stored_xmm[2];
};

_Static_assert(offsetof(struct fault_block, divisor) == 0x40U, "the divisor is at [rcx+0x40]");
_Static_assert(offsetof(struct fault_block, stored) == 0x48U, "the stores start at [rcx+0x48]");
_Static_assert(offsetof(struct fault_block, stored_xmm) == 0xA0U, "XMM5 goes to [rcx+0xA0]");

// What the hook saw of one fault.
struct fault_record {
    LONG seen;
    DWORD code;
    DWORD parameters;
    uint64_t information[2];
    uint64_t address;
    uint64_t pc;
    uint64_t rcx;
    uint64_t rdx;
    uint64_t registers[FAULT_REGISTERS];
    uint64_t xmm[2];
};

struct fault_watch {
    uintptr_t function;
    size_t offset[2];
    size_t length[2];
    DWORD code[2];
    struct fault_record record[2];
};

static void load_xmm(struct pp_jit_emitter *emitter, unsigned xmm, uint64_t low, uint64_t high) {
#ifdef __x86_64__
    (void)pp_jit_mov_reg_imm(emitter, PP_JIT_RAX, low); // REX.W B8 io
    pp_jit_movq_xmm_r64(emitter, xmm, PP_JIT_RAX);      // 66 REX.W 0F 6E /r
    (void)pp_jit_mov_reg_imm(emitter, PP_JIT_RAX, high);
    pp_jit_movq_xmm_r64(emitter, 0U, PP_JIT_RAX);
    pp_jit_punpcklqdq(emitter, xmm, 0U); // 66 0F 6C /r: the high half from XMM0
#else
    pp_jit_push_imm32(emitter, (uint32_t)(high >> 32U)); // 68 id
    pp_jit_push_imm32(emitter, (uint32_t)high);
    pp_jit_push_imm32(emitter, (uint32_t)(low >> 32U));
    pp_jit_push_imm32(emitter, (uint32_t)low);
    pp_jit_movdqu_load(emitter, xmm, PP_JIT_RSP, 0); // F3 0F 6F /r: movdqu xmm, [esp]
    pp_jit_add_rsp(emitter, 16U);                    // 83 C4 10
#endif
}

static bool write_fault_code(struct pp_jit_env *env, uint8_t *code, struct fault_watch *watch) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    for (size_t index = 0U; index < FAULT_SAVED; index++) {
        pp_jit_push(&emitter, k_fault_saved[index]); // 41 54 to 41 57; 53, 55, 56 and 57 in i686
    }
    load_xmm(&emitter, FAULT_XMM, fault_pattern(FAULT_XMM_LOW), fault_pattern(FAULT_XMM_HIGH));
    for (size_t index = FAULT_REGISTERS; index > 0U; index--) {
        const enum pp_jit_register reg = k_fault_registers[index - 1U];
        (void)pp_jit_mov_reg_imm(&emitter, reg, register_pattern(reg));
    }
    pp_jit_xor_r32(&emitter, PP_JIT_RDX, PP_JIT_RDX); // 31 D2: xor edx, edx
    watch->offset[0] = pp_jit_mark(&emitter);
    pp_jit_load_reg(&emitter, PP_JIT_RAX, PP_JIT_RDX, 0); // 48 8B 02: mov rax, [rdx]
    watch->offset[1] = pp_jit_mark(&emitter);
    pp_jit_div_mem(&emitter, PP_JIT_RCX, 0x40); // 48 F7 71 40: div qword [rcx+0x40]
    watch->length[0] = watch->offset[1] - watch->offset[0];
    watch->length[1] = pp_jit_mark(&emitter) - watch->offset[1];
    for (size_t index = 0U; index < FAULT_REGISTERS; index++) {
        // REX.W 89 /r: mov [rcx+0x48+8*index], reg; 4*index in i686.
        pp_jit_store_reg(&emitter, PP_JIT_RCX, (int32_t)(0x48U + (sizeof(uintptr_t) * index)),
                         k_fault_registers[index]);
    }
    pp_jit_movdqu_store(&emitter, PP_JIT_RCX, 0xA0, FAULT_XMM); // F3 0F 7F /r
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, FAULT_RESULT);
    for (size_t index = FAULT_SAVED; index > 0U; index--) {
        pp_jit_pop(&emitter, k_fault_saved[index - 1U]); // 41 5F to 41 5C; 5F, 5E, 5D and 5B
    }
    pp_jit_ret(&emitter);
    return emitted(env, &emitter, "function");
}

static void record_fault(struct fault_record *record, const EXCEPTION_POINTERS *pointers) {
    const EXCEPTION_RECORD *exception = pointers->ExceptionRecord;
    const CONTEXT *registers = pointers->ContextRecord;
    record->seen++;
    record->code = exception->ExceptionCode;
    record->parameters = exception->NumberParameters;
    record->information[0] =
        exception->NumberParameters > 0U ? exception->ExceptionInformation[0] : 0U;
    record->information[1] =
        exception->NumberParameters > 1U ? exception->ExceptionInformation[1] : 0U;
    record->address = (uint64_t)(uintptr_t)exception->ExceptionAddress;
    record->pc = pp_jit_context_pc(registers);
    record->rcx = pp_jit_context_register(registers, PP_JIT_RCX);
    record->rdx = pp_jit_context_register(registers, PP_JIT_RDX);
    for (size_t index = 0U; index < FAULT_REGISTERS; index++) {
        record->registers[index] =
            pp_jit_context_register(registers, (unsigned)k_fault_registers[index]);
    }
    pp_jit_context_xmm(registers, FAULT_XMM, record->xmm);
}

// Takes only the two faults at their own addresses, and continues after the instruction.
static LONG fault_hook(void *exception, void *context) {
    EXCEPTION_POINTERS *pointers = exception;
    struct fault_watch *watch = context;
    const uintptr_t address = (uintptr_t)pointers->ExceptionRecord->ExceptionAddress;
    for (size_t index = 0U; index < 2U; index++) {
        if (address == watch->function + watch->offset[index] &&
            pointers->ExceptionRecord->ExceptionCode == watch->code[index]) {
            if (watch->record[index].seen != 0) {
                // The continuation did not take the new address: the guard ends the check.
                pp_jit_guard_note("the fault came again after the handler moved " PP_JIT_PC_NAME
                                  " past it");
                return EXCEPTION_CONTINUE_SEARCH;
            }
            record_fault(&watch->record[index], pointers);
            pp_jit_context_set_pc(pointers->ContextRecord, address + watch->length[index]);
            return EXCEPTION_CONTINUE_EXECUTION;
        }
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

// "holds pattern(<n>)", "holds 0" or "holds another value", for a general register or a half of an
// XMM register.
static void describe_value(char *buffer, size_t size, uint64_t value) {
    for (unsigned number = 0U; number < FAULT_PATTERNS; number++) {
        if (value == fault_pattern(number) || value == (uintptr_t)fault_pattern(number)) {
            pp_jit_format(buffer, size, "holds pattern(%u)", number);
            return;
        }
    }
    pp_jit_format(buffer, size, "%s", value == 0U ? "holds 0" : "holds another value");
}

static void judge_fault_codes(struct pp_jit_env *env, const char *what,
                              const struct fault_record *record, DWORD code, uintptr_t start) {
    char text[128];
    if (record->code != code) {
        pp_jit_fail(env, "%s: the code is 0x%08lx, not 0x%08lx", what, (unsigned long)record->code,
                    (unsigned long)code);
    }
    bool parameters_match = record->parameters == 0U;
    if (code == EXCEPTION_ACCESS_VIOLATION) {
        parameters_match = (record->parameters == 2U && record->information[0] == 0U &&
                            record->information[1] == 0U) != 0;
    }
    if (!parameters_match) {
        pp_jit_fail(env, "%s: %lu parameters, [0] = 0x%llx, [1] = 0x%llx", what,
                    (unsigned long)record->parameters, (unsigned long long)record->information[0],
                    (unsigned long long)record->information[1]);
    }
    if (record->address != start || record->pc != start) {
        char pc[128];
        describe_offset(text, sizeof text, record->address, start, "the instruction");
        describe_offset(pc, sizeof pc, record->pc, start, "the instruction");
        pp_jit_fail(env, "%s: the exception address is %s and " PP_JIT_PC_NAME " is %s", what, text,
                    pc);
    }
}

static void judge_fault_registers(struct pp_jit_env *env, const char *what,
                                  const struct fault_record *record, uintptr_t block) {
    char text[64];
    if (record->rcx != block) {
        pp_jit_fail(env, "%s: %s holds another value than the block's address", what,
                    k_register_names[PP_JIT_RCX]);
    }
    if (record->rdx != 0U) {
        describe_value(text, sizeof text, record->rdx);
        pp_jit_fail(env, "%s: %s %s, not 0", what, k_register_names[PP_JIT_RDX], text);
    }
    for (size_t index = 0U; index < FAULT_REGISTERS; index++) {
        const enum pp_jit_register reg = k_fault_registers[index];
        if (record->registers[index] != register_pattern(reg)) {
            describe_value(text, sizeof text, record->registers[index]);
            pp_jit_fail(env, "%s: %s %s, not pattern(%u)", what, k_register_names[reg], text,
                        (unsigned)reg);
        }
    }
    for (unsigned half = 0U; half < 2U; half++) {
        if (record->xmm[half] != fault_pattern(FAULT_XMM_LOW + half)) {
            describe_value(text, sizeof text, record->xmm[half]);
            pp_jit_fail(env, "%s: the %s half of XMM5 %s, not pattern(%u)", what,
                        half == 0U ? "low" : "high", text, FAULT_XMM_LOW + half);
        }
    }
}

static void judge_fault_run(struct pp_jit_env *env, const struct fault_watch *watch,
                            const struct fault_block *block, unsigned run, uint32_t result) {
    static const char *const names[2] = {"the null read", "the divide by zero"};
    char what[64];
    for (size_t index = 0U; index < 2U; index++) {
        const struct fault_record *record = &watch->record[index];
        pp_jit_format(what, sizeof what, "run %u, %s", run, names[index]);
        if (record->seen != 1) {
            pp_jit_fail(env, "%s: the handler saw it %ld times, not once", what,
                        (long)record->seen);
            continue;
        }
        judge_fault_codes(env, what, record, watch->code[index],
                          watch->function + watch->offset[index]);
        judge_fault_registers(env, what, record, (uintptr_t)block);
    }
    if (result != FAULT_RESULT) {
        pp_jit_fail(env, "run %u: the function returned 0x%x, not 0x%x", run, result, FAULT_RESULT);
    }
    for (size_t index = 0U; index < FAULT_REGISTERS; index++) {
        const enum pp_jit_register reg = k_fault_registers[index];
        if (block->stored[index] != register_pattern(reg)) {
            pp_jit_fail(env, "run %u: after the faults %s held another value than pattern(%u)", run,
                        k_register_names[reg], (unsigned)reg);
        }
    }
    if (block->stored_xmm[0] != fault_pattern(FAULT_XMM_LOW) ||
        block->stored_xmm[1] != fault_pattern(FAULT_XMM_HIGH)) {
        pp_jit_fail(env, "run %u: after the faults XMM5 held another value than its patterns", run);
    }
}

static void check_fault_context(struct pp_jit_env *env) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    struct fault_watch layout;
    memset(&layout, 0, sizeof layout);
    if (write_fault_code(env, code, &layout)) {
        block_function function = block_at(code);
        for (unsigned run = 1U; run <= FAULT_RUNS && pp_jit_env_passed(env); run++) {
            struct fault_watch watch = layout;
            memset(watch.record, 0, sizeof watch.record);
            watch.function = (uintptr_t)code;
            watch.code[0] = EXCEPTION_ACCESS_VIOLATION;
            watch.code[1] = EXCEPTION_INT_DIVIDE_BY_ZERO;
            struct fault_block block;
            memset(&block, 0, sizeof block);
            pp_jit_guard_stage("run %u", run);
            pp_jit_guard_set_hook(fault_hook, &watch);
            const uint32_t result = function(&block);
            pp_jit_guard_clear_hook();
            judge_fault_run(env, &watch, &block, run, result);
        }
    }
    release(env, code);
}

// ---------------------------------------------------------------------------------------------
// suspend-context: a thread looping in L, suspended, read and finally sent to an exit stub.

#define SUSPEND_ROUNDS 200U
#define SUSPEND_P1 ((uintptr_t)0x5E5E1212A1A1A1A1ULL)
#define SUSPEND_P2 ((uintptr_t)0x5E5E1313B2B2B2B2ULL)
#define SUSPEND_EXIT 0x5E1EC7EDU
#define SUSPEND_STILL_MS 20U
#define SUSPEND_BLOCK 0x8000U

// The two nonvolatile registers that hold the patterns P1 and P2.
#ifdef __x86_64__
#define SUSPEND_R1 PP_JIT_R12
#define SUSPEND_R2 PP_JIT_R13
#else
#define SUSPEND_R1 PP_JIT_RSI
#define SUSPEND_R2 PP_JIT_RDI
#endif

// The block in RCX: L's counter at +0, the stop flag at +8 and its stack pointer at +16. It lies
// in the check's own memory, at SUSPEND_BLOCK, which outlives the worker when the guard ends it.
struct suspend_block {
    _Alignas(8) volatile LONG_PTR counter;
    _Alignas(8) volatile LONG stop;
    _Alignas(8) volatile uintptr_t rsp;
    block_function loop;
    HANDLE thread;
};

_Static_assert(offsetof(struct suspend_block, counter) == 0U, "L counts at [rcx]");
_Static_assert(offsetof(struct suspend_block, stop) == 8U, "L stops on [rcx+8]");
_Static_assert(offsetof(struct suspend_block, rsp) == 16U, "L records RSP at [rcx+16]");

struct suspend_layout {
    uintptr_t function;
    size_t loop_start;
    size_t loop_end;
    size_t exit_stub;
};

// L: push r12; push r13; mov r12, P1; mov r13, P2; mov [rcx+16], rsp; top: inc qword [rcx];
// cmp dword [rcx+8], 0; je top; xor eax, eax; jmp out; exit: mov eax, 0x5E1EC7ED; out:
// pop r13; pop r12; ret. In an i686 program ESI and EDI take the place of R12 and R13, and the
// counter has 32 bits. The bytes below are those of x86-64.
static bool write_suspend_code(struct pp_jit_env *env, uint8_t *code,
                               struct suspend_layout *layout) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    pp_jit_push(&emitter, SUSPEND_R1);                          // 41 54
    pp_jit_push(&emitter, SUSPEND_R2);                          // 41 55
    (void)pp_jit_mov_reg_imm(&emitter, SUSPEND_R1, SUSPEND_P1); // 49 BC io
    (void)pp_jit_mov_reg_imm(&emitter, SUSPEND_R2, SUSPEND_P2); // 49 BD io
    pp_jit_store_reg(&emitter, PP_JIT_RCX, 16, PP_JIT_RSP);     // 48 89 61 10
    layout->loop_start = pp_jit_mark(&emitter);
    pp_jit_inc_mem(&emitter, PP_JIT_RCX, 0);                                        // 48 FF 01
    pp_jit_cmp_m32_imm8(&emitter, PP_JIT_RCX, 8, 0);                                // 83 79 08 00
    pp_jit_link8(&emitter, pp_jit_jcc8(&emitter, PP_JIT_CC_E), layout->loop_start); // 74 cb
    layout->loop_end = pp_jit_mark(&emitter);
    pp_jit_xor_r32(&emitter, PP_JIT_RAX, PP_JIT_RAX); // 31 C0
    const size_t to_out = pp_jit_jmp8(&emitter);      // EB cb
    layout->exit_stub = pp_jit_mark(&emitter);
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, SUSPEND_EXIT); // B8 id
    pp_jit_link8(&emitter, to_out, pp_jit_mark(&emitter));
    pp_jit_pop(&emitter, SUSPEND_R2); // 41 5D
    pp_jit_pop(&emitter, SUSPEND_R1); // 41 5C
    pp_jit_ret(&emitter);             // C3
    layout->function = (uintptr_t)code;
    return emitted(env, &emitter, "loop");
}

static unsigned long suspend_body(void *argument) {
    struct suspend_block *block = argument;
    return block->loop(block);
}

struct counter_wait {
    const struct suspend_block *block;
    LONG_PTR from;
};

static bool counter_moved(void *context) {
    const struct counter_wait *wait = context;
    return wait->block->counter != wait->from;
}

static bool wait_for_counter(struct pp_jit_env *env, const struct suspend_block *block,
                             unsigned round) {
    struct counter_wait wait = {block, block->counter};
    if (!pp_jit_wait(counter_moved, &wait, PP_JIT_HANDSHAKE_MS, block->thread)) {
        pp_jit_fail(env, "round %u: the loop's counter did not move within 30 s", round);
        return false;
    }
    return true;
}

// Checks the context of the suspended thread.
static bool judge_suspended(struct pp_jit_env *env, const CONTEXT *context,
                            const struct suspend_block *block, const struct suspend_layout *layout,
                            unsigned round) {
    char text[128];
    bool passed = true;
    const uint64_t pc = pp_jit_context_pc(context);
    if (pc < layout->function + layout->loop_start || pc >= layout->function + layout->loop_end) {
        describe_offset(text, sizeof text, pc, layout->function, "L");
        pp_jit_fail(env, "round %u: " PP_JIT_PC_NAME " is %s, outside the loop", round, text);
        passed = false;
    }
    const uint64_t first = pp_jit_context_register(context, SUSPEND_R1);
    const uint64_t second = pp_jit_context_register(context, SUSPEND_R2);
    if (first != SUSPEND_P1 || second != SUSPEND_P2) {
        pp_jit_fail(env, "round %u: %s %s P1 and %s %s P2", round, k_register_names[SUSPEND_R1],
                    first == SUSPEND_P1 ? "holds" : "does not hold", k_register_names[SUSPEND_R2],
                    second == SUSPEND_P2 ? "holds" : "does not hold");
        passed = false;
    }
    const uint64_t rcx = pp_jit_context_register(context, PP_JIT_RCX);
    const uint64_t rsp = pp_jit_context_register(context, PP_JIT_RSP);
    if (rcx != (uintptr_t)block || rsp != block->rsp) {
        pp_jit_fail(env, "round %u: %s %s the block and %s %s the loop's stack pointer", round,
                    k_register_names[PP_JIT_RCX],
                    rcx == (uintptr_t)block ? "holds" : "does not hold",
                    k_register_names[PP_JIT_RSP], rsp == block->rsp ? "holds" : "does not hold");
        passed = false;
    }
    return passed;
}

// Suspends the thread and reads its context; *suspended says whether it is suspended now.
static bool suspend_and_read(struct pp_jit_env *env, HANDLE thread, CONTEXT *context,
                             unsigned round, bool *suspended) {
    const DWORD previous = SuspendThread(thread);
    *suspended = previous != (DWORD)-1;
    if (previous != 0U) {
        pp_jit_fail(env, "round %u: SuspendThread returned %ld, not 0", round, (long)previous);
        return false;
    }
    memset(context, 0, sizeof *context);
    context->ContextFlags = CONTEXT_FULL;
    if (GetThreadContext(thread, context) == FALSE) {
        pp_jit_fail(env, "round %u: GetThreadContext failed with error %lu", round,
                    (unsigned long)GetLastError());
        return false;
    }
    return true;
}

static bool resume(struct pp_jit_env *env, HANDLE thread, unsigned round) {
    const DWORD previous = ResumeThread(thread);
    if (previous != 1U) {
        pp_jit_fail(env, "round %u: ResumeThread returned %ld, not 1", round, (long)previous);
        return false;
    }
    return true;
}

static bool suspend_rounds(struct pp_jit_env *env, HANDLE thread, struct suspend_block *block,
                           const struct suspend_layout *layout, bool *suspended) {
    CONTEXT context;
    for (unsigned round = 1U; round <= SUSPEND_ROUNDS; round++) {
        pp_jit_guard_stage("round %u", round);
        if (!suspend_and_read(env, thread, &context, round, suspended) ||
            !judge_suspended(env, &context, block, layout, round)) {
            return false;
        }
        *suspended = false;
        if (!resume(env, thread, round) || !wait_for_counter(env, block, round)) {
            return false;
        }
    }
    return true;
}

// The last round: the thread stays still while suspended and leaves through the exit stub.
static bool suspend_exit(struct pp_jit_env *env, HANDLE thread, struct suspend_block *block,
                         const struct suspend_layout *layout, bool *suspended) {
    const unsigned round = SUSPEND_ROUNDS + 1U;
    pp_jit_guard_stage("the last round, with the new " PP_JIT_PC_NAME);
    CONTEXT context;
    if (!suspend_and_read(env, thread, &context, round, suspended) ||
        !judge_suspended(env, &context, block, layout, round)) {
        return false;
    }
    const LONG_PTR counter = block->counter;
    Sleep(SUSPEND_STILL_MS);
    if (block->counter != counter) {
        pp_jit_fail(env, "the counter moved while the thread was suspended");
        return false;
    }
    pp_jit_context_set_pc(&context, layout->function + layout->exit_stub);
    if (SetThreadContext(thread, &context) == FALSE) {
        pp_jit_fail(env, "SetThreadContext failed with error %lu", (unsigned long)GetLastError());
        return false;
    }
    *suspended = false;
    return resume(env, thread, round);
}

// After a SetThreadContext that succeeded: waits for the thread to leave through the exit stub.
// If it does not, the stop flag tells a thread that stayed in the loop, because the new address was
// not applied, from one that is stuck. Returns whether the thread ended, with its exit code.
static bool join_after_exit(struct pp_jit_env *env, int slot, struct suspend_block *block,
                            unsigned long *exit_code) {
    if (pp_jit_guard_join(env, slot, PP_JIT_HANDSHAKE_MS, exit_code)) {
        return true;
    }
    InterlockedExchange(&block->stop, 1);
    if (pp_jit_guard_join(env, slot, PP_JIT_HANDSHAKE_MS, exit_code)) {
        pp_jit_fail(env,
                    "the thread did not take the new " PP_JIT_PC_NAME
                    ": it stayed in the loop for 30 s and ended with 0x%lx only when the loop was "
                    "told to stop",
                    *exit_code);
    } else {
        pp_jit_fail(env, "the thread did not end within 30 s, nor within 30 s after the loop "
                         "was told to stop");
    }
    return false;
}

static void run_suspend(struct pp_jit_env *env, uint8_t *code,
                        const struct suspend_layout *layout) {
    void *place = code + SUSPEND_BLOCK;
    struct suspend_block *block = place;
    block->loop = block_at(code);
    const int slot = pp_jit_guard_start(env, suspend_body, block, &block->stop);
    if (slot < 0) {
        return;
    }
    HANDLE thread = pp_jit_guard_handle(slot);
    block->thread = thread;
    bool suspended = false;
    pp_jit_guard_stage("the start of the loop");
    const bool passed = (wait_for_counter(env, block, 0U) &&
                         suspend_rounds(env, thread, block, layout, &suspended) &&
                         suspend_exit(env, thread, block, layout, &suspended)) != 0;
    unsigned long exit_code = 0U;
    if (passed) {
        if (!join_after_exit(env, slot, block, &exit_code)) {
            return;
        }
    } else {
        InterlockedExchange(&block->stop, 1);
        if (suspended) {
            (void)ResumeThread(thread);
        }
        if (!pp_jit_guard_join(env, slot, PP_JIT_HANDSHAKE_MS, &exit_code)) {
            pp_jit_fail(env, "the thread did not end within 30 s after the loop was told to stop");
            return;
        }
    }
    if (passed && exit_code != SUSPEND_EXIT) {
        pp_jit_fail(env, "the thread ended with 0x%lx, not the exit stub's 0x%x", exit_code,
                    SUSPEND_EXIT);
    }
    release(env, code);
}

static void check_suspend_context(struct pp_jit_env *env) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (code == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    struct suspend_layout layout;
    memset(&layout, 0, sizeof layout);
    if (!write_suspend_code(env, code, &layout)) {
        release(env, code);
        return;
    }
    run_suspend(env, code, &layout);
}

// ---------------------------------------------------------------------------------------------
// reserve-commit: a 64 MiB reservation that a hook commits page by page as code is written.

#define RESERVE_SIZE ((SIZE_T)64U * 1024U * 1024U)
#define RESERVE_STRIDE ((size_t)4U * 1024U * 1024U)
#define RESERVE_FUNCTIONS 16U
#define RESERVE_OFFSET 0x800U
#define RESERVE_VALUE 0x7000U
#define RESERVE_AGAIN 3U
#define RESERVE_AGAIN_VALUE 0x8003U
#define RESERVE_WRITE 1U

struct commit_watch {
    uint8_t *base;
    uint8_t *last_page;
    LONG commits;
};

// Commits the page of a write into the reservation, and lets the write run again.
static LONG commit_hook(void *exception, void *context) {
    const EXCEPTION_POINTERS *pointers = exception;
    struct commit_watch *watch = context;
    const EXCEPTION_RECORD *record = pointers->ExceptionRecord;
    if (record->ExceptionCode != EXCEPTION_ACCESS_VIOLATION || record->NumberParameters < 2U ||
        record->ExceptionInformation[0] != RESERVE_WRITE) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    const uintptr_t offset = record->ExceptionInformation[1] - (uintptr_t)watch->base;
    if (record->ExceptionInformation[1] < (uintptr_t)watch->base || offset >= RESERVE_SIZE) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    uint8_t *page = watch->base + (offset & ~(uintptr_t)(PP_JIT_PAGE - 1U));
    if (page == watch->last_page) {
        // The commit did not make the page writable: the guard ends the check.
        pp_jit_guard_note("a write faulted again on the page that the handler had just committed");
        return EXCEPTION_CONTINUE_SEARCH;
    }
    watch->last_page = page;
    if (VirtualAlloc(page, PP_JIT_PAGE, MEM_COMMIT, PAGE_EXECUTE_READWRITE) == NULL) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    watch->commits++;
    return EXCEPTION_CONTINUE_EXECUTION;
}

// Writes mov eax, value (B8 id); ret (C3) into the reservation, with the hook set.
static bool write_reserved(struct pp_jit_env *env, struct commit_watch *watch, size_t index,
                           uint32_t value) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, watch->base + (index * RESERVE_STRIDE) + RESERVE_OFFSET, 16U);
    pp_jit_guard_stage("the write of function %u", (unsigned)index);
    pp_jit_guard_set_hook(commit_hook, watch);
    (void)pp_jit_mov_r32_imm32(&emitter, PP_JIT_RAX, value);
    pp_jit_ret(&emitter);
    pp_jit_guard_clear_hook();
    return emitted(env, &emitter, "function");
}

static bool call_reserved(struct pp_jit_env *env, const struct commit_watch *watch, size_t index,
                          uint32_t value) {
    pp_jit_guard_stage("the call of function %u", (unsigned)index);
    const uint32_t got = nullary_at(watch->base + (index * RESERVE_STRIDE) + RESERVE_OFFSET)();
    if (got != value) {
        pp_jit_fail(env, "function %u returned 0x%x, not 0x%x (%ld commits)", (unsigned)index, got,
                    value, (long)watch->commits);
        return false;
    }
    return true;
}

static void fill_reservation(struct pp_jit_env *env, struct commit_watch *watch) {
    for (size_t index = 0U; index < RESERVE_FUNCTIONS; index++) {
        if (!write_reserved(env, watch, index, RESERVE_VALUE + (uint32_t)index)) {
            return;
        }
    }
    for (size_t index = 0U; index < RESERVE_FUNCTIONS; index++) {
        if (!call_reserved(env, watch, index, RESERVE_VALUE + (uint32_t)index)) {
            return;
        }
    }
    if (watch->commits != (LONG)RESERVE_FUNCTIONS) {
        pp_jit_fail(env, "the handler committed %ld pages, not 16", (long)watch->commits);
        return;
    }
    uint8_t *again = watch->base + (RESERVE_AGAIN * RESERVE_STRIDE);
    if (VirtualFree(again, PP_JIT_PAGE, MEM_DECOMMIT) == FALSE) {
        pp_jit_fail(env, "VirtualFree with MEM_DECOMMIT failed with error %lu",
                    (unsigned long)GetLastError());
        return;
    }
    if (write_reserved(env, watch, RESERVE_AGAIN, RESERVE_AGAIN_VALUE) &&
        call_reserved(env, watch, RESERVE_AGAIN, RESERVE_AGAIN_VALUE) &&
        watch->commits != (LONG)RESERVE_FUNCTIONS + 1) {
        pp_jit_fail(env, "the handler committed %ld pages, not 17", (long)watch->commits);
    }
}

static void check_reserve_commit(struct pp_jit_env *env) {
    struct commit_watch watch;
    memset(&watch, 0, sizeof watch);
    watch.base =
        allocate(env, NULL, RESERVE_SIZE, MEM_RESERVE, PAGE_NOACCESS, "a reservation of 64 MiB");
    if (watch.base == NULL) {
        return;
    }
    pp_jit_guard_add_range(env->name, watch.base, RESERVE_SIZE);
    fill_reservation(env, &watch);
    release(env, watch.base);
}

// ---------------------------------------------------------------------------------------------
// near-alloc: memory within 2 GiB of the image, whose code calls into the image through rel32. An
// i686 program has no such check, because a rel32 reaches every address there.

#ifdef __x86_64__

#define NEAR_REACH 0x7FFF0000U
#define NEAR_ROUNDS 10U
#define NEAR_TAIL 0x40U
#define NEAR_FRAME 0x28U

__attribute__((noinline)) static uint32_t jit_near_target(uint32_t value) {
    return (value * 3U) + 1U;
}

static uintptr_t align_up(uintptr_t value) {
    return (value + (PP_JIT_GRANULE - 1U)) & ~(uintptr_t)(PP_JIT_GRANULE - 1U);
}

static uintptr_t align_down(uintptr_t value) { return value & ~(uintptr_t)(PP_JIT_GRANULE - 1U); }

// Whether 64 KiB from address are free, by VirtualQuery.
static bool is_free(uintptr_t address, MEMORY_BASIC_INFORMATION *information) {
    memset(information, 0, sizeof *information);
    if (VirtualQuery(pp_jit_pointer(address), information, sizeof *information) == 0U) {
        return false;
    }
    const uintptr_t end = (uintptr_t)information->BaseAddress + information->RegionSize;
    return (information->State == MEM_FREE && end > address && end - address >= PP_JIT_GRANULE) !=
           0;
}

// A free, aligned 64 KiB whose every byte lies within NEAR_REACH of every byte of the image:
// above it first, then below it. Returns 0 when there is none.
static uintptr_t find_near(uintptr_t image, uintptr_t image_end) {
    MEMORY_BASIC_INFORMATION information;
    for (uintptr_t address = align_up(image_end); address + PP_JIT_GRANULE - image <= NEAR_REACH;) {
        if (is_free(address, &information)) {
            return address;
        }
        const uintptr_t next =
            align_up((uintptr_t)information.BaseAddress + information.RegionSize);
        if (information.RegionSize == 0U || next <= address) {
            break;
        }
        address = next;
    }
    for (uintptr_t address = align_down(image) - PP_JIT_GRANULE;
         address < image && image_end - address <= NEAR_REACH;) {
        if (is_free(address, &information)) {
            return address;
        }
        uintptr_t next = align_down((uintptr_t)information.BaseAddress) - PP_JIT_GRANULE;
        if (information.RegionSize == 0U || next >= address) {
            next = address - PP_JIT_GRANULE;
        }
        address = next;
    }
    return 0U;
}

// The end of the program's image, from SizeOfImage in its headers.
static uintptr_t image_end_of(const uint8_t *image) {
    LONG header = 0;
    DWORD size = 0U;
    memcpy(&header, image + offsetof(IMAGE_DOS_HEADER, e_lfanew), sizeof header);
    memcpy(&size, image + header + offsetof(IMAGE_NT_HEADERS64, OptionalHeader.SizeOfImage),
           sizeof size);
    return (uintptr_t)image + size;
}

// N1 at 0: sub rsp, 0x28; call rel32 target; add rsp, 0x28; ret. N2 at 0x40: jmp rel32 target.
static bool write_near_code(struct pp_jit_env *env, uint8_t *code) {
    const uint64_t target = (uint64_t)(uintptr_t)&jit_near_target;
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, code, PP_JIT_PAGE);
    pp_jit_sub_rsp(&emitter, NEAR_FRAME);      // 48 83 EC 28
    (void)pp_jit_call_rel32(&emitter, target); // E8 cd
    pp_jit_add_rsp(&emitter, NEAR_FRAME);      // 48 83 C4 28
    pp_jit_ret(&emitter);                      // C3
    pp_jit_pad_to(&emitter, NEAR_TAIL);
    (void)pp_jit_jmp_rel32(&emitter, target); // E9 cd
    if (emitter.overflow) {
        pp_jit_fail(env, "a rel32 from the near memory does not reach the image");
        return false;
    }
    return true;
}

static void call_near(struct pp_jit_env *env, uint8_t *code) {
    const unary_function call = unary_at(code);
    const unary_function tail = unary_at(code + NEAR_TAIL);
    for (uint32_t round = 1U; round <= NEAR_ROUNDS; round++) {
        pp_jit_guard_stage("round %u", round);
        const uint32_t want = (round * 3U) + 1U;
        const uint32_t called = call(round);
        const uint32_t jumped = tail(round);
        if (called != want || jumped != want) {
            pp_jit_fail(env, "round %u: the call returned 0x%x and the tail call 0x%x, not 0x%x",
                        round, called, jumped, want);
            return;
        }
    }
}

static void check_near_alloc(struct pp_jit_env *env) {
    const uint8_t *image = (const uint8_t *)GetModuleHandleW(NULL);
    if (image == NULL) {
        pp_jit_fail(env, "GetModuleHandleW gives no image for the program");
        return;
    }
    const uintptr_t address = find_near((uintptr_t)image, image_end_of(image));
    if (address == 0U) {
        pp_jit_fail(env, "no free 64 KiB within 2 GiB above or below the image");
        return;
    }
    uint8_t *wanted = pp_jit_pointer(address);
    uint8_t *code = allocate(env, wanted, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "the free 64 KiB near the image");
    if (code == NULL) {
        return;
    }
    if (code != wanted) {
        pp_jit_fail(env, "VirtualAlloc gave another address");
    } else {
        pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
        if (write_near_code(env, code)) {
            call_near(env, code);
        }
    }
    release(env, code);
}

#endif

// ---------------------------------------------------------------------------------------------
// syscall-write and apc-write: F(a) = imm32 + a, written over by the system.

// Neither check calls FlushInstructionCache. Windows asks for that call after every change of code
// and promises nothing without it, but on an x86 processor a program does not need it: a store to
// the linear address that code runs from also discards what the processor has cached and fetched
// of that code (Intel SDM volume 3, "Handling Self- and Cross-Modifying Code"), and a system call
// that copies into the caller's buffer on the caller's thread makes such a store. When another
// processor makes the store, as it may for the pipe of apc-write, the manual wants a serializing
// instruction before the new code runs. That a thread meets one on its way out of a wait is what
// Windows does, not what it documents. A translator has to give the same result, because programs
// that load code this way run without a flush on every x86 processor.

#define WRITE_FUNCTION 8U
#define WRITE_FIRST 0x4000U
#define WRITE_CALLS 10U

// The rounds pass FEX's switch from watching a page to code that checks itself, as those of
// patch-noflush do, for each of the two system calls on a page of its own.
#define WRITE_ROUNDS 1500U

static uint32_t version_value(unsigned round) { return WRITE_FIRST + (round * PATCH_STEP); }

// Writes the version of F that a round runs: B8 id, 01 C8, C3, 8 bytes in all.
static bool write_version(uint8_t *place, unsigned round) {
    struct pp_jit_emitter emitter;
    pp_jit_emitter_init(&emitter, place, WRITE_FUNCTION);
    (void)write_add_function(&emitter, version_value(round));
    return (!emitter.overflow && pp_jit_mark(&emitter) == WRITE_FUNCTION) != 0;
}

// Writes the versions of the rounds from 1 on into a file, one after the other.
static bool write_versions(HANDLE file, unsigned rounds) {
    uint8_t version[WRITE_FUNCTION];
    for (unsigned round = 1U; round <= rounds; round++) {
        DWORD written = 0U;
        if (!write_version(version, round) ||
            WriteFile(file, version, sizeof version, &written, NULL) == FALSE ||
            written != sizeof version) {
            return false;
        }
    }
    return true;
}

// A new file in the temporary folder with the versions of the rounds, opened for reading with the
// given flags. Windows deletes it when the handle is closed. NULL with a failure line on an error.
static HANDLE open_versions(struct pp_jit_env *env, unsigned rounds, DWORD flags) {
    wchar_t folder[MAX_PATH + 1];
    wchar_t path[MAX_PATH + 1];
    const DWORD length = GetTempPathW(MAX_PATH + 1, folder);
    if (length == 0U || length > MAX_PATH || GetTempFileNameW(folder, L"ppj", 0U, path) == 0U) {
        pp_jit_fail(env, "no temporary file could be made (error %lu)",
                    (unsigned long)GetLastError());
        return NULL;
    }
    HANDLE file = CreateFileW(path, GENERIC_WRITE, 0U, NULL, TRUNCATE_EXISTING, 0U, NULL);
    bool written = false;
    if (file != INVALID_HANDLE_VALUE) {
        written = write_versions(file, rounds);
        (void)CloseHandle(file);
    }
    file = INVALID_HANDLE_VALUE;
    if (written) {
        file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL,
                           OPEN_EXISTING, flags | FILE_FLAG_DELETE_ON_CLOSE, NULL);
    }
    if (file == INVALID_HANDLE_VALUE) {
        pp_jit_fail(env, "the temporary file could not be %s (error %lu)",
                    written ? "opened" : "written", (unsigned long)GetLastError());
        (void)DeleteFileW(path);
        return NULL;
    }
    return file;
}

// The environment of one form of a check, which reports its failures under a name of its own.
static struct pp_jit_env form_of(const struct pp_jit_env *env, const char *name) {
    struct pp_jit_env form = *env;
    form.name = name;
    form.failures = env->run->failures;
    return form;
}

// Allocates the memory of F, writes the version of round 0 there and warms it up. Returns NULL
// after a failure line.
static uint8_t *start_versions(struct pp_jit_env *env) {
    uint8_t *code = allocate(env, NULL, PP_JIT_GRANULE, MEM_RESERVE | MEM_COMMIT,
                             PAGE_EXECUTE_READWRITE, "64 KiB of PAGE_EXECUTE_READWRITE memory");
    if (code == NULL) {
        return NULL;
    }
    pp_jit_guard_add_range(env->name, code, PP_JIT_GRANULE);
    pp_jit_guard_stage("%s, warm-up", env->name);
    if (!write_version(code, 0U)) {
        pp_jit_fail(env, "the generated function does not have 8 bytes");
    } else if (warm_up(env, unary_at(code), version_value(0U), PATCH_WARM_CALLS)) {
        return code;
    }
    release(env, code);
    return NULL;
}

// Writes the version of a round over F through one system call.
typedef bool (*system_write)(HANDLE file, uint8_t *code, unsigned round);

// The next 8 bytes of the file, which is read in the order of the rounds.
static bool write_by_read_file(HANDLE file, uint8_t *code, unsigned round) {
    (void)round;
    DWORD read = 0U;
    return (ReadFile(file, code, WRITE_FUNCTION, &read, NULL) != FALSE && read == WRITE_FUNCTION) !=
           0;
}

static bool write_by_read_memory(HANDLE file, uint8_t *code, unsigned round) {
    (void)file;
    uint8_t version[WRITE_FUNCTION];
    SIZE_T read = 0U;
    return (write_version(version, round) &&
            ReadProcessMemory(GetCurrentProcess(), version, code, sizeof version, &read) != FALSE &&
            read == sizeof version) != 0;
}

static void run_system_write(struct pp_jit_env *env, HANDLE file, system_write write) {
    uint8_t *code = start_versions(env);
    if (code == NULL) {
        return;
    }
    bool passed = true;
    for (unsigned round = 1U; passed && round <= WRITE_ROUNDS; round++) {
        pp_jit_guard_stage("%s, round %u", env->name, round);
        if (!write(file, code, round)) {
            pp_jit_fail(env, "round %u: the call failed with error %lu", round,
                        (unsigned long)GetLastError());
            break;
        }
        passed = check_calls(env, unary_at(code), round, version_value(round - 1U),
                             version_value(round), WRITE_CALLS);
    }
    release(env, code);
}

static void check_syscall_write(struct pp_jit_env *env) {
    struct pp_jit_env by_file = form_of(env, "syscall-write with ReadFile");
    HANDLE file = open_versions(&by_file, WRITE_ROUNDS, 0U);
    if (file != NULL) {
        run_system_write(&by_file, file, write_by_read_file);
        (void)CloseHandle(file);
    }
    struct pp_jit_env by_memory = form_of(env, "syscall-write with ReadProcessMemory");
    run_system_write(&by_memory, NULL, write_by_read_memory);
}

#define APC_ROUNDS 200U
#define APC_BLOCK 0x8000U
#define APC_ARGUMENT 7U
#define APC_POLL_MS 100U

// The read of a round, what its completion routine saw, and what the thread that writes to the
// pipe needs. It lies in the check's own memory, at APC_BLOCK, on another host page than F, and
// outlives the worker when the guard ends it.
struct apc_block {
    OVERLAPPED overlapped;
    unary_function function;
    unsigned completions;
    DWORD error;
    DWORD transferred;
    uint32_t got;
    HANDLE waiting;
    HANDLE pipe;
    HANDLE writer;
    OVERLAPPED rest_overlapped;
    uint8_t rest[WRITE_FUNCTION];
    volatile LONG asked;
    volatile LONG stop;
};

_Static_assert(offsetof(struct apc_block, overlapped) == 0U, "the completion routine finds it");

// Runs inside the alertable wait, and calls F before the wait returns.
static void CALLBACK read_completed(DWORD error, DWORD transferred, OVERLAPPED *overlapped) {
    void *place = overlapped;
    struct apc_block *block = place;
    block->error = error;
    block->transferred = transferred;
    block->got = block->function(APC_ARGUMENT);
    block->completions++;
}

// The other end of the pipe: writes the version of a round once the reader waits for it, so that
// the bytes arrive inside the call of the wait. It goes by the round that the reader asked for, not
// by the number of signals, because Wine can signal the event twice for one wait that an APC of its
// own interrupts. Each write has 8 bytes more than the read of the round takes, and the pipe has no
// buffer, so the thread stays in WriteFile until the reader took those too. A translator may look
// for changed code whenever any thread comes back from a system call, as FEX does, and the return
// of this thread would hide that the reader's own thread did not look. The thread ends only when it
// is told to or on an error, because its end also ends the wait.
static unsigned long apc_writer(void *argument) {
    struct apc_block *block = argument;
    LONG sent = 0;
    while (block->stop == 0) {
        const DWORD waited = WaitForSingleObject(block->waiting, APC_POLL_MS);
        const LONG asked = block->asked;
        if (waited == WAIT_TIMEOUT || (waited == WAIT_OBJECT_0 && asked == sent)) {
            continue;
        }
        uint8_t bytes[WRITE_FUNCTION * 2U] = {0U};
        DWORD written = 0U;
        if (waited != WAIT_OBJECT_0 || !write_version(bytes, (unsigned)asked) ||
            WriteFile(block->pipe, bytes, sizeof bytes, &written, NULL) == FALSE ||
            written != sizeof bytes) {
            return 1U;
        }
        sent = asked;
    }
    return 0U;
}

// Calls F between the start of the read from the pipe and the wait, when nothing was sent yet. The
// start of a read may already touch its buffer, as it does in Wine, and a translator drops its
// translation then. This call makes a new one, which the bytes that arrive in the wait make stale.
static bool apc_still_old(struct pp_jit_env *env, const struct apc_block *block, unsigned round) {
    const uint32_t before = version_value(round - 1U);
    const uint32_t got = block->function(APC_ARGUMENT);
    if (got != APC_ARGUMENT + before) {
        pp_jit_fail(env, "round %u: before the wait the code returned 0x%x, not 0x%x", round, got,
                    APC_ARGUMENT + before);
        return false;
    }
    return true;
}

// Reads the rest of the write of a round, which lets the other thread go on.
static bool apc_take_rest(struct pp_jit_env *env, HANDLE source, struct apc_block *block,
                          unsigned round) {
    memset(&block->rest_overlapped, 0, sizeof block->rest_overlapped);
    DWORD read = 0U;
    if ((ReadFile(source, block->rest, sizeof block->rest, NULL, &block->rest_overlapped) ==
             FALSE &&
         GetLastError() != ERROR_IO_PENDING) ||
        GetOverlappedResult(source, &block->rest_overlapped, &read, TRUE) == FALSE ||
        read != sizeof block->rest) {
        pp_jit_fail(env, "round %u: the rest of the write could not be read (error %lu)", round,
                    (unsigned long)GetLastError());
        return false;
    }
    return true;
}

// Starts the read of a round and waits for it, from the file or from the pipe.
static bool apc_round(struct pp_jit_env *env, HANDLE source, uint8_t *code, struct apc_block *block,
                      unsigned round) {
    memset(&block->overlapped, 0, sizeof block->overlapped);
    if (block->writer == NULL) {
        block->overlapped.Offset = (round - 1U) * WRITE_FUNCTION;
    }
    block->completions = 0U;
    if (ReadFileEx(source, code, WRITE_FUNCTION, &block->overlapped, read_completed) == FALSE) {
        pp_jit_fail(env, "round %u: ReadFileEx failed with error %lu", round,
                    (unsigned long)GetLastError());
        return false;
    }
    if (block->writer != NULL) {
        if (!apc_still_old(env, block, round)) {
            return false;
        }
        InterlockedExchange(&block->asked, (LONG)round);
    }
    // The wait for the pipe also ends when the writer does, which is a failure.
    const DWORD waited = block->writer == NULL ? SleepEx(PP_JIT_HANDSHAKE_MS, TRUE)
                                               : SignalObjectAndWait(block->waiting, block->writer,
                                                                     PP_JIT_HANDSHAKE_MS, TRUE);
    if (waited != WAIT_IO_COMPLETION || block->completions != 1U) {
        pp_jit_fail(env, "round %u: the wait returned 0x%lx after %u completion routines", round,
                    (unsigned long)waited, block->completions);
        return false;
    }
    if (block->error != ERROR_SUCCESS || block->transferred != WRITE_FUNCTION) {
        pp_jit_fail(env, "round %u: the read ended with error %lu and %lu bytes", round,
                    (unsigned long)block->error, (unsigned long)block->transferred);
        return false;
    }
    const uint32_t before = version_value(round - 1U);
    const uint32_t after = version_value(round);
    if (block->got != APC_ARGUMENT + after) {
        pp_jit_fail(env,
                    "round %u: the call in the completion routine returned 0x%x, the new code "
                    "gives 0x%x; the old code gives 0x%x",
                    round, block->got, APC_ARGUMENT + after, APC_ARGUMENT + before);
        return false;
    }
    return (check_calls(env, block->function, round, before, after, WRITE_CALLS) &&
            (block->writer == NULL || apc_take_rest(env, source, block, round))) != 0;
}

static bool apc_rounds(struct pp_jit_env *env, HANDLE source, uint8_t *code,
                       struct apc_block *block) {
    for (unsigned round = 1U; round <= APC_ROUNDS; round++) {
        pp_jit_guard_stage("%s, round %u", env->name, round);
        if (!apc_round(env, source, code, block, round)) {
            return false;
        }
    }
    return true;
}

static struct apc_block *apc_block_at(uint8_t *code) {
    void *place = code + APC_BLOCK;
    struct apc_block *block = place;
    block->function = unary_at(code);
    return block;
}

static void run_apc_file(struct pp_jit_env *env) {
    HANDLE file = open_versions(env, APC_ROUNDS, FILE_FLAG_OVERLAPPED);
    uint8_t *code = file == NULL ? NULL : start_versions(env);
    // After a failure the memory stays, because a read may still be under way.
    if (code != NULL && apc_rounds(env, file, code, apc_block_at(code))) {
        release(env, code);
    }
    if (file != NULL) {
        (void)CloseHandle(file);
    }
}

// Runs the rounds with the thread that writes to the pipe, and closes the reader's end, which ends
// a write that the reader left unfinished after a failure.
static void run_apc_writer(struct pp_jit_env *env, HANDLE source, uint8_t *code,
                           struct apc_block *block) {
    const int slot = pp_jit_guard_start(env, apc_writer, block, &block->stop);
    if (slot < 0) {
        return;
    }
    block->writer = pp_jit_guard_handle(slot);
    const bool passed = apc_rounds(env, source, code, block);
    InterlockedExchange(&block->stop, 1);
    (void)CloseHandle(source);
    unsigned long exit_code = 0U;
    if (!pp_jit_guard_join(env, slot, PP_JIT_HANDSHAKE_MS, &exit_code)) {
        pp_jit_fail(env, "the writing thread did not end within 30 s");
    } else if (passed && exit_code != 0U) {
        pp_jit_fail(env, "the writing thread ended with %lu", exit_code);
    } else if (passed) {
        release(env, code);
    }
}

static void run_apc_pipe(struct pp_jit_env *env) {
    char name[64];
    pp_jit_format(name, sizeof name, "\\\\.\\pipe\\paneport-jit-%lu",
                  (unsigned long)GetCurrentProcessId());
    HANDLE pipe = CreateNamedPipeA(name, PIPE_ACCESS_OUTBOUND | FILE_FLAG_FIRST_PIPE_INSTANCE,
                                   PIPE_TYPE_BYTE | PIPE_WAIT, 1U, 0U, 0U, 0U, NULL);
    HANDLE source = INVALID_HANDLE_VALUE;
    if (pipe != INVALID_HANDLE_VALUE) {
        source =
            CreateFileA(name, GENERIC_READ, 0U, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
    }
    HANDLE waiting = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (source == INVALID_HANDLE_VALUE || waiting == NULL) {
        pp_jit_fail(env, "the pipe or its event could not be made (error %lu)",
                    (unsigned long)GetLastError());
        return;
    }
    uint8_t *code = start_versions(env);
    if (code != NULL) {
        struct apc_block *block = apc_block_at(code);
        block->waiting = waiting;
        block->pipe = pipe;
        run_apc_writer(env, source, code, block);
    }
    // They stay open after a failure: the writing thread may still use them.
    if (pp_jit_env_passed(env)) {
        (void)CloseHandle(pipe);
        (void)CloseHandle(waiting);
    }
}

static void check_apc_write(struct pp_jit_env *env) {
    struct pp_jit_env from_file = form_of(env, "apc-write from a file");
    run_apc_file(&from_file);
    struct pp_jit_env from_pipe = form_of(env, "apc-write from a pipe");
    run_apc_pipe(&from_pipe);
}

// ---------------------------------------------------------------------------------------------
// The table of checks and the selection.

struct jit_check {
    const char *name;
    pp_jit_check_function function;
    const char *description;
};

static const struct jit_check k_checks[] = {
    {
        "patch-flush",
        check_patch_flush,
        "an immediate patched after 10000 calls takes effect at the next call after "
        "FlushInstructionCache, 100 rounds",
    },
    {
        "patch-noflush",
        check_patch_noflush,
        "an immediate patched after 10000 calls takes effect at the next call without a flush, "
        "3000 rounds",
    },
    {
        "patch-call",
        check_patch_call,
        "a rel32 call and a call through a pointer slot follow their new targets, 100 rounds each",
    },
    {
        "page-span",
        check_page_span,
        "an instruction across two pages, the second committed later and patched alone, 100 rounds",
    },
    {
        "protect-cycle",
        check_protect_cycle,
        "code written read-write, run execute-read and patched read-write again, 200 rounds",
    },
    {
        "exec-fault",
        check_exec_fault,
        "running read-write and no-access memory raises an execute access violation that a handler "
        "recovers from",
    },
    {
        "span-fault",
        check_span_fault,
        "an instruction that runs into a reserved page faults at its start and names the page",
    },
    {
        "cross-thread-flush",
        check_cross_thread_flush,
        "an immediate patched by one aligned store and a flush while another thread loops on it, "
        "3000 rounds",
    },
    {
        "cross-thread-noflush",
        check_cross_thread_noflush,
        "an immediate patched by one aligned store while another thread loops on it, 3000 rounds",
    },
    {
        "fault-context",
        check_fault_context,
        "a null read and a divide by zero in generated code reach a vectored handler "
        "with " PP_JIT_PC_NAME ", codes and registers, and continue, 10 runs",
    },
#ifdef __x86_64__
    {
        "table-add",
        pp_jit_table_add,
        "RtlAddFunctionTable: lookup, walk and exception through two generated prologues",
    },
    {
        "table-callback",
        pp_jit_table_callback,
        "RtlInstallFunctionTableCallback: lookup, walk and exception through two generated "
        "prologues",
    },
    {
        "table-growable",
        pp_jit_table_growable,
        "RtlAddGrowableFunctionTable and RtlGrowFunctionTable: lookup, walk and exception through "
        "two generated prologues",
    },
#endif
    {
        "suspend-context",
        check_suspend_context,
        "a thread looping in generated code, suspended 200 times, shows its " PP_JIT_PC_NAME
        " and registers and leaves through a new " PP_JIT_PC_NAME,
    },
    {
        "reserve-commit",
        check_reserve_commit,
        "a 64 MiB reservation committed page by page from a handler holds and runs code, and code "
        "written after a decommit runs",
    },
#ifdef __x86_64__
    {
        "near-alloc",
        check_near_alloc,
        "memory within 2 GiB of the program's image calls into it through rel32, 10 rounds",
    },
#endif
    {
        "syscall-write",
        check_syscall_write,
        "a function that ReadFile or ReadProcessMemory writes over runs its new code at the next "
        "call without a flush, 1500 rounds each",
    },
    {
        "apc-write",
        check_apc_write,
        "a completion routine of ReadFileEx runs the code that its read wrote over, from a file "
        "and from a pipe, 200 rounds each",
    },
};

#define JIT_CHECKS (sizeof k_checks / sizeof k_checks[0])

// The index of the check whose name is the text of the given length, or -1.
static int check_index(const char *text, size_t length) {
    for (size_t index = 0U; index < JIT_CHECKS; index++) {
        const char *name = k_checks[index].name;
        if (strlen(name) == length && strncmp(name, text, length) == 0) {
            return (int)index;
        }
    }
    return -1;
}

// Marks each check of a comma-separated list. Returns false at an empty or unknown name.
static bool mark_list(const char *list, bool selected[JIT_CHECKS], bool value) {
    const char *start = list;
    for (;;) {
        const char *end = start;
        while (*end != '\0' && *end != ',') {
            end++;
        }
        const int index = check_index(start, (size_t)(end - start));
        if (index < 0) {
            return false;
        }
        selected[index] = value;
        if (*end == '\0') {
            return true;
        }
        start = end + 1;
    }
}

static bool parse_selection(struct pp_test_run *run, int argc, char *const *argv,
                            bool selected[JIT_CHECKS]) {
    for (size_t index = 0U; index < JIT_CHECKS; index++) {
        selected[index] = true;
    }
    if (argc <= 1) {
        return true;
    }
    bool valid = false;
    if (argc == 3) {
        const bool only = strcmp(argv[1], "--only") == 0;
        if (only || strcmp(argv[1], "--skip") == 0) {
            for (size_t index = 0U; only && index < JIT_CHECKS; index++) {
                selected[index] = false;
            }
            valid = mark_list(argv[2], selected, only);
        }
    }
    return pp_test_check(run, valid,
                         "the arguments are --only or --skip and a comma-separated list of the "
                         "names of the checks");
}

bool pp_jit_run(struct pp_test_run *run, const char *area, int argc, char *const *argv) {
    bool selected[JIT_CHECKS];
    if (!parse_selection(run, argc, argv, selected) || !pp_jit_guard_install(run)) {
        return false;
    }
    bool hung = false;
    for (size_t index = 0U; index < JIT_CHECKS; index++) {
        const struct jit_check *check = &k_checks[index];
        struct pp_jit_env env = {run, area, check->name, 0U};
        if (!selected[index]) {
            pp_test_line(run, "%s: %s: skipped", area, check->name);
        } else if (!pp_jit_guard_run(&env, check->function, check->description)) {
            hung = true;
        }
    }
    if (!hung) {
        pp_jit_guard_remove();
    }
    return hung;
}

void pp_jit_end_process(int exit_code) {
    (void)TerminateProcess(GetCurrentProcess(), (UINT)exit_code);
}
