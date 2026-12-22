// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The byte emitter of the jit checks: instructions and unwind data written one byte at a time into
// memory that a check generates code in, x86-64 code in an x86-64 program and 32-bit x86 code in an
// i686 one. Every encoding is our own reading of the instruction formats in the Intel SDM volume 2
// and the AMD64 manual volume 3 (prefixes, REX, ModRM, SIB, displacements and immediates), and the
// unwind data follows the UNWIND_INFO and UNWIND_CODE formats of Microsoft Learn's "x64 exception
// handling".
//
// Most encodings are those of both targets. They differ in the REX prefix, which exists only in
// x86-64: with it an instruction gets a 64-bit operand or one of the registers R8 to R15. A
// function whose name says "reg" or "mem" instead of a size works on an operand of the program's
// width, 64 bits in x86-64 and 32 bits in i686.

#ifndef PP_JIT_EMIT_H
#define PP_JIT_EMIT_H

// jit_unwind_check.c, built with -fms-extensions, includes this header after others with the same
// includes, and with that flag clang-tidy's readability-duplicate-include reports them.
// NOLINTBEGIN(readability-duplicate-include)
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
// NOLINTEND(readability-duplicate-include)

// The general registers by their encoding numbers, the numbers that the unwind codes use too. In an
// i686 program, which has the first eight, the names mean EAX to EDI.
enum pp_jit_register {
    PP_JIT_RAX = 0,
    PP_JIT_RCX = 1,
    PP_JIT_RDX = 2,
    PP_JIT_RBX = 3,
    PP_JIT_RSP = 4,
    PP_JIT_RBP = 5,
    PP_JIT_RSI = 6,
    PP_JIT_RDI = 7,
    PP_JIT_R8 = 8,
    PP_JIT_R9 = 9,
    PP_JIT_R10 = 10,
    PP_JIT_R11 = 11,
    PP_JIT_R12 = 12,
    PP_JIT_R13 = 13,
    PP_JIT_R14 = 14,
    PP_JIT_R15 = 15,
};

// The condition codes of jcc that the checks use: the low nibble of the opcode 70+cc.
#define PP_JIT_CC_E 0x4U
#define PP_JIT_CC_NE 0x5U

// Where the next byte goes: size bytes from base, at offset at. A byte past the end, a rel8 or a
// rel32 that does not reach its target, or a list of unwind codes that does not fit sets
// overflow and writes nothing more, so that a check tests one flag after writing a function.
// The caller owns the memory.
struct pp_jit_emitter {
    uint8_t *base;
    size_t size;
    size_t at;
    bool overflow;
};

// Starts writing at base, which holds size bytes.
void pp_jit_emitter_init(struct pp_jit_emitter *emitter, uint8_t *base, size_t size);

// The raw writers: one byte, several, and little-endian 32-bit and 64-bit values.
void pp_jit_byte(struct pp_jit_emitter *emitter, uint8_t value);
void pp_jit_bytes(struct pp_jit_emitter *emitter, const uint8_t *bytes, size_t count);
void pp_jit_u32(struct pp_jit_emitter *emitter, uint32_t value);
void pp_jit_u64(struct pp_jit_emitter *emitter, uint64_t value);

// The offset of the next byte, and the address that an offset names.
size_t pp_jit_mark(const struct pp_jit_emitter *emitter);
uint8_t *pp_jit_address(const struct pp_jit_emitter *emitter, size_t offset);

// Fills the bytes up to offset with int3 (CC), so that a stray jump into a gap traps.
void pp_jit_pad_to(struct pp_jit_emitter *emitter, size_t offset);

// mov r32, imm32, and mov reg, imm with an immediate of the program's width. Each returns the
// offset of its immediate, which a check patches later.
size_t pp_jit_mov_r32_imm32(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                            uint32_t value);
size_t pp_jit_mov_reg_imm(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                          uintptr_t value);

// add r32, r32 and xor r32, r32.
void pp_jit_add_r32(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                    enum pp_jit_register source);
void pp_jit_xor_r32(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                    enum pp_jit_register source);

// ret.
void pp_jit_ret(struct pp_jit_emitter *emitter);

// call rel32 and jmp rel32 to an absolute address, which in an i686 program is always in reach.
// Each returns the offset of its rel32.
size_t pp_jit_call_rel32(struct pp_jit_emitter *emitter, uint64_t target);
size_t pp_jit_jmp_rel32(struct pp_jit_emitter *emitter, uint64_t target);

// call [slot], through the pointer at an absolute address: qword [rip + disp32] in x86-64 and
// dword [disp32] in i686.
void pp_jit_call_slot(struct pp_jit_emitter *emitter, uint64_t slot);

// push and pop of a general register.
void pp_jit_push(struct pp_jit_emitter *emitter, enum pp_jit_register reg);
void pp_jit_pop(struct pp_jit_emitter *emitter, enum pp_jit_register reg);

// sub rsp, imm8 and add rsp, imm8 (esp in i686), for sizes from 0 to 127.
void pp_jit_sub_rsp(struct pp_jit_emitter *emitter, uint8_t size);
void pp_jit_add_rsp(struct pp_jit_emitter *emitter, uint8_t size);

