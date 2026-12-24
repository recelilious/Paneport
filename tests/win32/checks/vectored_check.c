// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "vectored_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// An address in the first page of the address space, which neither Windows nor Wine maps.
#define PP_VECTORED_UNMAPPED ((ULONG_PTR)0x10U)

// The size of the blocks that the checks protect: four pages of Windows, which are one page of
// Apple silicon, so that no host page holds two protections. The faults happen at an offset in the
// block, so that an exception that names the page instead of the address shows.
#define PP_VECTORED_BLOCK 16384U
#define PP_VECTORED_PAGE 4096U
#define PP_VECTORED_OFFSET 0x48CU

// What the faulting instructions read and write: a value that the handler never sees, and one that
// a skipped read must leave alone.
#define PP_VECTORED_STORED 0x5AC31E97U
#define PP_VECTORED_UNTOUCHED 0x13579BDFU

// The codes of the raised exceptions, in the range that Windows leaves to applications.
#define PP_VECTORED_RAISED_CODE 0xE0505056UL
#define PP_VECTORED_ORDER_CODE 0xE0505057UL

// ExceptionInformation[0] of an access violation and of a guard page violation.
#define PP_VECTORED_READ ((ULONG_PTR)0U)
#define PP_VECTORED_WRITE ((ULONG_PTR)1U)

// The trap flag of the flags register, which raises a single step after the next instruction.
#define PP_VECTORED_TRAP_FLAG 0x100UL

// How long the check waits for its second thread.
#define PP_VECTORED_WAIT_MS 30000U

// The numbers that the three handlers of the order check write down.
#define PP_VECTORED_FIRST 1U
#define PP_VECTORED_MAIN 2U
#define PP_VECTORED_LAST 3U
#define PP_VECTORED_ORDER_MAX 4U

// The general registers but the stack pointer, in the order of register_slots.
#ifdef __x86_64__
#define PP_VECTORED_REGISTERS 15U
#else
#define PP_VECTORED_REGISTERS 7U
#endif

// Where the faulting instruction is and where the one after it is. The assembly writes both down
// before the fault.
struct fault_site {
    ULONG_PTR at;
    ULONG_PTR next;
};

// What pp_vectored_run_registers loads into the registers before its fault, and what it finds in
// them after the handler has continued it. The assembly below knows the layout of these two arrays.
struct register_run {
    ULONG_PTR loaded[PP_VECTORED_REGISTERS];
    ULONG_PTR found[PP_VECTORED_REGISTERS];
    // What the handler found in the context, and what it wrote there.
    ULONG_PTR reported[PP_VECTORED_REGISTERS];
    ULONG_PTR written[PP_VECTORED_REGISTERS];
};

// What the vectored handler does about the exception that a check expects.
enum answer {
    // Continue without changing anything, which runs a faulting instruction again.
    ANSWER_CONTINUE,
    // Continue after the instruction.
    ANSWER_SKIP,
    // Make the block writable, or commit it, and run the instruction again.
    ANSWER_MAKE_WRITABLE,
    ANSWER_COMMIT,
    // Exchange the registers and continue after the instruction.
    ANSWER_EXCHANGE_REGISTERS,
    // Leave the exception to the handlers after this one.
    ANSWER_LET_THROUGH,
};

// The exception that the running check expects, and what the handlers saw of it. A vectored handler
// and an unhandled exception filter get nothing but the exception, so this state is process-wide.
// One check uses it at a time, from the thread that faults.
struct watch {
    struct pp_test_run *run;

    bool armed;
    DWORD code;
    enum answer answer;
    // Whether the exception comes from a function of Windows, so that its address is not known.
    bool elsewhere;
    struct fault_site site;
    void *block;
    struct register_run *registers;

    unsigned seen;
    EXCEPTION_RECORD record;
    ULONG_PTR program_counter;
    DWORD flags;
    DWORD context_flags;
    DWORD thread;
    bool changed;
    unsigned filter_seen;
    unsigned order[PP_VECTORED_ORDER_MAX];
    unsigned order_count;
};

static struct watch g_watch;

static ULONG_PTR program_counter(const CONTEXT *context) {
#ifdef __x86_64__
    return context->Rip;
#else
    return context->Eip;
#endif
}

static void set_program_counter(CONTEXT *context, ULONG_PTR address) {
#ifdef __x86_64__
    context->Rip = address;
#else
    context->Eip = address;
#endif
}

// Forgets the last exception and expects one with this code.
static void expect(DWORD code, enum answer answer) {
    struct pp_test_run *run = g_watch.run;
    memset(&g_watch, 0, sizeof g_watch);
    g_watch.run = run;
    g_watch.code = code;
    g_watch.answer = answer;
    g_watch.armed = true;
}

// The same for an exception that a function of Windows raises.
static void expect_elsewhere(DWORD code, enum answer answer) {
    expect(code, answer);
    g_watch.elsewhere = true;
}

// Whether an exception is the one that the running check expects. The program counter may be that
// of the instruction or of the one after it: a wrong one of the two fails the check, which says
// more than an unhandled exception would.
static bool is_expected(const EXCEPTION_RECORD *record, const CONTEXT *context) {
    if (!g_watch.armed || record->ExceptionCode != g_watch.code) {
        return false;
    }
    if (g_watch.elsewhere) {
        return true;
    }
    const ULONG_PTR counter = program_counter(context);
    if (counter < g_watch.site.at) {
        return false;
    }
    return counter <= g_watch.site.next;
}

