// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S3.1.3: region request and mapping, on the regions of the macOS backend. Alias coherence: a
// byte written through the alias reads back through the executable view, and code written
// through it runs from the view. No mapping is ever writable and executable at once, and
// neither view can be made so later, except the views of the image regions, the last ones, which
// keep their maximum for the fork to lower page by page. The scan counts the current protection
// only (planted: writable memory, whose maximum protection allows both, is no violation; a
// range that is not mapped throughout is one). Command 1 goes out once per region, with its
// size, and command 0 once. The aliases lie above the low part of the address space.

#include <mach/mach.h>
#include <mach/vm_map.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <sys/mman.h>

#include "address_space.h"
#include "jit/jit_map.h"
#include "jit/jit_platform.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "jit_test_support.h"
#include "paneport/jit.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "test_support.h"

#define MIB (UINT64_C(1024) * 1024U)

static uint64_t mapped_region(uint64_t size, pp_jit_map_result_t *mapped) {
    const uint64_t exec_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(exec_address != 0U);
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size, true, mapped), PP_JIT_FAILURE_NONE);
    PP_CHECK(mapped->write_address != 0U);
    PP_CHECK(mapped->write_address != exec_address);
    return exec_address;
}

static void alias_is_coherent(void) {
    pp_jit_map_result_t mapped;
    const uint64_t size = 16U * MIB;
    const uint64_t exec_address = mapped_region(size, &mapped);
    // The alias leaves the low part of the address space to the debugger's regions.
    PP_CHECK(mapped.write_address >= PP_ADDRESS_SHARED_CACHE_START);
    const uint64_t page = pp_jit_page_size();
    const uint64_t offsets[] = {0U, 100U, size / 2U, size - 1U};
    for (size_t index = 0U; index < sizeof offsets / sizeof offsets[0]; index++) {
        const uint8_t value = (uint8_t)(0x5AU + index);
        pp_jit_test_store_byte(mapped.write_address + offsets[index], value);
        PP_CHECK_EQUAL(pp_jit_test_load_byte(exec_address + offsets[index]), value);
        PP_CHECK_EQUAL(pp_jit_test_load_byte(mapped.write_address + offsets[index]), value);
    }
    // Code written through the alias runs from the view, on pages far apart.
    PP_CHECK_EQUAL(pp_jit_probe_page(mapped.write_address + page, exec_address + page, 0x1234U),
                   0x1234U);
    PP_CHECK_EQUAL(
        pp_jit_probe_page(mapped.write_address + size - page, exec_address + size - page, 0x4321U),
        0x4321U);
    pp_jit_map_release_alias(mapped.write_address, size);
    pp_jit_macos_release_region(exec_address, size);
}

static void no_view_is_writable_and_executable(void) {
    pp_jit_map_result_t mapped;
    const uint64_t size = 32U * MIB;
    const uint64_t exec_address = mapped_region(size, &mapped);
    PP_CHECK(mapped.maxima_lowered);
    PP_CHECK(pp_jit_map_has_protection(exec_address, size, PP_JIT_EXEC_PROTECTION, true));
    PP_CHECK(pp_jit_map_has_protection(mapped.write_address, size, PP_JIT_WRITE_PROTECTION, true));
    PP_CHECK(!pp_jit_map_has_writable_executable(exec_address, size));
    PP_CHECK(!pp_jit_map_has_writable_executable(mapped.write_address, size));

    // The lowered maxima keep it so: neither view gains the other's permission.
    const mach_port_t task = mach_task_self();
    const uint64_t page = pp_jit_page_size();
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)exec_address, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE | VM_PROT_EXECUTE),
                   KERN_PROTECTION_FAILURE);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)exec_address, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_PROTECTION_FAILURE);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)mapped.write_address, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_EXECUTE),
                   KERN_PROTECTION_FAILURE);
    PP_CHECK(pp_jit_map_has_protection(exec_address, size, PP_JIT_EXEC_PROTECTION, true));
    PP_CHECK(pp_jit_map_has_protection(mapped.write_address, size, PP_JIT_WRITE_PROTECTION, true));
    pp_jit_map_release_alias(mapped.write_address, size);
    pp_jit_macos_release_region(exec_address, size);
}

