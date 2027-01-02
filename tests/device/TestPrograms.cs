// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Sessions;

namespace Paneport.DeviceTest;

// The test programs of tests/win32 that the flavor bundles as test-programs/ with their list of
// SHA-256 hashes (C-0009 section 4). The ios job checks that the list is the one of the files that
// the builds job built, and the runtime job fails when the files that it runs differ from those
// (C-0011 section 4). This check, made once for each launch, is that the installed files still
// match the list. A program that does not match makes the whole list unusable.
internal sealed record TestPrograms(IReadOnlyList<GuestProgram> Programs, string? Problem)
{
    public const string SumsFile = "SHA256SUMS";
    public const string SampleFile = "console.exe";

    private const int HashLength = 64;

    // What each program is for, in the order of the page's list. A program that the list of hashes
    // names and this table lacks is shown after them, without a description.
    private static readonly (string File, string[] Arguments, string Description, bool UsesDisplay)[] s_known =
    [
        (SampleFile, [], "L4's sample program: a greeting, the CPU features, a checksum, exception handling and threads.", false),
        ("file_io.exe", [], "File operations on drive C:, the user name and the profile folder.", false),
        ("saves.exe", [], "What a game writes, in each way that engines use, and a counter in a file and in the registry. Run it twice, with a new start of the app between: the second run must read what the first one left.", false),
        ("saves.exe", ["region"], "The code pages, language and time zone that a program gets here, and a file named in that code page.", false),
        ("threads.exe", [], "Threads, events, clocks, and a thread suspended again and again.", false),
        ("cpu_features.exe", [], "What CPUID reports, compared with Windows, and four of the instruction sets that it names.", false),
        ("checksum.exe", [], "The checksum of a fixed 64 MiB buffer, with its throughput.", false),
        ("speed.exe", [], "What one load, store, locked operation, comparison and call to the wineserver costs, and how late a sleep ends. It judges none of the figures.", false),
        ("compile.exe", [], "How long FEX takes to compile a program: 4096 functions called in two passes, the first of which compiles them. It judges no time.", false),
        ("compile.exe", ["--copies", "8"], "The same for a program eight times as large, 18 MB of code, which fills FEX's code buffer.", false),
        ("compile.exe", ["--copies", "2", "--threads", "80"], "The same with 80 threads that start on the way and then wait, and how many addresses a thread takes.", false),
        ("aligned.exe", [], "Memory at aligned addresses beside small gaps, which must never lie over other memory.", false),
        ("block_cache.exe", [], "Code that changes under the same name: a copy of the program with a patched file, and code written over older code.", false),
        ("thread_waits.exe", [], "Threads that wait in ten ways while the program stops them and reads their registers, as Unity does.", false),
        ("sections.exe", [], "Sections of 4 KiB, as the programs of players have them: data beside constants, shared data off a host page, code beside data.", false),
        ("sections_large.exe", [], "The same with 24 MiB of code.", false),
        ("game_imports.exe", [], "The 20 modules that a game made with GameMaker imports, loaded before the program starts.", false),
        ("video_open.exe", [], "A short video opened in the three ways that games use. Each has to end with an error soon, since nothing here can decode a video yet.", false),
        ("computer_name.exe", ["PANEPORT"], "The computer's name from Windows' calls and from the environment.", false),
        ("seh.exe", [], "Structured exception handling, with vectored handlers.", false),
        ("missing_dll.exe", [], "A program whose library is missing. It must end with exit code 0xC0000135, and the console must name paneport_absent.dll.", false),
        ("failures.exe", ["null-read"], "A crash: the program reads address 0. It must end with exit code 0xC0000005, and the console must show the page fault.", false),
        ("failures.exe", ["missing-function"], "A call of a function that Wine lacks. It must end with exit code 0x80000100, and the console must name the function.", false),
        ("shared_data.exe", [], "The shared user data at its fixed address, 0x7ffe0000.", false),
        ("pool.exe", ["requests"], "Requests for executable memory that the JIT code pool serves or refuses.", false),
        ("pool.exe", ["generated"], "40000 functions that the program generates itself, called in two passes.", false),
        ("jit.exe", [], "Code that the program generates, patches and faults in at run time, as a game's JIT compiler does: 18 checks.", false),
        ("memory.exe", [], "The physical memory that each Windows call reports, which the app derives from its memory limit.", false),
        ("tier.exe", [], "256 MiB committed, filled, read back and freed in blocks of 16 MiB.", false),
        ("in_turn.exe", ["graphics"], "The graphics checks that need no display in turn, each as a process of its own: 18 runs of the programs of Direct3D 10 and 11, D3DX and Direct2D, from harmless to risky, with a table of the verdicts at the end. It takes some minutes. A run that hangs is ended after five, and the next one goes on. A fault of the graphics layer may end the app. It shows nothing.", false),
        ("in_turn.exe", ["graphics32"], "The same 18 runs with the 32-bit programs. It shows nothing.", false),
        ("window.exe", [], "A borderless window over the whole game screen, filled with one color and then another, five seconds each. The console shows the game screen for it.", true),
        ("d3d11_triangle.exe", [], "A Direct3D 11 triangle in a window over the game screen for 10 seconds, with the frame rate at the end.", true),
        ("d3d11_triangle.exe", ["--seconds", "60"], "The same triangle for 60 seconds, with a heartbeat every 10 seconds, for a short check of the display.", true),
        ("d3d11_triangle.exe", ["--seconds", "720"], "The same triangle for 12 minutes, the run of the phase 1 gate: the status line shows the time since the detach, the frames and the memory scans.", true),
        ("d3d11_draws.exe", [], "What a 2D game draws on Direct3D 11: textures, blending, dynamic buffers, drawing into textures, depth. It compares the pixels, prints which compressed formats DXMT offers, and shows nothing.", false),
        ("d3d11_draws.exe", ["bc"], "The same for compressed textures, BC1 to BC7, as most games bring them.", false),
        ("d3d11_load.exe", [], "600 frames of 1500 small textured quads, as a 2D game draws them, with the time of one draw and of a frame at the end. It judges no time.", true),
        ("d3d11_scenes.exe", [], "How a 3D game draws a lit scene on Direct3D 11: color views, several render targets, mip maps, cube maps, shadow maps, linear filtering and 4x multisampling. It compares the pixels and shows nothing.", false),
        ("d3d11_compute.exe", [], "What a 3D game does beside its draws: compute shaders, instances, queries and command lists. It reads every result back, compares it and shows nothing.", false),
        ("d3d11_compute.exe", ["refused"], "Shader combinations that Direct3D allows and Metal may refuse, each on a device of its own and followed by normal draws that must still be right. The program may end at one of them.", false),
        ("d3d11_stages.exe", [], "Geometry shaders, tessellation and stream output as 3D games use them. It compares the pixels and shows nothing.", false),
        ("d3d11_stages.exe", ["gaps"], "Uses of the same stages that the graphics layer, by its source, lacks or gets wrong, each on a device of its own. The program may end at one of them.", false),
        ("d3d11_stages.exe", ["gap-short"], "A patch draw with too few points. It should draw nothing, and may stop the GPU for a while.", false),
        ("d3d11_rules.exe", [], "What a shader reads and writes at the edges of Direct3D 11's rules, such as past the end of a buffer. It reads everything back and shows nothing.", false),
        ("d3d11_rules.exe", ["--survive", "ask"], "Questions about the same rules that only a run can answer. The graphics work may be lost at the last two, which reach far past a buffer.", false),
        ("d3d11_rules.exe", ["--survive", "vertices-stages"], "Vertices past the end of their buffer in geometry shaders and tessellation, which only a phone can draw.", false),
        ("d3dx_textures.exe", [], "Textures that the D3DX libraries of Direct3D 10 and 11 load from BMP, PNG and DDS pictures, as small games do. It reads everything back and shows nothing.", false),
        ("shader_includes.exe", [], "Shaders that include other files, compiled from files by paths of several forms, and sources in memory that end in a zero byte. It shows nothing.", false),
        ("constant_rows.exe", [], "Times three scenes with and without the check that gives 0 for a constant past the end of its buffer, in six processes of its own; it shows nothing and judges no time.", false),
        ("d3d10_stream.exe", [], "What a game of Direct3D 10 does with stream output, which draws as well there, with predicates and with render target views. It reads everything back and shows nothing.", false),
        ("d3d11_edges.exe", [], "Direct3D 11 calls that Windows forgives or answers in its own way, such as clearing nothing or a read-only depth view, and textures that games make in ways that are easy to get wrong. It compares what comes back and shows nothing. The program may end at one of them.", false),
        ("d3d11_edges.exe", ["no-vertex-shader"], "Draws without a vertex shader, which should be left out. The program may end there.", false),
        ("d3d11_refusals.exe", [], "Direct3D 11 and DXGI calls that Windows refuses or answers in its own way, such as a texture that cannot be made or a query that was never asked, each followed by a draw that must still be right. It shows small windows and asks for full screen once. The program may end at one of them.", true),
        ("d3d10_draws.exe", [], "What games of Direct3D 10 do, with its state block and effects. It compares the pixels and shows nothing.", false),
        ("d3d10_draws.exe", ["--survive", "gaps"], "Uses of Direct3D 10 that the graphics layer, by its source, gets wrong or leaves out.", false),
        ("d3d10_draws.exe", ["window"], "A Direct3D 10 device with its swap chain, frames on a small window and new buffers.", true),
        ("direct2d.exe", [], "Direct2D shapes, bitmaps and text on Direct3D surfaces, also between Direct3D draws. It shows nothing.", false),
        ("direct2d.exe", ["--survive", "gaps"], "A Direct2D layer, which Wine by its source does not apply.", false),
        ("swap_chains.exe", [], "The swap chains that engines make: formats, buffer counts, waiting for a frame, ways to present, new sizes, and the interfaces that they ask the device for. It shows a small window.", true),
        ("swap_chains.exe", ["target"], "A game window that changes its size through DXGI's ResizeTarget, and back, with frames in each size.", true),
        ("swap_chains.exe", ["fullscreen"], "Full screen as DXGI does it: the display modes, the change into full screen and back, with frames in each.", true),
        ("swap_chains.exe", ["borderless"], "A window that loses its frame and covers the whole game screen, with the swap chain resized to it and back.", true),
        ("small_window.exe", ["--demo"], "A game window that is smaller than the game screen, for 80 seconds: a wide one, the same with a box inside it and with one that stands out of it, a tall one and one over the whole screen, ten seconds each. It must show whole, centered and with its yellow border, and a white square follows the finger.", true),
        ("screen_sizes.exe", ["--demo"], "A game that switches to other screen sizes, for half a minute: 640x480 drawn with GDI, then with 8 bits, a 1280x720 full screen of Direct3D 11, two of DirectDraw and the game screen's own size, five seconds each. Each must show whole and in its own shape, with black beside all but the last.", true),
        ("tone.exe", [], "The audio endpoints, then a 440 Hz tone of 2 seconds through WASAPI.", false),
        ("tone.exe", ["--xaudio2"], "The same tone through XAudio2.", false),
        ("tone.exe", ["--seconds", "30"], "A tone of 30 seconds, for a check of an interruption.", false),
        ("smoke.exe", [], "The L6 smoke program: its memory status, then a turning Direct3D 11 triangle with a steady 440 Hz tone for 60 seconds. With a controller, the left stick changes the turn and the bottom face button the color.", true),
        ("smoke.exe", ["--seconds", "600"], "The same smoke program for 10 minutes, the run of the L6 gate: the controller, an interruption while the tone plays, and the end with \"End program\" in the status line.", true),
        ("smoke.exe", ["--pixel-constants", "--seconds", "20"], "The smoke program for 20 seconds with its pixel shader reading the triangle's color from the constant buffer, a draw that the macOS harness loses. A turning triangle means that the phone draws it; at the end the console shows the check of the last frame and a scan of the whole frame.", true),
        ("loader_report.exe", [], "Where the loader mapped the program and where it was linked to load: the machine type, the image base, the relocation directory and whether it loaded at its preferred base.", false),
        ("loader_report_fixed.exe", [], "The same report for a program linked at a fixed base without relocations, which loads at its preferred base or not at all.", false),
        ("vectored.exe", [], "Exceptions caught by vectored handlers, and by the handlers of Windows itself.", false),
        ("text.exe", [], "Latin letters drawn with DirectWrite and GDI. It compares the pixels, and shows nothing.", false),
        ("text.exe", ["cjk"], "Chinese, Japanese and Korean letters drawn with GDI under the names of Windows' fonts. It compares the pixels, and shows nothing.", false),
        ("text.exe", ["cjk-directwrite"], "The same letters with DirectWrite.", false),
        ("text.exe", ["cjk-gdiplus"], "The same letters with GDI+, as a launcher draws them.", false),
        ("crypto.exe", [], "A program that imports crypt32.dll, as a Unity player does: the store of the root certificates, and a secret protected and unprotected.", false),
        ("controls.exe", [], "Two dialogs with the controls that every Windows has. They end before they show anything.", true),
        ("tls.exe", [], "HTTPS with itself: a TLS server and clients through Schannel and winhttp over the loopback interface, and a certificate that nobody trusts, which must be refused.", false),
        ("d3d11_calls.exe", [], "Direct3D 11 calls that few games make: copies between compressed and plain textures, a command list in another one, and calls that must be refused without ending the program. It draws nothing.", false),
        ("dxgi_calls.exe", [], "How a game finds its graphics card, its display and the object that makes its swap chain. It draws nothing.", false),
        ("d3d11_calls.exe", ["d3d12-first"], "A program that asks for Direct3D 12 first: the answer must be no, and Direct3D 11 must work after it.", false),
        ("modules.exe", ["unity"], "Loads each module that a Unity player imports or loads later, with a line for each.", false),
        ("modules.exe", ["unreal"], "The same for the modules that a large C++ engine asks for.", false),
        ("modules.exe", ["gamemaker"], "The same for the modules that a game made with GameMaker imports or loads later.", false),
        ("modules.exe", ["launcher"], "The same for the modules that a launcher with a web view asks for.", false),
        ("modules.exe", ["unix"], "The modules of Wine that have a Unix part. Some do not load, which the program reports without failing.", false),
        ("adapters.exe", [], "The network adapters, addresses, routes and sockets that a game asks for as it starts, and whether the answers agree. It needs a network, and it shows no address.", false),
        ("engine_addresses.exe", [], "Reserves the address space that games on a browser engine ask for, in this process and then in a child, and says what was given and what was refused. A refusal is no failure. It shows nothing.", false),
        ("x86_loader_report.exe", [], "The first 32-bit program: where the loader mapped it, and memory above 2 GiB.", false),
        ("x86_loader_report_fixed.exe", [], "The same report for a 32-bit program without relocations, which loads at 0x400000 or not at all.", false),
        ("x86_vectored.exe", [], "The exceptions of vectored.exe in a 32-bit program, with faults in its own memory.", false),
        ("x86_threads.exe", [], "Threads, events, clocks, and a thread suspended again and again, in a 32-bit program.", false),
        ("x86_checksum.exe", [], "The checksum of a fixed 64 MiB buffer in a 32-bit program, with its throughput.", false),
        ("x86_cpu_features.exe", [], "What CPUID reports to a 32-bit program, compared with Windows.", false),
        ("x86_file_io.exe", [], "File operations of a 32-bit program on drive C:.", false),
        ("x86_pool.exe", ["requests"], "Executable memory of a 32-bit program: code that it writes, runs and writes again.", false),
        ("x86_pool.exe", ["generated"], "Functions that a 32-bit program generates itself, called in two passes from the JIT code pool.", false),
        ("x86_jit.exe", [], "Code that a 32-bit program generates, patches and faults in at run time: 14 checks.", false),
        ("x86_window.exe", [], "The borderless window of window.exe, made by a 32-bit program.", true),
        ("x86_controls.exe", [], "The dialogs of controls.exe in a 32-bit program.", true),
        ("x86_d3d11_triangle.exe", [], "The Direct3D 11 triangle of d3d11_triangle.exe for 10 seconds, drawn by a 32-bit program.", true),
        ("x86_d3d11_draws.exe", [], "The draws of d3d11_draws.exe in a 32-bit program.", false),
        ("x86_d3d11_load.exe", [], "The 1500 quads a frame of d3d11_load.exe, drawn by a 32-bit program.", true),
        ("x86_dxgi_calls.exe", [], "The questions of dxgi_calls.exe about the graphics card and the display, asked by a 32-bit program.", false),
        ("x86_d3d11_calls.exe", [], "The Direct3D 11 calls of d3d11_calls.exe in a 32-bit program.", false),
        ("x86_d3d11_scenes.exe", [], "The lit scene of d3d11_scenes.exe in a 32-bit program.", false),
        ("x86_d3d11_compute.exe", [], "The compute shaders, instances, queries and command lists of d3d11_compute.exe in a 32-bit program.", false),
        ("x86_direct2d.exe", [], "The Direct2D drawing of direct2d.exe in a 32-bit program.", false),
        ("x86_d3d10_draws.exe", [], "The Direct3D 10 work of d3d10_draws.exe in a 32-bit program.", false),
        ("x86_d3d10_stream.exe", [], "The stream output, predicates and views of d3d10_stream.exe in a 32-bit program.", false),
        ("x86_d3d11_edges.exe", [], "The forgiven calls of d3d11_edges.exe in a 32-bit program. The program may end at one of them.", false),
        ("x86_d3d11_rules.exe", [], "The edges of Direct3D 11's rules of d3d11_rules.exe in a 32-bit program.", false),
        ("x86_d3d11_stages.exe", [], "The geometry shaders, tessellation and stream output of d3d11_stages.exe in a 32-bit program.", false),
        ("x86_d3dx_textures.exe", [], "The textures of d3dx_textures.exe in a 32-bit program.", false),
        ("x86_smoke.exe", [], "The smoke program as a 32-bit program, for 60 seconds: a turning triangle, a steady tone and the controller.", true),
    ];

