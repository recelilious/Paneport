// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit_emit.h"

// The instruction bytes, by the names of the Intel SDM volume 2's opcode tables.
#define OP_REX 0x40U
#define OP_REX_W 0x08U
#define OP_REX_R 0x04U
#define OP_REX_B 0x01U
#define OP_OPERAND_SIZE 0x66U
#define OP_REP 0xF3U
#define OP_TWO_BYTE 0x0FU
#define OP_ADD_RM32_R32 0x01U
#define OP_XOR_RM32_R32 0x31U
#define OP_CMP_R32_RM32 0x3BU
#define OP_PUSH_R 0x50U
#define OP_POP_R 0x58U
#define OP_PUSH_IMM32 0x68U
#define OP_JCC_REL8 0x70U
#define OP_GROUP1_RM_IMM8 0x83U
#define OP_MOV_RM_R 0x89U
#define OP_MOV_R_RM 0x8BU
#define OP_LEA 0x8DU
#define OP_MOV_R_IMM 0xB8U
#define OP_RET 0xC3U
#define OP_INT3 0xCCU
#define OP_CALL_REL32 0xE8U
#define OP_JMP_REL32 0xE9U
#define OP_JMP_REL8 0xEBU
#define OP_GROUP3_RM 0xF7U
#define OP_GROUP5_RM 0xFFU
#define OP_MOVAPS_LOAD 0x28U
#define OP_MOVAPS_STORE 0x29U
#define OP_PUNPCKLQDQ 0x6CU
#define OP_MOVQ_XMM_RM 0x6EU
#define OP_MOVDQU_LOAD 0x6FU
#define OP_MOVDQU_STORE 0x7FU

// The /digit of an opcode group: the ModRM reg field that selects the operation.
#define DIGIT_ADD 0U
#define DIGIT_INC 0U
#define DIGIT_DEC 1U
#define DIGIT_CALL 2U
#define DIGIT_JMP 4U
#define DIGIT_SUB 5U
#define DIGIT_DIV 6U
#define DIGIT_CMP 7U

// ModRM: mod in bits 7-6, reg in 5-3, rm in 2-0. mod 0, 1 and 2 address memory with no
// displacement, disp8 and disp32; mod 3 names a register. rm 4 asks for a SIB byte, and rm 5 with
// mod 0 is a disp32 alone, relative to RIP in x86-64 and an absolute address in i686; the SIB byte
// 0x24 means base RSP (or R12) and no index.
#define MOD_INDIRECT 0U
#define MOD_DISP8 1U
#define MOD_DISP32 2U
#define MOD_REGISTER 3U
#define RM_SIB 4U
#define RM_DISP32 5U
#define SIB_NO_INDEX 0x24U

void pp_jit_emitter_init(struct pp_jit_emitter *emitter, uint8_t *base, size_t size) {
    emitter->base = base;
    emitter->size = size;
    emitter->at = 0U;
    emitter->overflow = false;
}

void pp_jit_byte(struct pp_jit_emitter *emitter, uint8_t value) {
    if (emitter->overflow || emitter->at >= emitter->size) {
        emitter->overflow = true;
        return;
    }
    emitter->base[emitter->at] = value;
    emitter->at++;
}

void pp_jit_bytes(struct pp_jit_emitter *emitter, const uint8_t *bytes, size_t count) {
    for (size_t index = 0U; index < count; index++) {
        pp_jit_byte(emitter, bytes[index]);
    }
}

void pp_jit_u32(struct pp_jit_emitter *emitter, uint32_t value) {
    for (unsigned shift = 0U; shift < 32U; shift += 8U) {
        pp_jit_byte(emitter, (uint8_t)(value >> shift));
    }
}

void pp_jit_u64(struct pp_jit_emitter *emitter, uint64_t value) {
    for (unsigned shift = 0U; shift < 64U; shift += 8U) {
        pp_jit_byte(emitter, (uint8_t)(value >> shift));
    }
}

size_t pp_jit_mark(const struct pp_jit_emitter *emitter) { return emitter->at; }

uint8_t *pp_jit_address(const struct pp_jit_emitter *emitter, size_t offset) {
    return emitter->base + offset;
}