static void note_order(unsigned handler) {
    if (g_watch.order_count < PP_VECTORED_ORDER_MAX) {
        g_watch.order[g_watch.order_count] = handler;
        g_watch.order_count++;
    }
}

static void exchange_registers(CONTEXT *context, struct register_run *registers) {
#ifdef __x86_64__
    DWORD64 *const slots[PP_VECTORED_REGISTERS] = {
        &context->Rax, &context->Rbx, &context->Rcx, &context->Rdx, &context->Rsi,
        &context->Rdi, &context->Rbp, &context->R8,  &context->R9,  &context->R10,
        &context->R11, &context->R12, &context->R13, &context->R14, &context->R15,
    };
#else
    DWORD *const slots[PP_VECTORED_REGISTERS] = {
        &context->Eax, &context->Ebx, &context->Ecx, &context->Edx,
        &context->Esi, &context->Edi, &context->Ebp,
    };
#endif
    for (size_t index = 0U; index < PP_VECTORED_REGISTERS; index++) {
        registers->reported[index] = *slots[index];
        *slots[index] = registers->written[index];
    }
}

static LONG give_answer(CONTEXT *context) {
    DWORD before = 0U;
    switch (g_watch.answer) {
    case ANSWER_CONTINUE:
        return EXCEPTION_CONTINUE_EXECUTION;
    case ANSWER_SKIP:
        set_program_counter(context, g_watch.site.next);
        return EXCEPTION_CONTINUE_EXECUTION;
    case ANSWER_MAKE_WRITABLE:
        g_watch.changed =
            VirtualProtect(g_watch.block, PP_VECTORED_BLOCK, PAGE_READWRITE, &before) != FALSE;
        break;
    case ANSWER_COMMIT:
        g_watch.changed = VirtualAlloc(g_watch.block, PP_VECTORED_BLOCK, MEM_COMMIT,
                                       PAGE_READWRITE) == g_watch.block;
        break;
    case ANSWER_EXCHANGE_REGISTERS:
        exchange_registers(context, g_watch.registers);
        set_program_counter(context, g_watch.site.next);
        return EXCEPTION_CONTINUE_EXECUTION;
    case ANSWER_LET_THROUGH:
        return EXCEPTION_CONTINUE_SEARCH;
    }
    // The memory is as the instruction needs it now, or it is skipped: it cannot fault again.
    if (!g_watch.changed) {
        set_program_counter(context, g_watch.site.next);
    }
    return EXCEPTION_CONTINUE_EXECUTION;
}

// The handler of every check. It writes down what it sees and answers one exception for each check:
// a second one, or one that is not expected, goes on to unexpected_filter, which ends the program.
static LONG CALLBACK main_handler(EXCEPTION_POINTERS *pointers) {
    const EXCEPTION_RECORD *record = pointers->ExceptionRecord;
    CONTEXT *context = pointers->ContextRecord;
    if (!is_expected(record, context)) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    g_watch.seen++;
    if (g_watch.seen > 1U) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    g_watch.record = *record;
    g_watch.program_counter = program_counter(context);
    g_watch.flags = context->EFlags;
    g_watch.context_flags = context->ContextFlags;
    g_watch.thread = GetCurrentThreadId();
    note_order(PP_VECTORED_MAIN);
    return give_answer(context);
}