    public GuestProgram? Sample => Programs.FirstOrDefault(program => program.File == SampleFile);

    // Reads and checks the folder. It never throws: the app starts with or without its programs.
    public static TestPrograms Read(string folder)
    {
        try
        {
            var sums = Path.Combine(folder, SumsFile);
            if (!File.Exists(sums))
            {
                return Unusable("This build has no Windows test programs.");
            }

            var files = new List<string>();
            foreach (var line in File.ReadAllLines(sums))
            {
                // A line is "<64 lowercase hexadecimal digits>  <name>", as shasum writes it.
                var name = line.Length > HashLength + 2 && line[HashLength] == ' ' && line[HashLength + 1] == ' '
                    ? line[(HashLength + 2)..]
                    : string.Empty;
                if (name.Length == 0 || name != Path.GetFileName(name) || files.Contains(name, StringComparer.Ordinal))
                {
                    return Unusable($"{SumsFile} is malformed.");
                }

                var path = Path.Combine(folder, name);
                if (!File.Exists(path))
                {
                    return Unusable($"{name} is missing.");
                }

                using var stream = File.OpenRead(path);
                if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), line[..HashLength], StringComparison.Ordinal))
                {
                    return Unusable($"{name} differs from its SHA-256 in {SumsFile}.");
                }

                files.Add(name);
            }

            var known = s_known
                .Where(entry => files.Contains(entry.File, StringComparer.Ordinal))
                .Select(entry => new GuestProgram(string.Join(' ', [entry.File, .. entry.Arguments]), entry.File, entry.Arguments, entry.Description)
                {
                    UsesDisplay = entry.UsesDisplay,
                });
            var others = files
                .Where(file => !s_known.Any(entry => entry.File == file))
                .Select(file => new GuestProgram(file, file, [], string.Empty));
            return new TestPrograms([.. known, .. others], files.Count == 0 ? $"{SumsFile} names no program." : null);
        }
        catch (Exception exception)
        {
            // Only the type: a message of the file system names the path.
            return Unusable($"The Windows test programs cannot be read ({exception.GetType().Name}).");
        }
    }

    private static TestPrograms Unusable(string problem) => new([], problem);
}