void pp_jit_pad_to(struct pp_jit_emitter *emitter, size_t offset) {
    if (offset < emitter->at) {
        emitter->overflow = true;
        return;
    }
    while (emitter->at < offset && !emitter->overflow) {
        pp_jit_byte(emitter, OP_INT3);
    }
}

// The address of the next byte, for the displacements that count from the end of an
// instruction.
static uint64_t next_address(const struct pp_jit_emitter *emitter) {
    return (uint64_t)(uintptr_t)(emitter->base + emitter->at);
}

// A REX prefix when the instruction needs one: W for an operand of the program's width, R for a
// ModRM reg of 8 or more, B for a ModRM rm (or opcode register) of 8 or more. An i686 program has
// none, since 40 to 4F are other instructions there: its width is that of the plain opcodes, and it
// has no register above 7.
static void emit_rex(struct pp_jit_emitter *emitter, bool wide, unsigned reg, unsigned rm) {
#ifdef __x86_64__
    unsigned rex = OP_REX;
    if (wide) {
        rex |= OP_REX_W;
    }
    if ((reg & 8U) != 0U) {
        rex |= OP_REX_R;
    }
    if ((rm & 8U) != 0U) {
        rex |= OP_REX_B;
    }
    if (rex != OP_REX) {
        pp_jit_byte(emitter, (uint8_t)rex);
    }
#else
    (void)wide;
    if (((reg | rm) & 8U) != 0U) {
        emitter->overflow = true;
    }
#endif
}

static uint8_t modrm(unsigned mod, unsigned reg, unsigned rm) {
    return (uint8_t)((mod << 6U) | ((reg & 7U) << 3U) | (rm & 7U));
}

// The ModRM, SIB and displacement of [base + displacement]: no displacement when it is 0 and the
// base is not RBP or R13 (whose mod 0 form means something else), disp8 when it fits, disp32
// otherwise.
static void emit_memory_operand(struct pp_jit_emitter *emitter, unsigned reg, unsigned base,
                                int32_t displacement) {
    unsigned mod = MOD_DISP32;
    if (displacement == 0 && (base & 7U) != RM_DISP32) {
        mod = MOD_INDIRECT;
    } else if (displacement >= INT8_MIN && displacement <= INT8_MAX) {
        mod = MOD_DISP8;
    }
    pp_jit_byte(emitter, modrm(mod, reg, base));
    if ((base & 7U) == RM_SIB) {
        pp_jit_byte(emitter, SIB_NO_INDEX);
    }
    if (mod == MOD_DISP8) {
        pp_jit_byte(emitter, (uint8_t)(int8_t)displacement);
    } else if (mod == MOD_DISP32) {
        pp_jit_u32(emitter, (uint32_t)displacement);
    }
}

// An instruction with a memory operand: an optional legacy prefix (0 for none), REX, the
// opcode (after 0F when two_byte is set), then the operand. reg is a register number or a /digit.
struct memory_form {
    uint8_t prefix;
    bool wide;
    bool two_byte;
    uint8_t opcode;
};

static void emit_memory(struct pp_jit_emitter *emitter, struct memory_form form, unsigned reg,
                        unsigned base, int32_t displacement) {
    if (form.prefix != 0U) {
        pp_jit_byte(emitter, form.prefix);
    }
    emit_rex(emitter, form.wide, reg, base);
    if (form.two_byte) {
        pp_jit_byte(emitter, OP_TWO_BYTE);
    }
    pp_jit_byte(emitter, form.opcode);
    emit_memory_operand(emitter, reg, base, displacement);
}

// The same with a register operand in rm (mod 3).
static void emit_register(struct pp_jit_emitter *emitter, struct memory_form form, unsigned reg,
                          unsigned rm) {
    if (form.prefix != 0U) {
        pp_jit_byte(emitter, form.prefix);
    }
    emit_rex(emitter, form.wide, reg, rm);
    if (form.two_byte) {
        pp_jit_byte(emitter, OP_TWO_BYTE);
    }
    pp_jit_byte(emitter, form.opcode);
    pp_jit_byte(emitter, modrm(MOD_REGISTER, reg, rm));
}

size_t pp_jit_mov_r32_imm32(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                            uint32_t value) {
    // B8+rd id, with REX.B for R8D to R15D.
    emit_rex(emitter, false, 0U, (unsigned)reg);
    pp_jit_byte(emitter, (uint8_t)(OP_MOV_R_IMM + ((unsigned)reg & 7U)));
    size_t immediate = pp_jit_mark(emitter);
    pp_jit_u32(emitter, value);
    return immediate;
}