// Two more handlers, for the order check: the first one only looks, and the last one continues.
static LONG CALLBACK first_handler(EXCEPTION_POINTERS *pointers) {
    if (is_expected(pointers->ExceptionRecord, pointers->ContextRecord)) {
        note_order(PP_VECTORED_FIRST);
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

static LONG CALLBACK last_handler(EXCEPTION_POINTERS *pointers) {
    if (!is_expected(pointers->ExceptionRecord, pointers->ContextRecord)) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    note_order(PP_VECTORED_LAST);
    return EXCEPTION_CONTINUE_EXECUTION;
}

// Describes an exception, on a failure only, because it prints addresses.
static void describe(struct pp_test_run *run, const EXCEPTION_RECORD *record, ULONG_PTR counter) {
    const ULONG_PTR address = (ULONG_PTR)record->ExceptionAddress;
    // The record holds no more than its parameters; what follows them may be anything.
    ULONG_PTR information[2] = {0U, 0U};
    for (DWORD index = 0U; index < 2U && index < record->NumberParameters; index++) {
        information[index] = record->ExceptionInformation[index];
    }
    pp_test_line(
        run,
        "%s: the exception: code 0x%08lX, flags 0x%lX, %lu parameters, the first two 0x%llx "
        "and 0x%llx, address 0x%llx, program counter 0x%llx, expected instruction 0x%llx",
        run->program, record->ExceptionCode, record->ExceptionFlags, record->NumberParameters,
        (unsigned long long)information[0], (unsigned long long)information[1],
        (unsigned long long)address, (unsigned long long)counter,
        (unsigned long long)g_watch.site.at);
}

// The unhandled exception filter while the checks run. Every exception that a check expects is
// continued before it gets here, so this one is a failure, and the program cannot go on after it.
static LONG CALLBACK unexpected_filter(EXCEPTION_POINTERS *pointers) {
    struct pp_test_run *run = g_watch.run;
    pp_test_check(run, false, "every exception is one that a check expects, and comes once");
    describe(run, pointers->ExceptionRecord, program_counter(pointers->ContextRecord));
    ExitProcess((UINT)pp_test_finish(run, PP_TEST_EXIT_FAILURE));
}

// The filter of check_unhandled_filter, which skips the instruction that the vectored handler let
// through.
static LONG CALLBACK skipping_filter(EXCEPTION_POINTERS *pointers) {
    if (!is_expected(pointers->ExceptionRecord, pointers->ContextRecord) ||
        g_watch.filter_seen > 0U) {
        return unexpected_filter(pointers);
    }
    g_watch.filter_seen++;
    set_program_counter(pointers->ContextRecord, g_watch.site.next);
    return EXCEPTION_CONTINUE_EXECUTION;
}

// Writes down the addresses of the labels 1, at the faulting instruction, and 2, after it. Uses the
// accumulator.
#ifdef __x86_64__
#define PP_VECTORED_NOTE_SITE                                                                      \
    "leaq 1f(%%rip), %%rax\n\t"                                                                    \
    "movq %%rax, (%[site])\n\t"                                                                    \
    "leaq 2f(%%rip), %%rax\n\t"                                                                    \
    "movq %%rax, 8(%[site])\n\t"
#else
#define PP_VECTORED_NOTE_SITE                                                                      \
    "movl $1f, (%[site])\n\t"                                                                      \
    "movl $2f, 4(%[site])\n\t"
#endif

// The faulting instructions. Each function gives where its instruction is through g_watch.site. An
// address is a number here, because C knows no pointer that may fault.
// NOLINTBEGIN(portability-no-assembler): the test needs each instruction as written.
static uint32_t read_at(ULONG_PTR address) {
    uint32_t value = PP_VECTORED_UNTOUCHED;
    __asm__ volatile(PP_VECTORED_NOTE_SITE "1:\n\t"
                                           "movl (%[address]), %[value]\n"
                                           "2:"
                     : [value] "+r"(value)
                     : [address] "r"(address), [site] "r"(&g_watch.site)
                     : "eax", "memory", "cc");
    return value;
}

static void write_at(ULONG_PTR address, uint32_t value) {
    __asm__ volatile(PP_VECTORED_NOTE_SITE "1:\n\t"
                                           "movl %[value], (%[address])\n"
                                           "2:"
                     :
                     : [value] "r"(value), [address] "r"(address), [site] "r"(&g_watch.site)
                     : "eax", "memory", "cc");
}

static void divide_by(uint32_t divisor) {
    __asm__ volatile(PP_VECTORED_NOTE_SITE "movl $7, %%eax\n\t"
                                           "xorl %%edx, %%edx\n"
                                           "1:\n\t"
                                           "divl %[divisor]\n"
                                           "2:"
                     :
                     : [divisor] "r"(divisor), [site] "r"(&g_watch.site)
                     : "eax", "edx", "memory", "cc");
}

static void run_illegal_instruction(void) {
    __asm__ volatile(PP_VECTORED_NOTE_SITE "1:\n\t"
                                           "ud2\n"
                                           "2:"
                     :
                     : [site] "r"(&g_watch.site)
                     : "eax", "memory", "cc");
}

static void run_breakpoint(void) {
    __asm__ volatile(PP_VECTORED_NOTE_SITE "1:\n\t"
                                           "int3\n"
                                           "2:"
                     :
                     : [site] "r"(&g_watch.site)
                     : "eax", "memory", "cc");
}

// Sets the trap flag. The step ends after the instruction that follows the one that sets the flag,
// so the exception names the second nop, which has not run yet.
static void step_once(void) {
    __asm__ volatile(PP_VECTORED_NOTE_SITE
#ifdef __x86_64__
                     "pushfq\n\t"
                     "orl $0x100, (%%rsp)\n\t"
                     "popfq\n\t"
#else
                     "pushfl\n\t"
                     "orl $0x100, (%%esp)\n\t"
                     "popfl\n\t"
#endif
                     "nop\n"
                     "1:\n\t"
                     "nop\n"
                     "2:"
                     :
                     : [site] "r"(&g_watch.site)
                     : "eax", "memory", "cc");
}

// Loads every general register but the stack pointer from registers->loaded, runs an illegal
// instruction, and stores what the registers hold after it to registers->found. No compiler can
// keep a value of its own in a register meanwhile, so this is a function in assembly. The x86-64
// one describes the registers that it saves, as Windows requires, so that an exception that the
// handler does not take still finds the filter.
void pp_vectored_run_registers(struct register_run *registers, struct fault_site *site);

#ifdef __x86_64__
_Static_assert(offsetof(struct register_run, loaded) == 0U, "the assembly reads from offset 0");
_Static_assert(offsetof(struct register_run, found) == 120U, "the assembly writes from offset 120");
__asm__(".text\n"
        ".globl pp_vectored_run_registers\n"
        ".p2align 4\n"
        ".seh_proc pp_vectored_run_registers\n"
        "pp_vectored_run_registers:\n\t"
        "pushq %rbx\n\t"
        ".seh_pushreg %rbx\n\t"
        "pushq %rbp\n\t"
        ".seh_pushreg %rbp\n\t"
        "pushq %rsi\n\t"
        ".seh_pushreg %rsi\n\t"
        "pushq %rdi\n\t"
        ".seh_pushreg %rdi\n\t"
        "pushq %r12\n\t"
        ".seh_pushreg %r12\n\t"
        "pushq %r13\n\t"
        ".seh_pushreg %r13\n\t"
        "pushq %r14\n\t"
        ".seh_pushreg %r14\n\t"
        "pushq %r15\n\t"
        ".seh_pushreg %r15\n\t"
        "pushq %rcx\n\t"
        ".seh_stackalloc 8\n\t"
        ".seh_endprologue\n\t"
        "leaq 1f(%rip), %rax\n\t"
        "movq %rax, (%rdx)\n\t"
        "leaq 2f(%rip), %rax\n\t"
        "movq %rax, 8(%rdx)\n\t"
        "movq (%rcx), %rax\n\t"
        "movq 8(%rcx), %rbx\n\t"
        "movq 24(%rcx), %rdx\n\t"
        "movq 32(%rcx), %rsi\n\t"
        "movq 40(%rcx), %rdi\n\t"
        "movq 48(%rcx), %rbp\n\t"
        "movq 56(%rcx), %r8\n\t"
        "movq 64(%rcx), %r9\n\t"
        "movq 72(%rcx), %r10\n\t"
        "movq 80(%rcx), %r11\n\t"
        "movq 88(%rcx), %r12\n\t"
        "movq 96(%rcx), %r13\n\t"
        "movq 104(%rcx), %r14\n\t"
        "movq 112(%rcx), %r15\n\t"
        "movq 16(%rcx), %rcx\n"
        "1:\n\t"
        "ud2\n"
        "2:\n\t"
        // The accumulator takes the pointer that the prologue saved, once its own value is saved.
        "pushq %rax\n\t"
        "movq 8(%rsp), %rax\n\t"
        "movq %rbx, 128(%rax)\n\t"
        "movq %rcx, 136(%rax)\n\t"
        "movq %rdx, 144(%rax)\n\t"
        "movq %rsi, 152(%rax)\n\t"
        "movq %rdi, 160(%rax)\n\t"
        "movq %rbp, 168(%rax)\n\t"
        "movq %r8, 176(%rax)\n\t"
        "movq %r9, 184(%rax)\n\t"
        "movq %r10, 192(%rax)\n\t"
        "movq %r11, 200(%rax)\n\t"
        "movq %r12, 208(%rax)\n\t"
        "movq %r13, 216(%rax)\n\t"
        "movq %r14, 224(%rax)\n\t"
        "movq %r15, 232(%rax)\n\t"
        "popq %rcx\n\t"
        "movq %rcx, 120(%rax)\n\t"
        "addq $8, %rsp\n\t"
        "popq %r15\n\t"
        "popq %r14\n\t"
        "popq %r13\n\t"
        "popq %r12\n\t"
        "popq %rdi\n\t"
        "popq %rsi\n\t"
        "popq %rbp\n\t"
        "popq %rbx\n\t"
        "retq\n"
        ".seh_endproc\n");
#else
_Static_assert(offsetof(struct register_run, loaded) == 0U, "the assembly reads from offset 0");
_Static_assert(offsetof(struct register_run, found) == 28U, "the assembly writes from offset 28");
__asm__(".text\n"
        ".globl _pp_vectored_run_registers\n"
        ".p2align 4\n"
        "_pp_vectored_run_registers:\n\t"
        "pushl %ebx\n\t"
        "pushl %ebp\n\t"
        "pushl %esi\n\t"
        "pushl %edi\n\t"
        "movl 20(%esp), %ecx\n\t"
        "movl 24(%esp), %edx\n\t"
        "movl $1f, (%edx)\n\t"
        "movl $2f, 4(%edx)\n\t"
        "movl (%ecx), %eax\n\t"
        "movl 4(%ecx), %ebx\n\t"
        "movl 12(%ecx), %edx\n\t"
        "movl 16(%ecx), %esi\n\t"
        "movl 20(%ecx), %edi\n\t"
        "movl 24(%ecx), %ebp\n\t"
        "movl 8(%ecx), %ecx\n"
        "1:\n\t"
        "ud2\n"
        "2:\n\t"
        // The accumulator takes the first argument, once its own value is saved.
        "pushl %eax\n\t"
        "movl 24(%esp), %eax\n\t"
        "movl %ebx, 32(%eax)\n\t"
        "movl %ecx, 36(%eax)\n\t"
        "movl %edx, 40(%eax)\n\t"
        "movl %esi, 44(%eax)\n\t"
        "movl %edi, 48(%eax)\n\t"
        "movl %ebp, 52(%eax)\n\t"
        "popl %ecx\n\t"
        "movl %ecx, 28(%eax)\n\t"
        "popl %edi\n\t"
        "popl %esi\n\t"
        "popl %ebp\n\t"
        "popl %ebx\n\t"
        "retl\n");
#endif
// NOLINTEND(portability-no-assembler)

// A value that fills a register, different for each index and salt.
static ULONG_PTR value_for(size_t index, uint64_t salt) {
    return (ULONG_PTR)(((uint64_t)index + 1U) * (0x9E3779B97F4A7C15ULL ^ salt));
}

// Ends a check: describes the exception that the handler saw when something was wrong with it, and
// prints the verdict.
static bool finish(struct pp_test_run *run, const char *area, unsigned failures, const char *what) {
    g_watch.armed = false;
    const bool passed = run->failures == failures;
    if (!passed && g_watch.seen > 0U) {
        describe(run, &g_watch.record, g_watch.program_counter);
    }
    pp_test_line(run, "%s: %s: %s", area, what, pp_test_verdict(passed));
    return passed;
}

// What holds for every fault of an instruction of ours.
static void check_fault(struct pp_test_run *run, DWORD thread) {
    pp_test_check(run, g_watch.seen == 1U, "the instruction raises one exception");
    pp_test_check(run, (ULONG_PTR)g_watch.record.ExceptionAddress == g_watch.site.at,
                  "the exception names the address of its instruction");
    pp_test_check(run, g_watch.program_counter == g_watch.site.at,
                  "the program counter of the context is that of the instruction");
    pp_test_check(run, (g_watch.record.ExceptionFlags & EXCEPTION_NONCONTINUABLE) == 0U,
                  "the exception is continuable");
    pp_test_check(run, g_watch.thread == thread, "the handler runs on the thread that faulted");
}

// What an access violation and a guard page violation say of the access.
static void check_access(struct pp_test_run *run, ULONG_PTR access, ULONG_PTR address) {
    pp_test_check(run, g_watch.record.NumberParameters == 2U, "the exception has two parameters");
    pp_test_check(run, g_watch.record.ExceptionInformation[0] == access,
                  "the exception names the kind of access, a read or a write");
    pp_test_check(run, g_watch.record.ExceptionInformation[1] == address,
                  "the exception names the address of the access");
}

static bool check_unmapped_read(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_ACCESS_VIOLATION, ANSWER_SKIP);
    const uint32_t value = read_at(PP_VECTORED_UNMAPPED);
    check_fault(run, GetCurrentThreadId());
    check_access(run, PP_VECTORED_READ, PP_VECTORED_UNMAPPED);
    pp_test_check(run, value == PP_VECTORED_UNTOUCHED,
                  "the skipped read leaves its register alone");
    return finish(run, area, failures, "a read of an unmapped address, which the handler skipped");
}

// A block of its own, reserved and committed as the type says. The caller frees it.
static unsigned char *take_block(struct pp_test_run *run, DWORD type) {
    unsigned char *block = VirtualAlloc(NULL, PP_VECTORED_BLOCK, type, PAGE_READWRITE);
    pp_test_check(run, block != NULL, "VirtualAlloc gives a block");
    return block;
}

static void free_block(struct pp_test_run *run, unsigned char *block) {
    pp_test_check(run, VirtualFree(block, 0U, MEM_RELEASE) != FALSE, "the block can be freed");
}

static bool protect(struct pp_test_run *run, unsigned char *block, DWORD protection) {
    DWORD before = 0U;
    return pp_test_check(run,
                         VirtualProtect(block, PP_VECTORED_BLOCK, protection, &before) != FALSE,
                         "VirtualProtect changes the protection of the block");
}

// Writes to an address of the block that takes no write until the handler has given the answer.
static void write_with_answer(struct pp_test_run *run, unsigned char *block, enum answer answer) {
    unsigned char *target = block + PP_VECTORED_OFFSET;
    expect(EXCEPTION_ACCESS_VIOLATION, answer);
    g_watch.block = block;
    write_at((ULONG_PTR)target, PP_VECTORED_STORED);
    check_fault(run, GetCurrentThreadId());
    check_access(run, PP_VECTORED_WRITE, (ULONG_PTR)target);
    if (pp_test_check(run, g_watch.changed, "the handler lets the block take writes")) {
        uint32_t words[2] = {0U, 0U};
        memcpy(words, target, sizeof words);
        pp_test_check(run, words[0] == PP_VECTORED_STORED, "the continued write is in memory");
        pp_test_check(run, words[1] == 0U, "the memory after the write is still zero");
    }
}

static bool check_read_only_write(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    unsigned char *block = take_block(run, MEM_RESERVE | MEM_COMMIT);
    if (block != NULL) {
        if (protect(run, block, PAGE_READONLY)) {
            write_with_answer(run, block, ANSWER_MAKE_WRITABLE);
        }
        free_block(run, block);
    }
    return finish(run, area, failures,
                  "a write to a read-only page, which the handler made writable");
}

static bool check_reserved_write(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    unsigned char *block = take_block(run, MEM_RESERVE);
    if (block != NULL) {
        write_with_answer(run, block, ANSWER_COMMIT);
        free_block(run, block);
    }
    return finish(run, area, failures, "a write to reserved memory, which the handler committed");
}

static void read_guarded_block(struct pp_test_run *run, unsigned char *block) {
    const uint32_t stored = PP_VECTORED_STORED;
    unsigned char *target = block + PP_VECTORED_OFFSET;
    memcpy(target, &stored, sizeof stored);
    if (!protect(run, block, PAGE_READWRITE | PAGE_GUARD)) {
        return;
    }
    expect(EXCEPTION_GUARD_PAGE, ANSWER_CONTINUE);
    const uint32_t first = read_at((ULONG_PTR)target);
    check_fault(run, GetCurrentThreadId());
    check_access(run, PP_VECTORED_READ, (ULONG_PTR)target);
    pp_test_check(run, first == PP_VECTORED_STORED, "the continued read gives the stored value");
    // The second read writes its own site down; the one of the exception stays for its description.
    const struct fault_site site = g_watch.site;
    const uint32_t second = read_at((ULONG_PTR)target);
    g_watch.site = site;
    pp_test_check(run, second == PP_VECTORED_STORED, "the second read gives the stored value");
    pp_test_check(run, g_watch.seen == 1U, "the second read raises no exception");
    MEMORY_BASIC_INFORMATION information;
    memset(&information, 0, sizeof information);
    pp_test_check(run, VirtualQuery(target, &information, sizeof information) == sizeof information,
                  "VirtualQuery describes the page");
    pp_test_check(run, information.Protect == PAGE_READWRITE, "the page is no guard page any more");
}

static bool check_guard_page(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    unsigned char *block = take_block(run, MEM_RESERVE | MEM_COMMIT);
    if (block != NULL) {
        read_guarded_block(run, block);
        free_block(run, block);
    }
    return finish(run, area, failures, "a guard page, which raised one exception and no second");
}

// Reads and writes the data on both sides of one guard page of 4 KiB. All of it lies on one page of
// a host whose pages have 16 KiB, where the guard cannot be kept but must raise nothing.
static void use_data_beside_guard(struct pp_test_run *run, unsigned char *block) {
    const uint32_t stored = PP_VECTORED_STORED;
    unsigned char *before = block + PP_VECTORED_OFFSET;
    unsigned char *after = block + PP_VECTORED_BLOCK - sizeof stored;
    memcpy(before, &stored, sizeof stored);
    DWORD old = 0U;
    if (!pp_test_check(run,
                       VirtualProtect(block + PP_VECTORED_PAGE, PP_VECTORED_PAGE,
                                      PAGE_READWRITE | PAGE_GUARD, &old) != FALSE,
                       "VirtualProtect makes one page of the block a guard page")) {
        return;
    }
    expect(EXCEPTION_GUARD_PAGE, ANSWER_CONTINUE);
    const uint32_t first = read_at((ULONG_PTR)before);
    write_at((ULONG_PTR)after, stored);
    const uint32_t second = read_at((ULONG_PTR)after);
    pp_test_check(run, first == stored, "the data before the guard page can be read");
    pp_test_check(run, second == stored, "the data after the guard page can be written");
    pp_test_check(run, g_watch.seen == 0U, "the data beside a guard page raises no exception");
}

static bool check_beside_guard(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    unsigned char *block = take_block(run, MEM_RESERVE | MEM_COMMIT);
    if (block != NULL) {
        use_data_beside_guard(run, block);
        free_block(run, block);
    }
    return finish(run, area, failures, "data beside a guard page, which raised no exception");
}

static bool check_divide(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_INT_DIVIDE_BY_ZERO, ANSWER_SKIP);
    divide_by(0U);
    check_fault(run, GetCurrentThreadId());
    return finish(run, area, failures, "an integer divide by zero, which the handler skipped");
}

