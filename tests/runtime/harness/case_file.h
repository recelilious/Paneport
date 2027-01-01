// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The case files of tests/runtime/cases. A case is a JSON object with these members:
//
//   "program"          the file name of a program in the programs folder, ending in .exe
//   "arguments"        optional: an array of strings, the program's arguments
//   "companions"       optional, for a program: an array of 1 to 4 distinct file names of programs
//                      and libraries in the programs folder, each ending in .exe or .dll and none
//                      the "program", which the harness copies into the prefix beside it, for a
//                      case whose program starts another one by the path next to its own
//                      (fixed_pair.exe starts fixed_hold.exe) or finds a library there, as a game
//                      finds its own xinput1_3.dll. It goes with every mode, and with
//                      program_folder, whose folder is the one that the companions are copied into.
//                      A session case, which runs no program, has none
//   "companions_architecture"
//                      optional, with "companions": the build that the companions come from, "x86"
//                      from the folder of --programs-x86 or "x86_64" from that of --programs, by
//                      default the build of the program ("architecture"), for a program that starts
//                      one of the other architecture, as a 32-bit launcher starts a 64-bit game
//   "second_process"   optional, for a program: a program that the harness's child starts in the
//                      session of the case's program as well, beside it, with the launch of the
//                      Wine fork itself, since the host starts one program in a session
//                      (second_process.h, S8.1.2). An object with "exit_code" and "expected", which
//                      are for the second process what the case's own are for its program, and
//                      three optional members: "program", the file name of another program of the
//                      programs folder, the case's own when it is left out; "arguments", as the
//                      case's, but none of them empty; and "launches", how many times it is
//                      started, each time once the last one has ended, from 1 to 200, 1 when it is
//                      left out. The run passes only when each of them ended with that code and
//                      printed that output. It does not go with "display", "input", "audio",
//                      "memory_tier", "device_like" or "program_folder"
//   "environment"      optional: an object whose members are environment variables, each
//                      with its value as a string, which every run of the program gets on top
//                      of the harness's own environment. A name is capital letters, digits and
//                      underscores, does not start with a digit, and is not WINEPREFIX,
//                      DXMT_LOG_PATH, which the harness sets for a case with "frame_rate_cap" or
//                      "drawable", or PANEPORT_CHECK_LOCKS, which it sets for every run of single
//                      and pool mode
//   "runs"             optional: how many times the program runs, from 1 to 100, 1 when it is
//                      left out. The case passes only when every run passes, and its runs stop
//                      at the first that fails
//   "timeout_seconds"  how long each run of the program may take, from 1 to 3600
//   "exit_code"        the exit code the program must return: a number from 0 to 255, or, for a
//                      program that ends with an NTSTATUS, a string of 0x and eight hexadecimal
//                      digits in capitals, such as "0xC0000135", of a value of 0x100 or more. Multi
//                      mode sees the low 8 bits only, so a case with such a string needs a session
//   "unhandled_exception"
//                      optional, for a program: true says that it ends by an exception that
//                      nothing handles, which Wine must report: the run fails when the error output
//                      holds no line in which Wine reports one, and one such line is no fault,
//                      while a second is. Everything else fails such a run as it fails any other.
//                      The text of the line is for "error_contains". It needs an "exit_code" in the
//                      form of a string, and does not go with "device_like" as "dev_null"
//   "expected"         the file name of its expected output in tests/runtime/expected, ending
//                      in .txt
//   "expected_later"   optional: the file name of another expected output, of the same form, for a
//                      case whose later runs find what the first one left. The first run is
//                      compared with "expected", every run after it with this one. It needs
//                      "device_like", whose runs alone share a prefix, and so "runs" of 2 or more
//   "session"          optional: makes the case a session case, which runs no program and checks
//                      the session API of single mode instead: "start_stop", "second_start",
//                      "jit_not_ready" or "dispatcher_check" (pp_case_kind_t). A session case has
//                      timeout_seconds and may have environment and runs, but has no program,
//                      arguments, exit_code or expected
//   "pool_mib"         optional: the size of the JIT code pool that the run requests in pool mode,
//                      from 256 to 896, the default pool of 512 MiB when it is left out
//   "pool_check"       optional, for a program: what the run also checks of the pool's counters
//                      in pool mode, "refusal", "evict" or "images" (pp_pool_check_t)
//   "pool_image_regions" optional, for a program: how many regions of the JIT code pool the fork
//                      keeps for images in pool mode, 1 or 2, 1 when it is left out, which is
//                      what the product's pool keeps. A case whose images add up to more than
//                      one region holds, 128 MiB, asks for 2, which needs a pool of at least 3
//                      regions. It runs in every mode: outside pool mode there is no pool
//   "display"          optional, for a program: the display that the harness attaches before the
//                      session starts (pp_display_attach), as an object of the integers width and
//                      height, in points from 1 to 4096, scale, from 1 to 4, and refresh_rate, in
//                      Hz from 1 to 240. The case then also follows the program's lines that start
//                      with "window: painted" (single_child.c), and fails when the layer was
//                      changed on a thread other than the main thread or gave out a drawable on
//                      the main thread. A layout of the sentinel beside it on another thread
//                      fails the case too, but that count judges only where the main thread's
//                      is above 0 (layer_host.h); the run's result holds the counts as threads
//   "resize"           optional, with "display": the size that the harness reports once it saw the
//                      first painted image, an object of the same members. The case then also
//                      detaches and attaches the display in mid-run, and waits for the program's
//                      lines "window: app deactivated" and "window: app activated" after each
//                      step that went well (single_child.c). Without it the harness
//                      ends the program after its first image, with exit_code as its exit code, and
//                      then detaches the display. A case with "frame_rate_cap" runs
//                      d3d11_triangle.exe with --until-ended instead: the harness ends it between
//                      two presents, and the detach may take 1.5 seconds (single_child.c)
//   "ends_itself"      optional, with "display" and without "resize", "image", "input" and
//                      "frame_rate_cap": true for a program that paints no image for the harness
//                      and ends by itself, such as one that shows a dialog. The harness then
//                      waits for its end and looks at no picture
//   "image"            optional, with "display" and without "resize": what the harness reads from
//                      the last image of its layer while the program keeps its last frame (--hold
//                      of d3d11_triangle.exe): an object with "center" and "corners", each
//                      an array of three integers from 0 to 255, the red, green and blue of the
//                      center and of every one of the four corners. Each must be within 2 of that
//                      per channel. The program then ends by itself, and the comparison of its
//                      output ignores the lines that start with "info: "
//   "drawable"         optional, with "image", or with "input" as "window" for each of its
//                      pictures: the size in pixels of that last image, as an object
//                      of the integers width and height, from 1 to 16384. A case whose environment
//                      makes DXMT upscale the frame to the screen's own pixels says here what must
//                      reach the layer (S8.4.1). The harness also sets DXMT_LOG_PATH, as for
//                      "frame_rate_cap", and says in the run's error output what DXMT's log says
//                      of its scaler. A log without such a line fails the case; a Mac without
//                      MetalFX does not, because the frame then reaches the size by a stretch
//   "shader_cache"     optional, with "display": true makes the harness give every run of the
//                      case one temporary shader cache folder (shader_cache_folder of
//                      pp_session_config_t) and delete it afterwards. The folder must hold a
//                      compiled library after the first run, and no later run may change a
//                      file's size or modification time, or add or remove a file, which shows
//                      that the run found the first run's entries (shader_cache.h names the
//                      files that do not count)
//   "graphics_checks"  optional, for a program that draws without an image to compare: true turns
//                      Metal's API validation on for the runs and fails a run whose error output
//                      holds an error of DXMT or of Metal, as "image" does beside its comparison.
//                      The comparison of the output keeps the lines that start with "info: ". A
//                      case with "image" has these checks, so the two do not go together, and it
//                      does not go with "device_like" as "dev_null"
//   "present_count"    optional, with "display": true makes the harness compare the presents
//                      that the host counted while the program ran (pp_frames_read) with the
//                      number of frames that the program says it drew, its line
//                      "d3d11_triangle: frames = <number>". The presents may be at most 1 more,
//                      and at most 30 fewer, for the frames that got no drawable before the main
//                      thread gave the layer the swapchain's properties (PP_CHILD_SKIPPED_FRAMES)
//   "frame_rate_cap"   optional, with "display": the cap in frames per second, an integer from 1
//                      to 240, that the case's environment passes to DXMT as the
//                      d3d11.preferredMaxFrameRate of its DXMT_CONFIG. The reader holds the two
//                      to each other, reading the variable as DXMT does (entries apart by
//                      semicolons, the last of a name winning): a case that names a cap that its
//                      DXMT_CONFIG does not set, or that sets one without naming it, is refused.
//                      The harness gives the host the same cap (pp_frames_set_cap), as the app
//                      does, then reads the times of the presents that the host counted while the
//                      program ran (pp_frames_read) and says in the run's error output the mean
//                      interval of the presents, after the first few, next to the cap's interval
//                      (S6.6.3). It fails the case when that mean is shorter than the cap's by more
//                      than a small margin, since the host holds each present back (S8.4.2), or
//                      more than twice the cap's.
//                      The harness also sets DXMT_LOG_PATH to a folder of the prefix, which the
//                      case may not set itself, and fails the case when DXMT's log there, after
//                      the run, holds no line "Found config env: " with a DXMT_CONFIG value whose
//                      last d3d11.preferredMaxFrameRate entry is the cap (dxmt_log.h), which shows
//                      that the cap reached DXMT. The check runs after the session has stopped,
//                      when DXMT's log file is closed. A program that the harness ends leaves
//                      that file unwritten, so there only the times of the presents count.
//                      The comparison of the output ignores the lines that start with "info: "
//   "program_folder"   optional, for a program: true makes the harness start the program the way
//                      the app starts a game, with its folder as program_folder of
//                      pp_process_config_t, which maps it as D: and makes it the working
//                      directory, instead of by its path on C:
//   "working_folder"   optional, with program_folder: the working_folder of pp_process_config_t,
//                      the folder that the program starts in. The harness then maps the whole of
//                      drive_c as D:, so that the program lies in the folder paneport-tests of it
//                      as a game's program lies in a folder such as bin. "." is D:\ itself, and
//                      windows/system32 a folder that every prefix has (S6.5.4)
//   "case_sensitive_volume"
//                      optional, for a program: true makes the harness mount a case-sensitive
//                      volume at C:\paneport-tests\volume for each run, a disk image that hdiutil
//                      makes and the harness detaches and deletes after the run (volume.h,
//                      S6.6.1). Wine on the default volume of a Mac finds a name of another letter
//                      case through the host and never scans a folder, as it does on iOS; on this
//                      volume it scans. The program takes the folder as an argument. The harness
//                      fails the run when the mounted volume is not case-sensitive. It goes with
//                      every mode and needs no session
//   "memory"           optional, for a program: the memory that the harness's memory stub
//                      reports from before the session starts (pp_test_set_memory_stub), as an
//                      object of the integers available_mib, from 1 to 65536, and footprint_mib,
//                      from 0 to 65536. The session derives the physical memory that Windows sees
//                      from their sum (docs/design/memory.md section 3)
//   "memory_tier"      optional, for a program: "on" opens the memory tier before the session
//                      starts, so that the runtime puts large commits in it; "refuse" opens it with
//                      a reserve of free space that no volume keeps, so that it refuses every
//                      commit (pp_case_tier_t). The case then also follows the program's lines that
//                      start with "tier: committed 256 MiB", "tier: decommitted 128 MiB" and
//                      "tier: freed 256 MiB" (single_child.c)
//   "audio"            optional, for a program: makes the harness give the audio driver's capture
//                      back end a file (PANEPORT_AUDIO_CAPTURE) and check it once the program has
//                      ended (audio_capture.h): "pattern" for the known samples of tone.exe
//                      --pattern, "tone" for its two seconds of 440 Hz, "interrupted" for the same
//                      tone with the harness reporting audio inactive for a second during it,
//                      "late" for the same tone through an output that cannot start at first,
//                      "never" for an output that cannot start at all, with nothing to check but
//                      that the driver said so,
//                      "left" for the stream that tone.exe --leave leaves playing, "children", with
//                      the member of that name, for the same tone beside a silent stream of each
//                      child: no child's stream may play on once the child was ended. "unchecked"
//                      gives the capture back end a file and checks nothing of it, for a program
//                      whose own line says whether it played
//   "input"            optional, for a program: "sequence", with "display", makes the harness play
//                      the scripted input of input_script.h through pp_input_submit once the
//                      program says "input: ready", one step after another as the program prints
//                      what the step must cause, and end the program by making the file that it
//                      waits for. "pads", without "display", plays the gamepad states alone, into
//                      a program that makes no window, so the display driver must stay unloaded.
//                      "text", with "display", plays the characters of the text script in the same
//                      way. None of the three goes with "resize", "image" or "audio". "smoke"
//                      plays the smoke script of input_script.h into smoke.exe in the same way,
//                      with "display", and goes with "image", "audio" and "memory" but not with
//                      "resize". "gaming_input" plays the script of gamepad states for
//                      gaming_input.exe, and "direct_input", "one_pad" and "joysticks" those for
//                      direct_input.exe, under the rules of "pads". "drain", with "display", plays
//                      the script of the case kill_in_input_drain into proc_input.exe, whose
//                      children are ended while they take what the harness sends; it goes with none
//                      of "resize", "image" and "audio". "window", with "display",
//                      plays touches into small_window.exe and compares the picture in the layer
//                      after each; with "drawable" every picture has that size, in the place of
//                      the sizes of the script. "close", with "display", presses Alt+F4 for
//                      closing.exe, which then ends by itself; it goes with none of "resize",
//                      "image" and "audio". "screen_sizes", with "display", plays touches into
//                      screen_sizes.exe, which switches the monitor to other sizes, and compares
//                      the picture as "window" does; its script is for a monitor of 2622x1206
//                      pixels, and it goes with no "drawable". "gamecheck", with "display", plays
//                      the script of the check program into gamecheck_test.exe --lit and ends it as
//                      "sequence" does. "gamecheck_product" and "gamecheck_quit", with "display"
//                      and "audio" as "unchecked", play into gamecheck.exe as it ships, whose lines
//                      beginning with "gamecheck: " the steps wait for: a key, a button, a move and
//                      Alt+F4, or Alt+F4 alone
//   "device_like"      optional, for a program, with "program_folder": true, "pool_mib" and
//                      "runs" of 2 or more, and without "environment": "captured" or "dev_null"
//                      makes every run start the program as the app on a device does, so far as the
//                      harness can (pp_case_device_t). The case's child has no WINEDEBUG and no
//                      WINEDLLOVERRIDES, ignores SIGPIPE, calls pp_process_launch from a secondary
//                      thread, and finds the program's folder read-only; the runs after the first
//                      reuse the prefix that the run before left, where the other cases start from
//                      a fresh copy of the template. With "captured" the child's standard error
//                      stays the pipe that the harness reads; with "dev_null" it is /dev/null, and
//                      the child's own lines go to a copy of the pipe that it made before
//   "keep_prefix"      optional, for a program, with "runs" of 2 or more: true makes the runs after
//                      the first start in the prefix that the run before left, as the launches of
//                      a game do, where the other cases start each run from a fresh copy of the
//                      template. The program's file is copied into it again before each run. It
//                      runs in single and pool mode. "device_like" does the same by itself, so the
//                      two do not go together
//   "architecture"     optional, for a program: "x86" runs the program of the i686 build, from the
//                      folder of --programs-x86, in a session of that architecture; "x86_64", as
//                      without the member, that of the x86-64 build
//   "taken_addresses"  optional, for a program: what the child maps before it starts the host, so
//                      that the program cannot start (pp_case_taken_t). "image_base" takes the
//                      page at 0x140000000, the default base of a 64-bit program, for a program
//                      without relocations. "windows", with "architecture" as "x86", takes a page
//                      in every 4 GiB of addresses, so that none is left for a 32-bit program. The
//                      program must end before it runs, with the status that Wine gives, and
//                      print nothing, so the case has no exit_code and no expected; what Wine says
//                      of it is for error_contains. The case needs a session
//   "steam_token"      optional, for a program: true makes the harness give the host a synthetic
//                      Steam token with pp_steam_set_token before the session starts, in the place
//                      of the app's saved sign-in, for steam_token.exe to take (S8.2.4)
//   "error_contains"   optional, for a program: an array of 1 to 12 strings, each of which the
//                      error output of the run must hold, as a stretch of text that may start
//                      anywhere in a line. It is for what a layer below the program says on the
//                      standard error of the process and the program cannot see, such as the
//                      line that the guard of DXMT's Unix side prints for an Objective-C exception
//                      (winemetal_guard.exe). Each run of the case is checked. It does not go
//                      with device_like "dev_null", whose error output is /dev/null
//   "children"         optional, for a program: what single and pool mode expect of the processes
//                      that the program and its children start (event_log.h), as an object:
//                      "ended", an integer from 1 to 2000, how many they are, each of which reports
//                      its end once; "started", optional, from 0 to "ended", how many of them
//                      report their start, left out where a child may be ended before that;
//                      "ended_max", optional, above "ended" and up to 2000, for a program that
//                      starts children until it has met a moment of theirs often enough, which
//                      makes this the most that they are, and "ended" and "started" the least;
//                      "helpers", optional, from 0 to "ended", how many of them are helpers, which
//                      do not keep the session, none without it; and "outlives_program", optional:
//                      true says that a child ends, and that a line of the program's output
//                      arrives, after the program's own end. A case without the member has no
//                      child, and fails in those modes when it has one. Multi mode does not see the
//                      processes, so the member does not go with "modes" that names "multi" alone
//   "blocked_programs" optional, for a program with "program_folder": true: an array of 1 to 4
//                      paths below the program's folder, which the session refuses to start
//                      (blocked_programs of pp_session_config_t, with D:\ as install_folder)
//   "helper_programs"  optional, of the form of "blocked_programs": the programs that the session
//                      runs as helpers (helper_programs of pp_session_config_t)
//   "launch_as"        optional, for a program: another file name ending in .exe, without a folder.
//                      The harness puts the program into the prefix under that name and starts it
//                      there, for a rule that goes by the name of a program's file
//   "launch_refused"   optional, for a program that the session refuses to run: "launch" or
//                      "start", by when it does so. The host must report the program's end once,
//                      and no start. The program prints nothing, so the case has no exit_code and
//                      no expected. The case needs a session.
//                      "launch" is for Steam's client: pp_process_launch must return
//                      PP_E_UNSUPPORTED before there is a process, the program's end has exit code
//                      1, as for every launch that the runtime refuses (paneport/session.h), and
//                      the session must still stop as one without a program does.
//                      "start" is for the rules that hold for every program of the session, such
//                      as "blocked_programs": the program's first thread ends it before it runs,
//                      so pp_process_launch must return PP_E_SYSTEM, the end has exit code
//                      0xC0000022, and the session ends with its only program
//   "left_behind"      optional, for a program: an integer from 1 to 8, how many processes the
//                      session must leave behind when it ends, because a thread of each is held in
//                      the runtime (left_behind of pp_event_t). Without the member it may leave
//                      none. The case needs a session
//   "stop_at"          optional, for a program without a display, audio, input or a second process:
//                      a whole line of its output, at which the harness stops the session while the
//                      program and its children run, which end with exit code 1 then, but for the
//                      Dock host of "dock_host". The case needs a session
//   "dock_host"        optional, for a program: true makes the harness launch it as the app
//   launches
//                      dockhost.exe, as PP_PROGRAM_DOCK_HOST in kind of pp_process_config_t: it
//                      does not keep the session, and one that has asked for the event of the
//                      session's end gets time after a stop and ends with a code of its own.
//                      The events of the program must name that role. The case needs a session
//   "modes"            optional: an array of 1 to 3 distinct strings, each "single", "pool" or
//                      "multi", the harness's modes (--mode of main.c). The case runs only in the
//                      modes that it names; any other mode skips it, as it skips a session case in
//                      multi mode. It is for the multi-process cases of M8.1 that behave
//                      differently in the modes or that take too long for the runner in single and
//                      pool mode. The reader refuses a list that names a mode which the other
//                      members rule out: "multi" for a session case or a case that needs a session,
//                      "single" or "multi" for a case that runs in pool mode only
//   "dead_names_max"   optional: how many Mach names of the harness child's process may become
//                      dead names over a run, an integer from 0 to 1000000. Single and pool
//                      mode count the dead names before pp_init and again after pp_shutdown, and
//                      fail the run when they grew by more (single_child.c): a send right to a
//                      guest thread's port that the fork does not give back shows as one. Multi
//                      mode ignores it
//
// A case with a display, a memory stub, program_folder, audio, input, steam_token, a second
// process, taken_addresses, launch_refused, left_behind, stop_at, dock_host, graphics_checks or
// an exit_code above 255 needs a session, so multi mode skips it. A case with pool_mib, pool_check
// or memory_tier runs in pool mode only; the other modes skip it. pool_image_regions does not make
// a case one of pool mode only. A case with "modes" runs in the modes that it names, and that check
// comes before the others.
//
// Any other member, a missing one or a value of another type is an error, so that a typo fails
// the case instead of being ignored. Strings are ASCII; the reader refuses the JSON escape of a
// code point. Every function here runs on the harness's only thread.