size_t pp_jit_mov_reg_imm(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                          uintptr_t value) {
#ifdef __x86_64__
    // REX.W B8+rd io.
    emit_rex(emitter, true, 0U, (unsigned)reg);
    pp_jit_byte(emitter, (uint8_t)(OP_MOV_R_IMM + ((unsigned)reg & 7U)));
    size_t immediate = pp_jit_mark(emitter);
    pp_jit_u64(emitter, value);
    return immediate;
#else
    return pp_jit_mov_r32_imm32(emitter, reg, value);
#endif
}

void pp_jit_add_r32(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                    enum pp_jit_register source) {
    // 01 /r: ADD r/m32, r32.
    const struct memory_form form = {0U, false, false, OP_ADD_RM32_R32};
    emit_register(emitter, form, (unsigned)source, (unsigned)target);
}

void pp_jit_xor_r32(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                    enum pp_jit_register source) {
    // 31 /r: XOR r/m32, r32.
    const struct memory_form form = {0U, false, false, OP_XOR_RM32_R32};
    emit_register(emitter, form, (unsigned)source, (unsigned)target);
}

void pp_jit_ret(struct pp_jit_emitter *emitter) { pp_jit_byte(emitter, OP_RET); }

// The rel32 of a jump or call whose 4 bytes start at the next byte. In x86-64 a target beyond
// 2 GiB overflows; in i686 the sum wraps at 4 GiB, so every target is in reach.
static void emit_rel32(struct pp_jit_emitter *emitter, uint64_t target) {
    const int64_t distance = (int64_t)(target - (next_address(emitter) + 4U));
#ifdef __x86_64__
    if (distance < INT32_MIN || distance > INT32_MAX) {
        emitter->overflow = true;
        return;
    }
#endif
    pp_jit_u32(emitter, (uint32_t)distance);
}

size_t pp_jit_call_rel32(struct pp_jit_emitter *emitter, uint64_t target) {
    pp_jit_byte(emitter, OP_CALL_REL32);
    size_t rel32 = pp_jit_mark(emitter);
    emit_rel32(emitter, target);
    return rel32;
}

size_t pp_jit_jmp_rel32(struct pp_jit_emitter *emitter, uint64_t target) {
    pp_jit_byte(emitter, OP_JMP_REL32);
    size_t rel32 = pp_jit_mark(emitter);
    emit_rel32(emitter, target);
    return rel32;
}

void pp_jit_call_slot(struct pp_jit_emitter *emitter, uint64_t slot) {
    // FF /2 with mod 0 and rm 5: CALL qword [rip + disp32] in x86-64, CALL dword [disp32] in i686.
    pp_jit_byte(emitter, OP_GROUP5_RM);
    pp_jit_byte(emitter, modrm(MOD_INDIRECT, DIGIT_CALL, RM_DISP32));
#ifdef __x86_64__
    emit_rel32(emitter, slot);
#else
    pp_jit_u32(emitter, (uint32_t)slot);
#endif
}

void pp_jit_push(struct pp_jit_emitter *emitter, enum pp_jit_register reg) {
    // 50+rd, with REX.B (41) for R8 to R15.
    emit_rex(emitter, false, 0U, (unsigned)reg);
    pp_jit_byte(emitter, (uint8_t)(OP_PUSH_R + ((unsigned)reg & 7U)));
}

void pp_jit_pop(struct pp_jit_emitter *emitter, enum pp_jit_register reg) {
    // 58+rd, with REX.B (41) for R8 to R15.
    emit_rex(emitter, false, 0U, (unsigned)reg);
    pp_jit_byte(emitter, (uint8_t)(OP_POP_R + ((unsigned)reg & 7U)));
}

// REX.W 83 /digit ib on RSP: 48 83 EC ib for sub, 48 83 C4 ib for add, without the 48 in i686.
static void emit_rsp_imm8(struct pp_jit_emitter *emitter, unsigned digit, uint8_t size) {
    if (size > (uint8_t)INT8_MAX) {
        emitter->overflow = true;
        return;
    }
    const struct memory_form form = {0U, true, false, OP_GROUP1_RM_IMM8};
    emit_register(emitter, form, digit, PP_JIT_RSP);
    pp_jit_byte(emitter, size);
}