static bool check_illegal_instruction(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_ILLEGAL_INSTRUCTION, ANSWER_SKIP);
    run_illegal_instruction();
    check_fault(run, GetCurrentThreadId());
    return finish(run, area, failures, "an illegal instruction, which the handler skipped");
}

// The processor's own program counter is after a breakpoint when it traps, and Windows moves it
// back, so the exception and the context both name the instruction, for x86-64 and for i686.
static bool check_breakpoint(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_BREAKPOINT, ANSWER_SKIP);
    run_breakpoint();
    check_fault(run, GetCurrentThreadId());
    return finish(run, area, failures, "a breakpoint, which the handler skipped");
}

// Windows clears the trap flag in the context, so a handler that continues steps no further.
static bool check_single_step(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_SINGLE_STEP, ANSWER_CONTINUE);
    step_once();
    check_fault(run, GetCurrentThreadId());
    pp_test_check(run, (g_watch.flags & PP_VECTORED_TRAP_FLAG) == 0U,
                  "the trap flag is clear in the context");
    return finish(run, area, failures, "a single step, after which the program ran on");
}

static bool check_registers(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    struct register_run registers;
    memset(&registers, 0, sizeof registers);
    for (size_t index = 0U; index < PP_VECTORED_REGISTERS; index++) {
        registers.loaded[index] = value_for(index, 0U);
        registers.written[index] = value_for(index, UINT64_MAX);
    }
    expect(EXCEPTION_ILLEGAL_INSTRUCTION, ANSWER_EXCHANGE_REGISTERS);
    g_watch.registers = &registers;
    pp_vectored_run_registers(&registers, &g_watch.site);
    check_fault(run, GetCurrentThreadId());
    pp_test_check(run, (g_watch.context_flags & CONTEXT_CONTROL) == CONTEXT_CONTROL,
                  "the context says that it holds the control registers");
    pp_test_check(run, (g_watch.context_flags & CONTEXT_INTEGER) == CONTEXT_INTEGER,
                  "the context says that it holds the general registers");
    for (size_t index = 0U; index < PP_VECTORED_REGISTERS; index++) {
        if (!pp_test_check(run, registers.reported[index] == registers.loaded[index],
                           "the context holds the value of each register") ||
            !pp_test_check(run, registers.found[index] == registers.written[index],
                           "each register holds the value that the handler wrote")) {
            pp_test_line(run,
                         "%s: register %u: loaded 0x%llx, reported 0x%llx, written 0x%llx, "
                         "found 0x%llx",
                         run->program, (unsigned)index, (unsigned long long)registers.loaded[index],
                         (unsigned long long)registers.reported[index],
                         (unsigned long long)registers.written[index],
                         (unsigned long long)registers.found[index]);
        }
    }
    return finish(run, area, failures,
                  "the general registers of the context, which the handler read and changed");
}