static void writable_executable_is_found(void) {
    // Planted: writable memory whose maximum protection, like that of any anonymous memory,
    // still allows writing and executing at once, which lowering the maxima takes away from the
    // pool. The scan counts the current protection only (C-0012 section 3), so this is no
    // violation: the image region's pages keep such a maximum until the fork lowers it. It is not
    // a region either, because it is not executable.
    const size_t size = (size_t)(16U * MIB);
    pp_jit_map_result_t mapped;
    void *data = mmap(NULL, size, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0);
    PP_CHECK(data != MAP_FAILED);
    const uint64_t data_address = (uint64_t)(uintptr_t)data;
    PP_CHECK(pp_jit_map_has_protection(data_address, size, PP_JIT_WRITE_PROTECTION, false));
    PP_CHECK(!pp_jit_map_has_protection(data_address, size, PP_JIT_WRITE_PROTECTION, true));
    PP_CHECK(!pp_jit_map_has_writable_executable(data_address, size));
    PP_CHECK_EQUAL(pp_jit_map_alias(data_address, size, true, &mapped),
                   PP_JIT_FAILURE_REGION_REFUSED);
    PP_CHECK_EQUAL(munmap(data, size), 0);

    // Nor is a range that is not page-aligned.
    const uint64_t page = pp_jit_page_size();
    const uint64_t exec_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(exec_address != 0U);
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address + 64U, size - page, true, &mapped),
                   PP_JIT_FAILURE_REGION_REFUSED);
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size - 64U, true, &mapped),
                   PP_JIT_FAILURE_REGION_REFUSED);
    PP_CHECK_EQUAL(pp_jit_map_alias(0U, size, true, &mapped), PP_JIT_FAILURE_REGION_REFUSED);
    // The region itself still is one.
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size, true, &mapped), PP_JIT_FAILURE_NONE);
    pp_jit_map_release_alias(mapped.write_address, size);
    pp_jit_macos_release_region(exec_address, size);

    // Nor is a range that is not mapped throughout. The maxima of its three thirds are lowered
    // to readable and executable, so that nothing but the hole in the middle can make the whole
    // range fail.
    const uint64_t third = (uint64_t)size;
    const uint64_t base = pp_jit_macos_prepare_region(3U * third);
    PP_CHECK(base != 0U);
    PP_CHECK_EQUAL(vm_protect(mach_task_self(), (vm_address_t)base, (vm_size_t)(3U * third), TRUE,
                              PP_JIT_EXEC_PROTECTION),
                   KERN_SUCCESS);
    PP_CHECK(!pp_jit_map_has_writable_executable(base, 3U * third));
    pp_jit_macos_release_region(base + third, third);
    PP_CHECK(!pp_jit_map_has_writable_executable(base, third));
    PP_CHECK(!pp_jit_map_has_writable_executable(base + (2U * third), third));
    PP_CHECK(pp_jit_map_has_writable_executable(base, 3U * third));
    PP_CHECK(!pp_jit_map_has_protection(base, 3U * third, PP_JIT_EXEC_PROTECTION, false));
    PP_CHECK_EQUAL(pp_jit_map_alias(base, 3U * third, true, &mapped),
                   PP_JIT_FAILURE_REGION_REFUSED);
    pp_jit_macos_release_region(base, third);
    pp_jit_macos_release_region(base + (2U * third), third);
}

// Runs a request to the end with the fake, and returns the status.
static pp_jit_status_t request(uint32_t size_mib, uint64_t limit_mib, pp_jit_state_t end) {
    pp_jit_set_limit_mib(limit_mib);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(size_mib), PP_OK);
    return pp_jit_wait_for_state(end);
}

// Whether the maximum protection of every page of a range allows writing, which a view keeps
// only when the host did not lower it.
static bool maximum_allows_writing(uint64_t address, uint64_t size) {
    uint64_t cursor = address;
    while (cursor < address + size) {
        vm_address_t region = (vm_address_t)cursor;
        vm_size_t length = 0U;
        vm_region_basic_info_data_64_t info;
        mach_msg_type_number_t info_count = VM_REGION_BASIC_INFO_COUNT_64;
        mach_port_t object = MACH_PORT_NULL;
        if (vm_region_64(mach_task_self(), &region, &length, VM_REGION_BASIC_INFO_64,
                         (vm_region_info_t)&info, &info_count, &object) != KERN_SUCCESS ||
            (uint64_t)region > cursor ||
            ((uint32_t)info.max_protection & (uint32_t)VM_PROT_WRITE) == 0U) {
            return false;
        }
        cursor = (uint64_t)region + length;
    }
    return true;
}