void pp_jit_sub_rsp(struct pp_jit_emitter *emitter, uint8_t size) {
    emit_rsp_imm8(emitter, DIGIT_SUB, size);
}

void pp_jit_add_rsp(struct pp_jit_emitter *emitter, uint8_t size) {
    emit_rsp_imm8(emitter, DIGIT_ADD, size);
}

void pp_jit_movdqu_store(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, unsigned xmm) {
    // F3 0F 7F /r: MOVDQU xmm2/m128, xmm1.
    const struct memory_form form = {OP_REP, false, true, OP_MOVDQU_STORE};
    emit_memory(emitter, form, xmm, (unsigned)base, displacement);
}

void pp_jit_store_reg(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                      int32_t displacement, enum pp_jit_register source) {
    // REX.W 89 /r: MOV r/m64, r64; 89 /r: MOV r/m32, r32 in i686.
    const struct memory_form form = {0U, true, false, OP_MOV_RM_R};
    emit_memory(emitter, form, (unsigned)source, (unsigned)base, displacement);
}

void pp_jit_store_r32(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                      int32_t displacement, enum pp_jit_register source) {
    // 89 /r: MOV r/m32, r32.
    const struct memory_form form = {0U, false, false, OP_MOV_RM_R};
    emit_memory(emitter, form, (unsigned)source, (unsigned)base, displacement);
}

void pp_jit_load_reg(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                     enum pp_jit_register base, int32_t displacement) {
    // REX.W 8B /r: MOV r64, r/m64; 8B /r: MOV r32, r/m32 in i686.
    const struct memory_form form = {0U, true, false, OP_MOV_R_RM};
    emit_memory(emitter, form, (unsigned)target, (unsigned)base, displacement);
}

void pp_jit_inc_m32(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement) {
    // FF /0: INC r/m32.
    const struct memory_form form = {0U, false, false, OP_GROUP5_RM};
    emit_memory(emitter, form, DIGIT_INC, (unsigned)base, displacement);
}

void pp_jit_inc_mem(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement) {
    // REX.W FF /0: INC r/m64; FF /0: INC r/m32 in i686.
    const struct memory_form form = {0U, true, false, OP_GROUP5_RM};
    emit_memory(emitter, form, DIGIT_INC, (unsigned)base, displacement);
}

void pp_jit_cmp_r32_m32(struct pp_jit_emitter *emitter, enum pp_jit_register reg,
                        enum pp_jit_register base, int32_t displacement) {
    // 3B /r: CMP r32, r/m32.
    const struct memory_form form = {0U, false, false, OP_CMP_R32_RM32};
    emit_memory(emitter, form, (unsigned)reg, (unsigned)base, displacement);
}

void pp_jit_cmp_m32_imm8(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, int8_t value) {
    // 83 /7 ib: CMP r/m32, imm8 (sign-extended).
    const struct memory_form form = {0U, false, false, OP_GROUP1_RM_IMM8};
    emit_memory(emitter, form, DIGIT_CMP, (unsigned)base, displacement);
    pp_jit_byte(emitter, (uint8_t)value);
}

void pp_jit_dec_reg(struct pp_jit_emitter *emitter, enum pp_jit_register reg) {
    // REX.W FF /1: DEC r/m64; FF /1: DEC r/m32 in i686.
    const struct memory_form form = {0U, true, false, OP_GROUP5_RM};
    emit_register(emitter, form, DIGIT_DEC, (unsigned)reg);
}

void pp_jit_div_mem(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                    int32_t displacement) {
    // REX.W F7 /6: DIV r/m64, unsigned RDX:RAX by the operand; F7 /6: DIV r/m32, EDX:EAX, in i686.
    const struct memory_form form = {0U, true, false, OP_GROUP3_RM};
    emit_memory(emitter, form, DIGIT_DIV, (unsigned)base, displacement);
}

size_t pp_jit_jcc8(struct pp_jit_emitter *emitter, unsigned condition) {
    // 70+cc cb.
    pp_jit_byte(emitter, (uint8_t)(OP_JCC_REL8 + (condition & 0xFU)));
    size_t rel8 = pp_jit_mark(emitter);
    pp_jit_byte(emitter, 0U);
    return rel8;
}