static bool check_raise(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    ULONG_PTR arguments[EXCEPTION_MAXIMUM_PARAMETERS];
    for (size_t index = 0U; index < EXCEPTION_MAXIMUM_PARAMETERS; index++) {
        arguments[index] = value_for(index, 0U);
    }
    expect_elsewhere(PP_VECTORED_RAISED_CODE, ANSWER_CONTINUE);
    RaiseException(PP_VECTORED_RAISED_CODE, 0U, EXCEPTION_MAXIMUM_PARAMETERS, arguments);
    pp_test_check(run, g_watch.seen == 1U, "the handler sees the raised exception once");
    pp_test_check(run, (g_watch.record.ExceptionFlags & EXCEPTION_NONCONTINUABLE) == 0U,
                  "the raised exception is continuable");
    pp_test_check(run, g_watch.record.NumberParameters == EXCEPTION_MAXIMUM_PARAMETERS,
                  "the raised exception keeps the number of its arguments");
    pp_test_check(run,
                  memcmp(g_watch.record.ExceptionInformation, arguments, sizeof arguments) == 0,
                  "the raised exception keeps its arguments");
    return finish(run, area, failures,
                  "RaiseException with 15 arguments, which the handler continued");
}

// A probe of Windows that has to find a bad address: the vectored handler sees the fault first and
// lets it through, and the handler in the probe's own frame ends it.
static void check_probe(struct pp_test_run *run, BOOL bad, ULONG_PTR access, ULONG_PTR address) {
    pp_test_check(run, bad != FALSE, "the probe finds the bad address");
    pp_test_check(run, g_watch.seen == 1U, "the handler sees the fault of the probe once");
    check_access(run, access, address);
}