#ifndef PP_HARNESS_CASE_FILE_H
#define PP_HARNESS_CASE_FILE_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define PP_CASE_MAX_ARGUMENTS 16U
#define PP_CASE_MAX_COMPANIONS 4U
#define PP_CASE_MAX_ERROR_STRINGS 12U
#define PP_CASE_MAX_BLOCKED 4U
#define PP_CASE_MAX_HELPERS 4U
#define PP_CASE_MAX_CHILDREN 2000
#define PP_CASE_MAX_LEFT_BEHIND 8
#define PP_CASE_MAX_VARIABLES 16U
#define PP_CASE_MAX_RUNS 100
#define PP_CASE_MAX_LAUNCHES 200
#define PP_CASE_MAX_FRAME_RATE_CAP 240
#define PP_CASE_MAX_DRAWABLE 16384
// The largest bound of "dead_names_max".
#define PP_CASE_MAX_DEAD_NAMES 1000000
#define PP_CASE_MAX_SIZE ((size_t)64U * 1024U)
#define PP_CASE_MAX_ENVIRONMENT 4096U
// The sizes of a JIT code pool, PP_JIT_POOL_MIN_MIB and PP_JIT_POOL_MAX_MIB of paneport/jit.h.
#define PP_CASE_MIN_POOL_MIB 256
#define PP_CASE_MAX_POOL_MIB 896
// The most regions of a pool that a case may ask to keep for images.
#define PP_CASE_MAX_IMAGE_REGIONS 2