size_t pp_jit_jmp8(struct pp_jit_emitter *emitter) {
    // EB cb.
    pp_jit_byte(emitter, OP_JMP_REL8);
    size_t rel8 = pp_jit_mark(emitter);
    pp_jit_byte(emitter, 0U);
    return rel8;
}

void pp_jit_link8(struct pp_jit_emitter *emitter, size_t rel8, size_t target) {
    // The displacement counts from the end of the instruction, the byte after the rel8.
    const int64_t distance = (int64_t)target - ((int64_t)rel8 + 1);
    if (rel8 >= emitter->size || distance < INT8_MIN || distance > INT8_MAX) {
        emitter->overflow = true;
        return;
    }
    emitter->base[rel8] = (uint8_t)(int8_t)distance;
}

#ifdef __x86_64__

void pp_jit_call_memory(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                        int32_t displacement) {
    // FF /2: CALL r/m64; the operand size is 64 bits without REX.W.
    const struct memory_form form = {0U, false, false, OP_GROUP5_RM};
    emit_memory(emitter, form, DIGIT_CALL, (unsigned)base, displacement);
}

void pp_jit_jmp_absolute(struct pp_jit_emitter *emitter, uint64_t target) {
    // FF /4 with mod 0 and rm 5: JMP qword [rip + 0], the slot right after the instruction.
    pp_jit_byte(emitter, OP_GROUP5_RM);
    pp_jit_byte(emitter, modrm(MOD_INDIRECT, DIGIT_JMP, RM_DISP32));
    pp_jit_u32(emitter, 0U);
    pp_jit_u64(emitter, target);
}

void pp_jit_movq_xmm_r64(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register reg) {
    // 66 REX.W 0F 6E /r: MOVQ xmm, r/m64.
    const struct memory_form form = {OP_OPERAND_SIZE, true, true, OP_MOVQ_XMM_RM};
    emit_register(emitter, form, xmm, (unsigned)reg);
}

void pp_jit_punpcklqdq(struct pp_jit_emitter *emitter, unsigned target, unsigned source) {
    // 66 0F 6C /r: PUNPCKLQDQ xmm1, xmm2/m128.
    const struct memory_form form = {OP_OPERAND_SIZE, false, true, OP_PUNPCKLQDQ};
    emit_register(emitter, form, target, source);
}

void pp_jit_movaps_store(struct pp_jit_emitter *emitter, enum pp_jit_register base,
                         int32_t displacement, unsigned xmm) {
    // 0F 29 /r: MOVAPS xmm2/m128, xmm1.
    const struct memory_form form = {0U, false, true, OP_MOVAPS_STORE};
    emit_memory(emitter, form, xmm, (unsigned)base, displacement);
}

void pp_jit_movaps_load(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register base,
                        int32_t displacement) {
    // 0F 28 /r: MOVAPS xmm1, xmm2/m128.
    const struct memory_form form = {0U, false, true, OP_MOVAPS_LOAD};
    emit_memory(emitter, form, xmm, (unsigned)base, displacement);
}

void pp_jit_lea(struct pp_jit_emitter *emitter, enum pp_jit_register target,
                enum pp_jit_register base, int32_t displacement) {
    // REX.W 8D /r: LEA r64, m.
    const struct memory_form form = {0U, true, false, OP_LEA};
    emit_memory(emitter, form, (unsigned)target, (unsigned)base, displacement);
}

void pp_jit_unwind_begin(struct pp_jit_unwind_codes *codes) {
    codes->slot_count = 0U;
    codes->entry_count = 0U;
    codes->overflow = false;
}

// Appends one operation of slot_count slots: the first holds the offset and the operation
// with its info, and a second holds a 16-bit operand.
static void add_code(struct pp_jit_unwind_codes *codes, size_t offset, unsigned operation,
                     unsigned info, unsigned slot_count, uint16_t operand) {
    if (offset > UINT8_MAX || codes->slot_count + slot_count > PP_JIT_UNWIND_SLOTS) {
        codes->overflow = true;
        return;
    }
    uint8_t *slot = codes->slots[codes->slot_count];
    slot[0] = (uint8_t)offset;
    slot[1] = (uint8_t)((operation & 0xFU) | ((info & 0xFU) << 4U));
    if (slot_count == 2U) {
        codes->slots[codes->slot_count + 1U][0] = (uint8_t)(operand & 0xFFU);
        codes->slots[codes->slot_count + 1U][1] = (uint8_t)(operand >> 8U);
    }
    codes->slot_count += slot_count;
    codes->entry_slots[codes->entry_count] = (uint8_t)slot_count;
    codes->entry_count++;
}