static void probe_block(struct pp_test_run *run, unsigned char *block) {
    unsigned char *target = block + PP_VECTORED_OFFSET;
    expect_elsewhere(EXCEPTION_ACCESS_VIOLATION, ANSWER_LET_THROUGH);
    pp_test_check(run, IsBadReadPtr(target, 1U) == FALSE, "IsBadReadPtr finds a good address");
    pp_test_check(run, IsBadWritePtr(target, 1U) == FALSE, "IsBadWritePtr finds a good address");
    pp_test_check(run, g_watch.seen == 0U, "a probe of a good address raises no exception");
    if (protect(run, block, PAGE_READONLY)) {
        expect_elsewhere(EXCEPTION_ACCESS_VIOLATION, ANSWER_LET_THROUGH);
        const BOOL bad = IsBadWritePtr(target, 1U);
        check_probe(run, bad, PP_VECTORED_WRITE, (ULONG_PTR)target);
    }
}

static bool check_probes(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect_elsewhere(EXCEPTION_ACCESS_VIOLATION, ANSWER_LET_THROUGH);
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the address is meant to be bad.
    const BOOL bad = IsBadReadPtr((const void *)PP_VECTORED_UNMAPPED, 1U);
    check_probe(run, bad, PP_VECTORED_READ, PP_VECTORED_UNMAPPED);
    unsigned char *block = take_block(run, MEM_RESERVE | MEM_COMMIT);
    if (block != NULL) {
        probe_block(run, block);
        free_block(run, block);
    }
    return finish(run, area, failures,
                  "IsBadReadPtr and IsBadWritePtr, which caught what the handler let through");
}