// What a case runs (docs/design/runtime-macos-harness.md section 5.3).
typedef enum pp_case_kind_t {
    // A program, whose output and exit code are compared with the case's.
    PP_CASE_PROGRAM = 0,
    // "start_stop": a session starts and stops with no program; it must end with 0, and
    // pp_session_stop must return PP_OK.
    PP_CASE_START_STOP,
    // "second_start": a second pp_session_start in the same process, while the first session runs
    // and after it stopped, must return PP_E_SESSION_EXISTS.
    PP_CASE_SECOND_START,
    // "jit_not_ready": with the JIT test hook off, pp_session_start must return
    // PP_E_JIT_NOT_READY.
    PP_CASE_JIT_NOT_READY,
    // "dispatcher_check": a SIGSEGV handler planted after the session's start must make
    // pp_session_start fail with PP_E_SYSTEM and a message that names SIGSEGV.
    PP_CASE_DISPATCHER_CHECK,
} pp_case_kind_t;

// What a program case of pool mode checks besides its output (docs/design/runtime-ios.md
// section 4). Every program case of pool mode checks that the runtime logged the pool's counters
// and that they count no executable page outside the pool.
typedef enum pp_pool_check_t {
    PP_POOL_CHECK_NONE = 0,
    // "refusal": the pool refused at least one request.
    PP_POOL_CHECK_REFUSAL,
    // "evict": the pool handed out at least four ranges and got at least one back, as a
    // translator does whose code buffer filled more than once.
    PP_POOL_CHECK_EVICT,
    // "images": the pool's image part refused at least one image, for a case whose processes map
    // more images than it holds. A refused image fails the run of any other case.
    PP_POOL_CHECK_IMAGES,
} pp_pool_check_t;

