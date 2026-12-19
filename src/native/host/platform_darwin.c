// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "platform.h"

#include <fcntl.h>
#include <mach-o/loader.h>
#include <mach/mach.h>
#include <pthread.h>
#include <pthread/qos.h>
#include <stddef.h>
#include <string.h>
#include <sys/sysctl.h>
#include <time.h>

uint64_t pp_platform_thread_id(void) {
    uint64_t thread_id = 0;
    (void)pthread_threadid_np(NULL, &thread_id);
    return thread_id;
}

bool pp_platform_is_main_thread(void) { return pthread_main_np() == 1; }

void pp_platform_name_thread(const char *name) { (void)pthread_setname_np(name); }

void pp_platform_wait_relative(pthread_cond_t *condition, pthread_mutex_t *mutex,
                               uint32_t milliseconds) {
    const struct timespec duration = {
        .tv_sec = (time_t)(milliseconds / 1000U),
        .tv_nsec = (long)(milliseconds % 1000U) * 1000000L,
    };
    (void)pthread_cond_timedwait_relative_np(condition, mutex, &duration);
}

bool pp_platform_punch_hole(int file, uint64_t offset, uint64_t length) {
    fpunchhole_t hole = {.fp_offset = (off_t)offset, .fp_length = (off_t)length};
    return fcntl(file, F_PUNCHHOLE, &hole) == 0;
}

bool pp_platform_device_model(char *buffer, size_t size, size_t *needed) {
    size_t length = 0U;
    if (sysctlbyname("hw.machine", NULL, &length, NULL, 0U) != 0 || length == 0U) {
        return false;
    }
    *needed = length;
    if (size < length) {
        return true;
    }

    size_t written = size;
    if (sysctlbyname("hw.machine", buffer, &written, NULL, 0U) != 0 || written == 0U) {
        return false;
    }
    // The value carries its NUL; a value that grew between the two calls is cut, never overrun.
    buffer[(written < size ? written : size) - 1U] = '\0';
    *needed = written;
    return true;
}

bool pp_platform_image_extent(const void *header, uint64_t *size) {
    const struct mach_header_64 *image = header;
    if (image == NULL || image->magic != MH_MAGIC_64) {
        return false;
    }
    // The segments lie at their link addresses plus the image's slide, so the extent is the
    // difference of the highest end and the lowest start, where the zero page, which holds no
    // memory, does not count.
    uint64_t low = UINT64_MAX;
    uint64_t high = 0U;
    const unsigned char *cursor = (const unsigned char *)(image + 1);
    for (uint32_t index = 0U; index < image->ncmds; index++) {
        struct load_command command;
        (void)memcpy(&command, cursor, sizeof command);
        if (command.cmd == LC_SEGMENT_64) {
            struct segment_command_64 segment;
            (void)memcpy(&segment, cursor, sizeof segment);
            if (segment.vmsize != 0U &&
                memcmp(segment.segname, SEG_PAGEZERO, sizeof SEG_PAGEZERO) != 0) {
                const uint64_t end = segment.vmaddr + segment.vmsize;
                low = segment.vmaddr < low ? segment.vmaddr : low;
                high = end > high ? end : high;
            }
        }
        if (command.cmdsize < sizeof command) {
            return false;
        }
        cursor += command.cmdsize;
    }
    if (high <= low) {
        return false;
    }
    *size = high - low;
    return true;
}

// The system's class for each of the host's, in the order of pp_qos_class_t.
static const qos_class_t k_system_classes[] = {
    [PP_QOS_UNSPECIFIED] = QOS_CLASS_UNSPECIFIED,
    [PP_QOS_BACKGROUND] = QOS_CLASS_BACKGROUND,
    [PP_QOS_UTILITY] = QOS_CLASS_UTILITY,
    [PP_QOS_DEFAULT] = QOS_CLASS_DEFAULT,
    [PP_QOS_USER_INITIATED] = QOS_CLASS_USER_INITIATED,
    [PP_QOS_USER_INTERACTIVE] = QOS_CLASS_USER_INTERACTIVE,
};

#define PP_SYSTEM_CLASS_COUNT (sizeof k_system_classes / sizeof k_system_classes[0])

bool pp_platform_set_thread_qos(pp_qos_class_t qos) {
    if (qos == PP_QOS_UNSPECIFIED || (size_t)qos >= PP_SYSTEM_CLASS_COUNT) {
        return false;
    }
    return pthread_set_qos_class_self_np(k_system_classes[qos], 0) == 0;
}

pp_qos_class_t pp_platform_thread_qos(void) {
    qos_class_t system_class = QOS_CLASS_UNSPECIFIED;
    int relative_priority = 0;
    if (pthread_get_qos_class_np(pthread_self(), &system_class, &relative_priority) != 0) {
        return PP_QOS_UNSPECIFIED;
    }
    for (size_t index = 1U; index < PP_SYSTEM_CLASS_COUNT; index++) {
        if (k_system_classes[index] == system_class) {
            return (pp_qos_class_t)index;
        }
    }
    return PP_QOS_UNSPECIFIED;
}

bool pp_platform_footprint(uint64_t *bytes) {
    task_vm_info_data_t info;
    mach_msg_type_number_t count = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&info, &count) != KERN_SUCCESS ||
        count < TASK_VM_INFO_REV1_COUNT) {
        return false;
    }
    *bytes = info.phys_footprint;
    return true;
}