static bool check_unhandled_filter(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    pp_test_check(run, SetUnhandledExceptionFilter(skipping_filter) == unexpected_filter,
                  "SetUnhandledExceptionFilter returns the filter that it replaces");
    expect(EXCEPTION_ACCESS_VIOLATION, ANSWER_LET_THROUGH);
    const uint32_t value = read_at(PP_VECTORED_UNMAPPED);
    check_fault(run, GetCurrentThreadId());
    check_access(run, PP_VECTORED_READ, PP_VECTORED_UNMAPPED);
    pp_test_check(run, g_watch.filter_seen == 1U, "the filter gets the exception once");
    pp_test_check(run, value == PP_VECTORED_UNTOUCHED,
                  "the skipped read leaves its register alone");
    pp_test_check(run, SetUnhandledExceptionFilter(unexpected_filter) == skipping_filter,
                  "SetUnhandledExceptionFilter returns the filter of the check");
    return finish(run, area, failures,
                  "the unhandled exception filter, which skipped what the handler let through");
}

static DWORD WINAPI read_unmapped_on_thread(void *parameter) {
    (void)parameter;
    return read_at(PP_VECTORED_UNMAPPED);
}

static bool check_second_thread(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    expect(EXCEPTION_ACCESS_VIOLATION, ANSWER_SKIP);
    DWORD id = 0U;
    HANDLE thread = CreateThread(NULL, 0U, read_unmapped_on_thread, NULL, 0U, &id);
    if (pp_test_check(run, thread != NULL, "CreateThread starts a second thread")) {
        const bool ended = WaitForSingleObject(thread, PP_VECTORED_WAIT_MS) == WAIT_OBJECT_0;
        pp_test_check(run, ended, "the second thread ends");
        DWORD value = 0U;
        pp_test_check(run, GetExitCodeThread(thread, &value) != FALSE,
                      "the thread has an exit code");
        pp_test_check(run, value == PP_VECTORED_UNTOUCHED,
                      "the skipped read leaves its register alone");
        pp_test_check(run, id != GetCurrentThreadId(), "the second thread has an id of its own");
        check_fault(run, id);
        check_access(run, PP_VECTORED_READ, PP_VECTORED_UNMAPPED);
        CloseHandle(thread);
    }
    return finish(run, area, failures,
                  "a read of an unmapped address on a second thread, which the handler skipped");
}