// What a program case does with the memory tier (docs/design/memory.md section 9). The tier needs
// the JIT code pool, so a case with it runs in pool mode only.
typedef enum pp_case_tier_t {
    // The tier stays closed, and every commit is ordinary memory.
    PP_CASE_TIER_OFF = 0,
    // "on": the tier is open, and the program's commits must go to it and come back.
    PP_CASE_TIER_ON,
    // "refuse": the tier is open but refuses every commit, which stays ordinary memory.
    PP_CASE_TIER_REFUSE,
} pp_case_tier_t;

// What a case checks of the sound that its program played.
typedef enum pp_case_audio_t {
    // Nothing: the audio driver has no capture file.
    PP_CASE_AUDIO_NONE = 0,
    // "pattern": the capture holds the known samples and nothing else that is not silent.
    PP_CASE_AUDIO_PATTERN,
    // "tone": the capture holds the tone, of its length, its frequency and without a gap.
    PP_CASE_AUDIO_TONE,
    // "interrupted": as "tone", with audio inactive for a second while the tone plays.
    PP_CASE_AUDIO_INTERRUPTED,
    // "late": as "tone", with a capture file whose folder the harness makes only once the driver
    // said that its output did not start.
    PP_CASE_AUDIO_LATE,
    // "never": as "late", but the folder is never made, so that the output never starts. The driver
    // must have said so, and there is no capture to check.
    PP_CASE_AUDIO_NEVER,
    // "left": the program ends without releasing its stream, whose output must have ended with the
    // process once the session has ended.
    PP_CASE_AUDIO_LEFT,
    // "children": as "tone", while each of the program's children plays a stream without sound and
    // is ended before the tone is. The capture must hold a stream for each child, and each must
    // have stopped with its process (pp_audio_check_children).
    PP_CASE_AUDIO_CHILDREN,
    // "unchecked": the capture back end plays the sound, and nothing of it is checked.
    PP_CASE_AUDIO_UNCHECKED,
} pp_case_audio_t;