void pp_jit_unwind_push(struct pp_jit_unwind_codes *codes, size_t offset,
                        enum pp_jit_register reg) {
    add_code(codes, offset, PP_JIT_UWOP_PUSH_NONVOL, (unsigned)reg, 1U, 0U);
}

void pp_jit_unwind_alloc_small(struct pp_jit_unwind_codes *codes, size_t offset, unsigned size) {
    // UWOP_ALLOC_SMALL covers 8 to 128 bytes in steps of 8: the info is size / 8 - 1.
    if (size < 8U || size > 128U || (size % 8U) != 0U) {
        codes->overflow = true;
        return;
    }
    add_code(codes, offset, PP_JIT_UWOP_ALLOC_SMALL, (size / 8U) - 1U, 1U, 0U);
}

void pp_jit_unwind_set_frame(struct pp_jit_unwind_codes *codes, size_t offset) {
    add_code(codes, offset, PP_JIT_UWOP_SET_FPREG, 0U, 1U, 0U);
}

void pp_jit_unwind_save_xmm128(struct pp_jit_unwind_codes *codes, size_t offset, unsigned xmm,
                               unsigned frame_offset) {
    // The second slot holds the offset from the fixed allocation's base, divided by 16.
    if ((frame_offset % 16U) != 0U || frame_offset / 16U > UINT16_MAX) {
        codes->overflow = true;
        return;
    }
    add_code(codes, offset, PP_JIT_UWOP_SAVE_XMM128, xmm, 2U, (uint16_t)(frame_offset / 16U));
}

void pp_jit_unwind_info(struct pp_jit_emitter *emitter, size_t prolog_size, unsigned frame_register,
                        unsigned frame_offset_scaled, unsigned flags,
                        const struct pp_jit_unwind_codes *codes) {
    if (codes->overflow || prolog_size > UINT8_MAX) {
        emitter->overflow = true;
        return;
    }
    // Byte 0: version 1 in bits 0-2, flags in bits 3-7. Byte 1: the prologue's size. Byte 2: the
    // count of slots. Byte 3: the frame register in bits 0-3, its offset / 16 in bits 4-7.
    pp_jit_byte(emitter, (uint8_t)(1U | (flags << 3U)));
    pp_jit_byte(emitter, (uint8_t)prolog_size);
    pp_jit_byte(emitter, (uint8_t)codes->slot_count);
    pp_jit_byte(emitter, (uint8_t)((frame_register & 0xFU) | ((frame_offset_scaled & 0xFU) << 4U)));
    // The entries in reverse, each with its slots in order.
    size_t end = codes->slot_count;
    for (unsigned entry = codes->entry_count; entry > 0U; entry--) {
        const size_t start = end - codes->entry_slots[entry - 1U];
        for (size_t slot = start; slot < end; slot++) {
            pp_jit_bytes(emitter, codes->slots[slot], 2U);
        }
        end = start;
    }
    // The array of slots always has an even count, so that what follows is DWORD-aligned.
    if ((codes->slot_count % 2U) != 0U) {
        pp_jit_byte(emitter, 0U);
        pp_jit_byte(emitter, 0U);
    }
}

#else

void pp_jit_push_imm32(struct pp_jit_emitter *emitter, uint32_t value) {
    // 68 id.
    pp_jit_byte(emitter, OP_PUSH_IMM32);
    pp_jit_u32(emitter, value);
}

void pp_jit_movdqu_load(struct pp_jit_emitter *emitter, unsigned xmm, enum pp_jit_register base,
                        int32_t displacement) {
    // F3 0F 6F /r: MOVDQU xmm1, xmm2/m128.
    const struct memory_form form = {OP_REP, false, true, OP_MOVDQU_LOAD};
    emit_memory(emitter, form, xmm, (unsigned)base, displacement);
}

#endif