// Checks the registry of a pool whose last `images` regions are image regions: their views keep
// the maximum that the debugger gave them, every other view lost its maximum, and every image
// region is a whole region.
static void check_registry_images(const uint64_t *sizes, uint32_t count, uint32_t images) {
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    uint32_t copied = 0U;
    pp_jit_pool_copy(regions, PP_JIT_MAX_REGIONS, &copied);
    PP_CHECK_EQUAL(copied, count);
    for (uint32_t index = 0U; index < count; index++) {
        const pp_jit_pool_region_t *region = &regions[index];
        PP_CHECK_EQUAL(region->size, sizes[index]);
        PP_CHECK(region->exec_range != 0U);
        PP_CHECK(region->write_range != 0U);
        PP_CHECK(pp_jit_map_has_protection(region->exec_address, region->size,
                                           PP_JIT_EXEC_PROTECTION, false));
        PP_CHECK(pp_jit_map_has_protection(region->write_address, region->size,
                                           PP_JIT_WRITE_PROTECTION, true));
        // The maximum of every view is lowered but that of the last ones, the image regions of
        // layout D2, which are whole (docs/design/jit.md section 4) and whose current protection
        // is still read and execute: no page of them is writable and executable at once.
        bool image_region = false;
        if (count >= 2U && index + images >= count) {
            image_region = true;
        }
        PP_CHECK_EQUAL(region->view_max_kept, image_region);
        PP_CHECK_EQUAL(pp_jit_map_has_protection(region->exec_address, region->size,
                                                 PP_JIT_EXEC_PROTECTION, true),
                       !image_region);
        PP_CHECK_EQUAL(maximum_allows_writing(region->exec_address, region->size), image_region);
        PP_CHECK(!pp_jit_map_has_writable_executable(region->exec_address, region->size));
    }
    for (uint32_t index = count - images; count >= 2U && index < count; index++) {
        PP_CHECK_EQUAL(sizes[index], 128U * MIB);
    }
}

// The product's pool has one image region.
static void check_registry(const uint64_t *sizes, uint32_t count) {
    check_registry_images(sizes, count, 1U);
}

static void commands_per_region(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 512U);
    PP_CHECK_EQUAL(status.regions_planned, 4U);
    PP_CHECK_EQUAL(status.regions_mapped, 4U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 4U);
    PP_CHECK_EQUAL(atomic_load(&fake->detaches), 1U);
    PP_CHECK_EQUAL(atomic_load(&fake->commands_without_debugger), 0U);
    const uint64_t sizes[] = {128U * MIB, 128U * MIB, 128U * MIB, 128U * MIB};
    for (uint32_t index = 0U; index < 4U; index++) {
        PP_CHECK_EQUAL(atomic_load(&fake->lengths[index]), sizes[index]);
    }
    check_registry(sizes, 4U);
    PP_CHECK(pp_jit_is_ready());
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void written_pages_are_counted(void) {
    // More pages than one question to the system takes, on memory that nothing has touched.
    const uint64_t page = pp_jit_page_size();
    const uint64_t pages = 1025U;
    const size_t size = (size_t)(pages * page);
    void *data = mmap(NULL, size, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0);
    PP_CHECK(data != MAP_FAILED);
    const uint64_t address = (uint64_t)(uintptr_t)data;
    uint64_t written = UINT64_MAX;
    PP_CHECK(pp_jit_map_written_pages(address, size, &written));
    PP_CHECK_EQUAL(written, 0U);
    // All but one, which the second question covers.
    const uint64_t left = 600U;
    for (uint64_t index = 0U; index < pages; index++) {
        if (index != left) {
            pp_jit_test_store_byte(address + (index * page), 1U);
        }
    }
    PP_CHECK(pp_jit_map_written_pages(address, size, &written));
    PP_CHECK_EQUAL(written, pages - 1U);
    pp_jit_test_store_byte(address + (left * page), 1U);
    PP_CHECK(pp_jit_map_written_pages(address, size, &written));
    PP_CHECK_EQUAL(written, pages);
    // Nothing that is no whole pages is counted.
    PP_CHECK(!pp_jit_map_written_pages(0U, size, &written));
    PP_CHECK(!pp_jit_map_written_pages(address + 1U, page, &written));
    PP_CHECK(!pp_jit_map_written_pages(address, page + 1U, &written));
    PP_CHECK_EQUAL(written, pages);
    PP_CHECK_EQUAL(munmap(data, size), 0);
}