// What a case does with input.
typedef enum pp_case_input_t {
    // Nothing: the program gets no input from the harness.
    PP_CASE_INPUT_NONE = 0,
    // "sequence": the harness plays the script of input_script.h and ends the program.
    PP_CASE_INPUT_SEQUENCE,
    // "pads": the same with the script's gamepad states alone, for a program without a window.
    PP_CASE_INPUT_PADS,
    // "smoke": the smoke script of input_script.h, slot 0 of the gamepad, into smoke.exe, which has
    // a window, an image, a tone and a memory report beside it.
    PP_CASE_INPUT_SMOKE,
    // "gaming_input": the script of Windows.Gaming.Input of input_script.h, gamepad states alone,
    // for gaming_input.exe, which has no window.
    PP_CASE_INPUT_GAMING,
    // "direct_input", "one_pad" and "joysticks": the scripts of DirectInput of input_script.h,
    // gamepad states alone, for direct_input.exe, which has no window.
    PP_CASE_INPUT_DIRECT,
    PP_CASE_INPUT_ONE_PAD,
    PP_CASE_INPUT_JOYSTICKS,
    // "drain": the script of input_script.h for proc_input.exe, keys for the program and mouse
    // moves for its children.
    PP_CASE_INPUT_DRAIN,
    // "text": the text script of input_script.h, one character after another, into input.exe.
    PP_CASE_INPUT_TEXT,
    // "window": the touches of input_script.h into small_window.exe, whose window covers a part of
    // the monitor, with a check of the picture in the layer after each.
    PP_CASE_INPUT_WINDOW,
    // "screen_sizes": the touches of input_script.h into screen_sizes.exe, which switches the
    // monitor to other sizes, with a check of the picture in the layer after each.
    PP_CASE_INPUT_SCREEN_SIZES,
    // "close": the Alt+F4 of input_script.h into closing.exe, which ends by itself after it.
    PP_CASE_INPUT_CLOSE,
    // "gamecheck": the script of the check program, for gamecheck_test.exe --lit.
    PP_CASE_INPUT_GAMECHECK,
    // "gamecheck_product" and "gamecheck_quit": a few inputs, or none, and then Alt+F4, for
    // gamecheck.exe, which ends by itself after it.
    PP_CASE_INPUT_GAMECHECK_PRODUCT,
    PP_CASE_INPUT_GAMECHECK_QUIT,
} pp_case_input_t;