static bool order_is(const unsigned *order, unsigned count) {
    if (g_watch.order_count != count) {
        return false;
    }
    return memcmp(g_watch.order, order, count * sizeof *order) == 0;
}

// The handlers are added in another order than they must run in.
static bool check_order(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    PVOID last = AddVectoredExceptionHandler(0U, last_handler);
    PVOID first = AddVectoredExceptionHandler(1U, first_handler);
    pp_test_check(run, last != NULL, "AddVectoredExceptionHandler adds a last handler");
    pp_test_check(run, first != NULL, "AddVectoredExceptionHandler adds a first handler");
    if (last != NULL && first != NULL) {
        const unsigned all[] = {PP_VECTORED_FIRST, PP_VECTORED_MAIN, PP_VECTORED_LAST};
        expect_elsewhere(PP_VECTORED_ORDER_CODE, ANSWER_LET_THROUGH);
        RaiseException(PP_VECTORED_ORDER_CODE, 0U, 0U, NULL);
        pp_test_check(run, order_is(all, 3U),
                      "the first, the main and the last handler run in turn");
    }
    if (first != NULL) {
        pp_test_check(run, RemoveVectoredExceptionHandler(first) != 0U,
                      "RemoveVectoredExceptionHandler removes the first handler");
    }
    if (last != NULL) {
        pp_test_check(run, RemoveVectoredExceptionHandler(last) != 0U,
                      "RemoveVectoredExceptionHandler removes the last handler");
    }
    const unsigned one[] = {PP_VECTORED_MAIN};
    expect_elsewhere(PP_VECTORED_ORDER_CODE, ANSWER_CONTINUE);
    RaiseException(PP_VECTORED_ORDER_CODE, 0U, 0U, NULL);
    pp_test_check(run, order_is(one, 1U), "a removed handler does not run");
    return finish(run, area, failures,
                  "a first and a last handler, which ran in order until they were removed");
}

#ifdef __i386__

// The first address above 2 GiB. A 32-bit program that is linked large address aware may use the
// memory there, and an address that is sign-extended on its way into the exception goes wrong
// there.
#define PP_VECTORED_TWO_GIB 0x80000000U

static bool is_large_address_aware(void) {
    const unsigned char *image = (const unsigned char *)GetModuleHandleW(NULL);
    if (image == NULL) {
        return false;
    }
    IMAGE_DOS_HEADER dos;
    memcpy(&dos, image, sizeof dos);
    IMAGE_NT_HEADERS32 headers;
    memcpy(&headers, image + dos.e_lfanew, sizeof headers);
    return (headers.FileHeader.Characteristics & IMAGE_FILE_LARGE_ADDRESS_AWARE) != 0U;
}

static bool check_high_write(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    unsigned char *block = NULL;
    if (pp_test_check(run, is_large_address_aware(), "the program is linked large address aware")) {
        block = take_block(run, MEM_RESERVE | MEM_COMMIT | MEM_TOP_DOWN);
    }
    if (block != NULL) {
        pp_test_check(run, (ULONG_PTR)block >= PP_VECTORED_TWO_GIB,
                      "VirtualAlloc with MEM_TOP_DOWN gives a block above 2 GiB");
        if (protect(run, block, PAGE_READONLY)) {
            write_with_answer(run, block, ANSWER_MAKE_WRITABLE);
        }
        free_block(run, block);
    }
    return finish(run, area, failures,
                  "a write to a read-only page above 2 GiB, which the handler made writable");
}

#endif

bool pp_vectored_check(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    memset(&g_watch, 0, sizeof g_watch);
    g_watch.run = run;
    LPTOP_LEVEL_EXCEPTION_FILTER filter = SetUnhandledExceptionFilter(unexpected_filter);
    PVOID handler = AddVectoredExceptionHandler(1U, main_handler);
    if (pp_test_check(run, handler != NULL, "AddVectoredExceptionHandler adds the main handler")) {
        check_unmapped_read(run, area);
        check_read_only_write(run, area);
        check_reserved_write(run, area);
        check_guard_page(run, area);
        check_beside_guard(run, area);
        check_divide(run, area);
        check_illegal_instruction(run, area);
        check_breakpoint(run, area);
        check_single_step(run, area);
        check_registers(run, area);
        check_raise(run, area);
        check_probes(run, area);
        check_unhandled_filter(run, area);
        check_second_thread(run, area);
        check_order(run, area);
#ifdef __i386__
        check_high_write(run, area);
#endif
        pp_test_check(run, RemoveVectoredExceptionHandler(handler) != 0U,
                      "RemoveVectoredExceptionHandler removes the main handler");
    }
    SetUnhandledExceptionFilter(filter);
    return run->failures == failures;
}