static void pool_of_a_title(void) {
    // A title's jitPoolMiB of 300 is kept, and its first region takes the remainder, so that
    // the last region, the image region, is whole.
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(300U, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.requested_mib, 300U);
    PP_CHECK_EQUAL(status.pool_mib, 300U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 3U);
    const uint64_t sizes[] = {44U * MIB, 128U * MIB, 128U * MIB};
    for (uint32_t index = 0U; index < 3U; index++) {
        PP_CHECK_EQUAL(atomic_load(&fake->lengths[index]), sizes[index]);
    }
    check_registry(sizes, 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A pool that leaves a remainder of 1 MiB: without the rule that the image region is whole, the
// image region would be that 1 MiB, and nearly every image would be refused.
static void image_region_is_whole_for_a_remainder(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(257U, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 257U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 3U);
    const uint64_t sizes[] = {1U * MIB, 128U * MIB, 128U * MIB};
    for (uint32_t index = 0U; index < 3U; index++) {
        PP_CHECK_EQUAL(atomic_load(&fake->lengths[index]), sizes[index]);
    }
    check_registry(sizes, 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The memory limit's clamp gives such a pool as well: one eighth of 2,100 MiB is 262 MiB.
static void image_region_is_whole_under_a_limit(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 2100U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 262U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 3U);
    const uint64_t sizes[] = {6U * MIB, 128U * MIB, 128U * MIB};
    for (uint32_t index = 0U; index < 3U; index++) {
        PP_CHECK_EQUAL(atomic_load(&fake->lengths[index]), sizes[index]);
    }
    check_registry(sizes, 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The plan with two image regions (PP_TEST_JIT_PLAN_IMAGES2) keeps the views of the last two
// regions of a pool of 512 MiB, and lowers the other two.
static void two_image_regions_are_kept(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_IMAGES2), PP_OK);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 512U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 4U);
    const uint64_t sizes[] = {128U * MIB, 128U * MIB, 128U * MIB, 128U * MIB};
    check_registry_images(sizes, 4U, 2U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// With a remainder, the first region, which takes it, is a region of generated code, and both
// image regions are whole.
static void two_image_regions_are_whole(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_IMAGES2), PP_OK);
    const pp_jit_status_t status = request(300U, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 300U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 3U);
    const uint64_t sizes[] = {44U * MIB, 128U * MIB, 128U * MIB};
    check_registry_images(sizes, 3U, 2U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A pool of two regions keeps one for images, since a region of generated code must remain.
static void two_image_regions_leave_a_code_region(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_IMAGES2), PP_OK);
    const pp_jit_status_t status = request(PP_JIT_POOL_MIN_MIB, 8192U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.pool_mib, 256U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 2U);
    const uint64_t sizes[] = {128U * MIB, 128U * MIB};
    check_registry_images(sizes, 2U, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void pool_limited_to_an_eighth(void) {
    // One eighth of a memory limit of 3 GiB is 384 MiB.
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_MAX_MIB, 3072U, PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(status.requested_mib, PP_JIT_POOL_MAX_MIB);
    PP_CHECK_EQUAL(status.pool_mib, 384U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void below_the_minimum_fails(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 2047U, PP_JIT_STATE_FAILED);
    PP_CHECK_EQUAL(status.failure, PP_JIT_FAILURE_MEMORY_LIMIT);
    PP_CHECK_EQUAL(status.pool_mib, 0U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 0U);
    PP_CHECK_EQUAL(atomic_load(&fake->detaches), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void region_refused_fails(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    atomic_store(&fake->refuse_region, 1U);
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 8192U, PP_JIT_STATE_FAILED);
    PP_CHECK_EQUAL(status.failure, PP_JIT_FAILURE_REGION_REFUSED);
    PP_CHECK_EQUAL(status.regions_mapped, 1U);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 2U);
    PP_CHECK_EQUAL(atomic_load(&fake->detaches), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void debugger_lost_fails(void) {
    pp_fake_jit_t *fake = pp_fake_jit_install();
    atomic_store(&fake->lose_after_region, 0U);
    pp_start_host(NULL);
    const pp_jit_status_t status = request(PP_JIT_POOL_DEFAULT_MIB, 8192U, PP_JIT_STATE_FAILED);
    PP_CHECK_EQUAL(status.failure, PP_JIT_FAILURE_DEBUGGER_LOST);
    PP_CHECK_EQUAL(atomic_load(&fake->prepares), 1U);
    PP_CHECK_EQUAL(atomic_load(&fake->detaches), 0U);
    // Nothing went out once the debugger had gone.
    PP_CHECK_EQUAL(atomic_load(&fake->commands_without_debugger), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The image region, and the layout suite's region U: the view keeps the maximum that the debugger
// gave it, and the result says what the mapping saw.
static void view_may_keep_its_maximum(void) {
    const uint64_t size = 4U * MIB;
    uint64_t exec_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(exec_address != 0U);
    pp_jit_map_result_t kept;
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size, false, &kept), PP_JIT_FAILURE_NONE);
    // Every maximum that was asked for is lowered: the alias's, and no view's.
    PP_CHECK(kept.maxima_lowered);
    PP_CHECK_EQUAL(kept.view_lowering, -1);
    PP_CHECK_EQUAL(kept.alias_lowering, KERN_SUCCESS);
    PP_CHECK(kept.entries_before >= 1U);
    PP_CHECK(((uint32_t)kept.remap_maximum & (uint32_t)VM_PROT_WRITE) != 0U);
    PP_CHECK(pp_jit_map_has_protection(exec_address, size, PP_JIT_EXEC_PROTECTION, false));
    PP_CHECK(!pp_jit_map_has_protection(exec_address, size, PP_JIT_EXEC_PROTECTION, true));
    pp_jit_map_release_alias(kept.write_address, size);
    pp_jit_macos_release_region(exec_address, size);

    exec_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(exec_address != 0U);
    pp_jit_map_result_t lowered;
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size, true, &lowered), PP_JIT_FAILURE_NONE);
    PP_CHECK(lowered.maxima_lowered);
    PP_CHECK_EQUAL(lowered.view_lowering, KERN_SUCCESS);
    PP_CHECK_EQUAL(lowered.alias_lowering, KERN_SUCCESS);
    pp_jit_map_release_alias(lowered.write_address, size);
    pp_jit_macos_release_region(exec_address, size);
}

// What the fork does to the image region (docs/design/runtime-ios.md section 5.4), done here to
// the simulated region, whose view keeps the maximum that its mapping gave it, as the device's
// region U does (the sitting's U2): a page of an image's data becomes readable and writable in
// place, and then only that, so that it can never run code; a page of native code keeps its
// protection and loses the write bit of its maximum; the pages around them keep running code
// that is written through the alias; and the view of a region that was lowered refuses the first
// step, so that no page of such a region can become data.
static void image_region_pages_change_in_place(void) {
    const uint64_t size = 4U * MIB;
    const uint64_t page = pp_jit_page_size();
    const mach_port_t task = mach_task_self();
    const uint64_t exec_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(exec_address != 0U);
    pp_jit_map_result_t kept;
    PP_CHECK_EQUAL(pp_jit_map_alias(exec_address, size, false, &kept), PP_JIT_FAILURE_NONE);

    // Page 1 is data: the current protection first, then the maximum, and no way back.
    const uint64_t data_page = exec_address + page;
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, TRUE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_SUCCESS);
    pp_jit_test_store_byte(data_page + 8U, 0x5AU);
    PP_CHECK_EQUAL(pp_jit_test_load_byte(data_page + 8U), 0x5AU);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_EXECUTE),
                   KERN_PROTECTION_FAILURE);
    PP_CHECK(pp_jit_map_has_protection(data_page, page, VM_PROT_READ | VM_PROT_WRITE, true));
    PP_CHECK(!pp_jit_map_has_writable_executable(data_page, page));
    // An image that is unmapped makes its data page inaccessible, and the same file makes it
    // readable and writable again, under the maximum that it kept; asking for that maximum again
    // is harmless.
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, FALSE, VM_PROT_NONE),
                   KERN_SUCCESS);
    PP_CHECK(pp_jit_map_has_protection(data_page, page, VM_PROT_NONE, false));
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)data_page, (vm_size_t)page, TRUE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_SUCCESS);
    pp_jit_test_store_byte(data_page + 16U, 0xA5U);
    PP_CHECK_EQUAL(pp_jit_test_load_byte(data_page + 16U), 0xA5U);

    // Page 3 is native code: it keeps its protection, and its maximum loses the write bit.
    const uint64_t code_page = exec_address + (3U * page);
    PP_CHECK_EQUAL(
        vm_protect(task, (vm_address_t)code_page, (vm_size_t)page, TRUE, PP_JIT_EXEC_PROTECTION),
        KERN_SUCCESS);
    PP_CHECK(pp_jit_map_has_protection(code_page, page, PP_JIT_EXEC_PROTECTION, true));
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)code_page, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_PROTECTION_FAILURE);
    PP_CHECK_EQUAL(
        vm_protect(task, (vm_address_t)code_page, (vm_size_t)page, TRUE, PP_JIT_EXEC_PROTECTION),
        KERN_SUCCESS);

    // The pages around the data page and the code page run what is written through the alias.
    PP_CHECK_EQUAL(pp_jit_probe_page(kept.write_address, exec_address, 0x1234U), 0x1234U);
    PP_CHECK_EQUAL(
        pp_jit_probe_page(kept.write_address + (2U * page), exec_address + (2U * page), 0x2345U),
        0x2345U);
    PP_CHECK_EQUAL(
        pp_jit_probe_page(kept.write_address + code_page - exec_address, code_page, 0x3456U),
        0x3456U);
    PP_CHECK_EQUAL(
        pp_jit_probe_page(kept.write_address + (4U * page), exec_address + (4U * page), 0x4567U),
        0x4567U);
    pp_jit_map_release_alias(kept.write_address, size);
    pp_jit_macos_release_region(exec_address, size);

    // A region whose view was lowered: no page of it can become data.
    pp_jit_map_result_t lowered;
    const uint64_t lowered_address = pp_jit_macos_prepare_region(size);
    PP_CHECK(lowered_address != 0U);
    PP_CHECK_EQUAL(pp_jit_map_alias(lowered_address, size, true, &lowered), PP_JIT_FAILURE_NONE);
    PP_CHECK_EQUAL(vm_protect(task, (vm_address_t)(lowered_address + page), (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_PROTECTION_FAILURE);
    pp_jit_map_release_alias(lowered.write_address, size);
    pp_jit_macos_release_region(lowered_address, size);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"alias_is_coherent", alias_is_coherent},
        {"no_view_is_writable_and_executable", no_view_is_writable_and_executable},
        {"writable_executable_is_found", writable_executable_is_found},
        {"commands_per_region", commands_per_region},
        {"written_pages_are_counted", written_pages_are_counted},
        {"pool_of_a_title", pool_of_a_title},
        {"image_region_is_whole_for_a_remainder", image_region_is_whole_for_a_remainder},
        {"image_region_is_whole_under_a_limit", image_region_is_whole_under_a_limit},
        {"two_image_regions_are_kept", two_image_regions_are_kept},
        {"two_image_regions_are_whole", two_image_regions_are_whole},
        {"two_image_regions_leave_a_code_region", two_image_regions_leave_a_code_region},
        {"pool_limited_to_an_eighth", pool_limited_to_an_eighth},
        {"below_the_minimum_fails", below_the_minimum_fails},
        {"region_refused_fails", region_refused_fails},
        {"debugger_lost_fails", debugger_lost_fails},
        {"view_may_keep_its_maximum", view_may_keep_its_maximum},
        {"image_region_pages_change_in_place", image_region_pages_change_in_place},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