// How a program case copies the app's way of starting a program (docs/design/runtime-ios.md
// section 4.5).
typedef enum pp_case_device_t {
    // The harness's usual way.
    PP_CASE_DEVICE_OFF = 0,
    // "captured": the device-like start, with standard error a pipe that the harness reads, so that
    // Wine's own error lines reach the case's error output.
    PP_CASE_DEVICE_CAPTURED,
    // "dev_null": the device-like start, with standard error /dev/null, where Wine turns its error
    // output off.
    PP_CASE_DEVICE_DEV_NULL,
} pp_case_device_t;

// The build of the program that a case runs, and its session's architecture.
typedef enum pp_case_architecture_t {
    PP_CASE_X86_64 = 0,
    // "x86": a 32-bit program, whose memory lies in a window of 4 GiB (docs/design/wow64.md).
    PP_CASE_X86,
} pp_case_architecture_t;

// The addresses that the child takes before it starts the host.
typedef enum pp_case_taken_t {
    PP_CASE_TAKEN_NONE = 0,
    // "image_base": the first page of the range that a 64-bit program without relocations needs.
    PP_CASE_TAKEN_IMAGE_BASE,
    // "windows": a page in every 4 GiB that starts at a multiple of 4 GiB.
    PP_CASE_TAKEN_WINDOWS,
} pp_case_taken_t;

// The exit codes of a program that Wine refuses to start because of the taken addresses:
// STATUS_CONFLICTING_ADDRESSES without its base, STATUS_NO_MEMORY without a window.
#define PP_CASE_EXIT_NO_BASE 0xC0000018U
#define PP_CASE_EXIT_NO_WINDOW 0xC0000017U

// How the session refuses to run the program that the harness launches ("launch_refused").
typedef enum pp_case_refusal_t {
    PP_CASE_REFUSED_NONE = 0,
    // "launch": the launch fails, and there is no process.
    PP_CASE_REFUSED_LAUNCH,
    // "start": the process ends before the program runs.
    PP_CASE_REFUSED_START,
} pp_case_refusal_t;

// The exit codes of such a program: the host's for a launch that the runtime refused, and
// STATUS_ACCESS_DENIED for a program that may not start.
#define PP_CASE_EXIT_REFUSED 1U
#define PP_CASE_EXIT_DENIED 0xC0000022U