// movdqu [base + displacement], xmm.
void pp_jit_movdqu_store(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, unsigned xmm);

// mov [base + displacement], reg; mov [base + displacement], r32; and mov reg, [base +
// displacement].
void pp_jit_store_reg(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                      int32_t displacement, enum pp_jit_register source);
void pp_jit_store_r32(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                      int32_t displacement, enum pp_jit_register source);
void pp_jit_load_reg(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                     enum pp_jit_register base, int32_t displacement);

// inc dword [base + displacement] and inc mem [base + displacement].
void pp_jit_inc_m32(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement);
void pp_jit_inc_mem(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement);

// cmp r32, [base + displacement] and cmp dword [base + displacement], imm8.
void pp_jit_cmp_r32_m32(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                        enum pp_jit_register base, int32_t displacement);
void pp_jit_cmp_m32_imm8(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, int8_t value);

// dec reg, and div mem [base + displacement].
void pp_jit_dec_reg(struct pp_jit_emitter *emitter, enum pp_jit_register reg);
void pp_jit_div_mem(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement);

// jcc rel8 and jmp rel8 with the target left open: each returns the offset of its rel8, which
// pp_jit_link8 then points at a target offset, behind or ahead.
size_t pp_jit_jcc8(struct pp_jit_emitter *emitter, unsigned condition);
size_t pp_jit_jmp8(struct pp_jit_emitter *emitter);
void pp_jit_link8(struct pp_jit_emitter *emitter, size_t rel8, size_t target);

#ifdef __x86_64__

// call qword [base + displacement].
void pp_jit_call_memory(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                        int32_t displacement);

// jmp qword [rip + 0] followed by the 8-byte absolute target, a jump that reaches anywhere.
void pp_jit_jmp_absolute(struct pp_jit_emitter *emitter, uint64_t target);

// movq xmm, r64 and punpcklqdq xmm, xmm, with which a check loads 128 bits of a pattern.
void pp_jit_movq_xmm_r64(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register reg);
void pp_jit_punpcklqdq(struct pp_jit_emitter *emitter, unsigned target, unsigned source);

// movaps [base + displacement], xmm and movaps xmm, [base + displacement].
void pp_jit_movaps_store(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, unsigned xmm);
void pp_jit_movaps_load(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register base,
                        int32_t displacement);

// lea r64, [base + displacement].
void pp_jit_lea(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                enum pp_jit_register base, int32_t displacement);

// The unwind operations that the generated prologues use (UWOP_PUSH_NONVOL, UWOP_ALLOC_SMALL,
// UWOP_SET_FPREG and UWOP_SAVE_XMM128), and the flag of a termination handler
// (UNW_FLAG_UHANDLER).
#define PP_JIT_UWOP_PUSH_NONVOL 0U
#define PP_JIT_UWOP_ALLOC_SMALL 2U
#define PP_JIT_UWOP_SET_FPREG 3U
#define PP_JIT_UWOP_SAVE_XMM128 8U
#define PP_JIT_UNW_FLAG_UHANDLER 2U

// The most unwind-code slots that a list holds.
#define PP_JIT_UNWIND_SLOTS 16U

// The unwind codes of one prologue, recorded in the order of its instructions; an operation
// takes one slot or, for UWOP_SAVE_XMM128, two. pp_jit_unwind_info writes them in the reverse
// order, which the format asks for: descending offsets within the prologue.
struct pp_jit_unwind_codes {
    uint8_t slots[PP_JIT_UNWIND_SLOTS][2];
    uint8_t entry_slots[PP_JIT_UNWIND_SLOTS];
    unsigned slot_count;
    unsigned entry_count;
    bool overflow;
};

// Empties a list.
void pp_jit_unwind_begin(struct pp_jit_unwind_codes *codes);

// Each records one operation; offset is that of the end of its instruction from the start of
// the prologue.
void pp_jit_unwind_push(struct pp_jit_unwind_codes *codes, size_t offset, enum pp_jit_register reg);
void pp_jit_unwind_alloc_small(struct pp_jit_unwind_codes *codes, size_t offset, unsigned size);
void pp_jit_unwind_set_frame(struct pp_jit_unwind_codes *codes, size_t offset);
void pp_jit_unwind_save_xmm128(struct pp_jit_unwind_codes *codes, size_t offset, unsigned xmm,
                               unsigned frame_offset);

// Writes UNWIND_INFO at the emitter's offset: version 1 with flags, the prologue's size, the
// count of slots, the frame register and its scaled offset (0 and 0 for none), the codes, and
// one slot of padding when the count is odd. A handler's RVA and data follow, written by the
// caller with pp_jit_u32 and pp_jit_u64.
void pp_jit_unwind_info(struct pp_jit_emitter *emitter, size_t prolog_size, unsigned frame_register,
                        unsigned frame_offset_scaled, unsigned flags,
                        const struct pp_jit_unwind_codes *codes);

#else

// push imm32 and movdqu xmm, [base + displacement], with which a check loads 128 bits of a pattern.
void pp_jit_push_imm32(struct pp_jit_emitter *emitter, uint32_t value);
void pp_jit_movdqu_load(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register base,
                        int32_t displacement);

#endif

#endif
