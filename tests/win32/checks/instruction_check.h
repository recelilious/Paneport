// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Whether the instructions that programs choose by CPUID give the right results: CRC32, AES,
// PCLMULQDQ and the SHA instructions. Under FEX each of them depends on a feature of the host's
// processor. Call a check only when CPUID reports its feature; without it the instruction raises
// an exception.

#ifndef PP_INSTRUCTION_CHECK_H
#define PP_INSTRUCTION_CHECK_H

#include <stdbool.h>

// The CRC-32C of "123456789", whose check value is published, byte by byte and in larger steps.
bool pp_instruction_crc32_works(void);

// The example of FIPS 197, appendix C.1: the key schedule, the encryption and the decryption.
bool pp_instruction_aes_works(void);

// All four choices of halves, against the product computed bit by bit.
bool pp_instruction_pclmulqdq_works(void);

// The seven instructions for SHA-1 and SHA-256, each against the functions of FIPS 180-4.
bool pp_instruction_sha_works(void);

#endif
