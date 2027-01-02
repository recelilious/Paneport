// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Stands in for <mach/mach_vm.h> when Mesa is built for iOS, whose SDK has that header only as an
// error. eng/mac/build-kosmickrisp.sh puts this folder before the SDK's. The calls of the vm_
// family, which iOS allows, take the same arguments in a 64-bit process, where both address types
// are 64 bits wide (docs/design/runtime-ios.md section 2). The type has to change with the calls:
// it is another integer type of the same size, so its pointer would not fit them.

#ifndef PANEPORT_MESA_MACH_VM_H
#define PANEPORT_MESA_MACH_VM_H

#include <mach/mach.h>

#define mach_vm_address_t vm_address_t
#define mach_vm_allocate vm_allocate
#define mach_vm_deallocate vm_deallocate
#define mach_vm_map vm_map
#define mach_vm_protect vm_protect
#define mach_vm_remap vm_remap

#endif