// The bits of pp_case_t's modes, one for each mode of the harness.
#define PP_CASE_MODE_SINGLE 1U
#define PP_CASE_MODE_POOL 2U
#define PP_CASE_MODE_MULTI 4U

// A display of a case, as pp_display_size_t takes it.
typedef struct pp_case_display_t {
    unsigned width;
    unsigned height;
    unsigned scale;
    unsigned refresh_rate;
} pp_case_display_t;

// What a display case reads from the last image of its layer, as 8-bit channels.
typedef struct pp_case_image_t {
    unsigned center[3];
    unsigned corners[3];
} pp_case_image_t;

// What a case says of the processes that its program and their children start ("children").
typedef struct pp_case_children_t {
    // How many they are, 0 for a case without the member. When the case says the most that they are
    // as well, in ended_max, ended and started are the least; otherwise ended_max is 0.
    unsigned ended;
    unsigned ended_max;
    // How many of them report their start; has_started is false when the case does not say it.
    bool has_started;
    unsigned started;
    // How many of them are helpers. Every other one is a program of the title.
    unsigned helpers;
    // Whether a child ends, and a line of the program's output arrives, after the program's end.
    bool outlives_program;
} pp_case_children_t;

// The second process of a case ("second_process").
typedef struct pp_case_second_t {
    // The program's file name, or NULL for the case's own program.
    char *program;
    char *arguments[PP_CASE_MAX_ARGUMENTS];
    size_t argument_count;
    int exit_code;
    char *expected;
    // How many times it is started, one after another.
    unsigned launches;
} pp_case_second_t;

// One case. The strings are owned by the case and freed by pp_case_free. A session case has no
// program and no expected output, so both are NULL. Nor does a case have an expected output whose
// program never runs (pp_case_never_runs), since that program prints nothing.
typedef struct pp_case_t {
    pp_case_kind_t kind;
    char *program;
    // The name under which the program is put into the prefix and started ("launch_as"), or NULL
    // for its own name.
    char *launch_as;
    // How the session refuses to run the program ("launch_refused").
    pp_case_refusal_t launch_refused;
    // How many processes the session leaves behind ("left_behind"), 0 for a case without it.
    unsigned left_behind;
    // The program's line at which the harness stops the session ("stop_at"), or NULL.
    char *stop_at;
    // Whether the program is the session's Dock host ("dock_host").
    bool dock_host;
    char *arguments[PP_CASE_MAX_ARGUMENTS];
    size_t argument_count;
    // The programs and libraries that the harness copies beside the program ("companions").
    char *companions[PP_CASE_MAX_COMPANIONS];
    size_t companion_count;
    // The process that the harness's child starts beside the program; has_second_process is false
    // for a case without one.
    bool has_second_process;
    pp_case_second_t second_process;
    // The strings that the error output of each run must hold ("error_contains").
    char *error_contains[PP_CASE_MAX_ERROR_STRINGS];
    size_t error_contains_count;
    // What the case expects of the processes that its program starts.
    pp_case_children_t children;
    // The programs that the session refuses to start ("blocked_programs").
    char *blocked_programs[PP_CASE_MAX_BLOCKED];
    size_t blocked_program_count;
    // The programs that the session runs as helpers ("helper_programs").
    char *helper_programs[PP_CASE_MAX_HELPERS];
    size_t helper_program_count;
    // The modes that the case runs in, as PP_CASE_MODE_ bits, or 0 for a case without "modes",
    // which the other rules place.
    unsigned modes;
    // The environment's variables, each as "NAME=value".
    char *variables[PP_CASE_MAX_VARIABLES];
    size_t variable_count;
    unsigned runs;
    unsigned timeout_seconds;
    // The whole Windows exit code: from 0 to 255, an NTSTATUS above that, or that of a program
    // that never runs.
    uint32_t exit_code;
    // Whether the program ends by an exception that nothing handles, which Wine must report.
    bool unhandled_exception;
    char *expected;
    // The expected output of every run after the first, or NULL when all runs have "expected".
    char *expected_later;
    // The pool's size in MiB, or 0 for the default; and the pool check.
    unsigned pool_mib;
    pp_pool_check_t pool_check;
    // How many regions of the pool the fork keeps for images in pool mode: 1 unless the case asks
    // for 2.
    unsigned pool_image_regions;
    // The display that the harness attaches, and the one that it resizes to; has_display is
    // false for a case without one.
    bool has_display;
    pp_case_display_t display;
    bool has_resize;
    pp_case_display_t resize;
    // The image that the harness reads while the program keeps its last frame; has_image is false
    // for a case without one.
    bool has_image;
    pp_case_image_t image;
    // The size of that image in pixels; both are 0 for a case without one.
    unsigned drawable_width;
    unsigned drawable_height;
    // Whether a program with a display paints nothing for the harness and ends by itself.
    bool ends_itself;
    // Whether the runs have the checks of the graphics layer without an image to compare.
    bool graphics_checks;
    // Whether the runs share a temporary shader cache folder.
    bool shader_cache;
    // The memory stub that the harness plants before the session starts, in MiB; has_memory is
    // false for a case without one.
    bool has_memory;
    unsigned memory_available_mib;
    unsigned memory_footprint_mib;
    // What the case does with the memory tier.
    pp_case_tier_t memory_tier;
    // Whether the program starts with its folder as program_folder.
    bool program_folder;
    // The folder of drive_c that the program starts in, NULL for a case without one.
    char *working_folder;
    // Whether the harness mounts a case-sensitive volume at C:\paneport-tests\volume for each
    // run (volume.h).
    bool case_sensitive_volume;
    // Whether the host's count of presents is compared with the program's count of frames.
    bool present_count;
    // The frame rate cap, in frames per second, whose interval the harness reports next to the
    // presents' times; 0 for a case without one.
    unsigned frame_rate_cap;
    // What the case checks of the program's sound.
    pp_case_audio_t audio;
    // What the case does with input.
    pp_case_input_t input;
    // How many dead Mach names the run may leave ("dead_names_max"); has_dead_names_max is false
    // for a case without the member, which is not checked, since 0 is a bound of its own.
    bool has_dead_names_max;
    unsigned dead_names_max;
    // Whether the program starts the way the app starts it on a device.
    pp_case_device_t device_like;
    // Whether the runs after the first reuse the prefix of the run before.
    bool keep_prefix;
    // Which build of the program runs.
    pp_case_architecture_t architecture;
    // Which build the companions come from ("companions_architecture"), the program's without the
    // member.
    pp_case_architecture_t companions_architecture;
    // Which addresses the child takes, so that the program cannot start.
    pp_case_taken_t taken;
    // Whether the harness gives the host a Steam token before the session.
    bool steam_token;
} pp_case_t;

// The prefix of the program's output lines that the comparison of a case with an image ignores.
#define PP_CASE_IGNORED_PREFIX "info: "

// Whether a case runs in pool mode only: it has pool_mib, pool_check or memory_tier.
bool pp_case_needs_pool(const pp_case_t *test);

// Whether a program case needs a session, which multi mode does not have: it has a display, a
// memory stub, program_folder, audio, input, steam_token, a second process, taken addresses, a
// refused launch, left_behind, stop_at, dock_host, graphics_checks or an exit code above 255, or it
// keeps its prefix, whose runs multi mode does not tell apart.
bool pp_case_needs_session(const pp_case_t *test);

// Whether a case's runs have Metal's API validation and fail for an error of the graphics layer:
// it has an image or graphics_checks.
bool pp_case_checks_graphics(const pp_case_t *test);

// Whether a case's program never runs, so that it has no output and uses nothing: its addresses are
// taken, or the session refuses it.
bool pp_case_never_runs(const pp_case_t *test);

// The file name under which a case's program lies in the prefix: that of "launch_as", or its own.
const char *pp_case_launch_name(const pp_case_t *test);

// The most children that a run of the case may have.
unsigned pp_case_most_children(const pp_case_t *test);

// Whether a case's "modes" allows a run in the mode, "single", "pool" or "multi"; true for a case
// without "modes", and false for any other name when it has them.
bool pp_case_runs_in_mode(const pp_case_t *test, const char *mode);

// The names of the modes in a set of PP_CASE_MODE_ bits, for a message: "multi", "single and pool",
// "single, pool and multi". A set without a bit gives "no".
const char *pp_case_modes_text(unsigned modes);

// Parses the text of a case file, length bytes long. On success it fills result, which the
// caller frees with pp_case_free; on failure it writes a message with the line number into
// error and leaves nothing to free.
bool pp_case_parse(const char *text, size_t length, pp_case_t *result, char *error,
                   size_t error_size);

// Reads and parses the case file at path, as pp_case_parse does.
bool pp_case_read(const char *path, pp_case_t *result, char *error, size_t error_size);

// The name that a session case gives its kind in its "session" member, such as "start_stop", or
// "program" for PP_CASE_PROGRAM.
const char *pp_case_kind_name(pp_case_kind_t kind);

// The environment of a case's runs in multi mode: the first PP_CASE_MAX_ENVIRONMENT entries of
// base, the NULL-terminated environment that the harness got, without WINEPREFIX and without the
// variables that the case sets; then the case's variables; then WINEPREFIX naming prefix. The
// caller frees the array and the new WINEPREFIX, which owned returns; the other strings stay
// owned by base and by the case. Returns NULL when out of memory.
char **pp_case_environment(const pp_case_t *test, char *const base[], const char *prefix,
                           char **owned);

// The environment of the harness's child in single mode: the first PP_CASE_MAX_ENVIRONMENT
// entries of base without WINEPREFIX, without PANEPORT_AUDIO_CAPTURE and without the variables
// that the case sets, which reach the session through its configuration instead, so that no
// inherited value competes with them. A device-like case also loses WINEDEBUG and
// WINEDLLOVERRIDES, which eng/mac/run-harness.sh exports for every case and the app does not set.
// Then the entries of added, which the harness gives the child, up to the NULL that ends them;
// base's entries of the same names are left out. The caller frees the array; the strings stay owned
// by base and by the caller. Returns NULL when out of memory.
char **pp_case_inherited_environment(const pp_case_t *test, char *const base[],
                                     char *const added[]);

// Frees what pp_case_parse put in a case, and clears it.
void pp_case_free(pp_case_t *value);

// Reads the whole file at path into a NUL-terminated buffer of at most limit bytes, which the
// caller frees. Shared with the reader of expected outputs and of the child's result.
char *pp_read_file(const char *path, size_t limit, size_t *length, char *error, size_t error_size);

#endif
