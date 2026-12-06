// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.DeviceTest;

// Reads the lines that pp_test_log_address_map logs (src/native/host/address_space.c) for what the
// L4 evidence asks of them: what lies at 0x140000000, the preferred base of an x86-64 EXE, each run of
// other executable pages, and the map's last line with its totals and where the map ends. Paneport has
// no log export, so the JIT pool layout page shows them.
internal sealed class AddressMapLines
{
    private const string Prefix = "address map: ";
    private const string OtherPrefix = "address map other: ";
    private const string TotalsStart = Prefix + "max_address ";
    private const ulong ExeBase = 0x1_4000_0000;

    private string? _totals;
    private string? _atExeBase;
    private string? _protection;
    private readonly List<string> _others = [];

    // The last line of the walk arrived.
    public bool Complete => _totals is not null;

    public void Add(string line)
    {
        if (line.StartsWith(OtherPrefix, StringComparison.Ordinal))
        {
            // "address map other: <start>-<end> <prot>/<max> <KiB> KiB tag <n> image <name|none>": a run of
            // executable pages that lie in neither the pool nor an image nor the system's shared memory.
            _others.Add(line);
        }
        else if (line.StartsWith(TotalsStart, StringComparison.Ordinal))
        {
            _totals = line;
        }
        else if (line.StartsWith(Prefix, StringComparison.Ordinal))
        {
            // "address map: <start>-<end> <rwx> <size> KiB[ shared]"
            var parts = line[Prefix.Length..].Split(' ');
            var range = parts[0].Split('-');
            if (parts.Length >= 2 && range.Length == 2
                && ulong.TryParse(range[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var start)
                && ulong.TryParse(range[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var end)
                && start <= ExeBase && ExeBase < end)
            {
                _atExeBase = line;
                _protection = parts[1];
            }
        }
    }

    // pp_init reserves the base with inaccessible memory, so any other protection there belongs to
    // something that was mapped before it. A missing line does not tell whether nothing is mapped
    // there or the line itself was dropped.
    public string Describe()
    {
        var exeBase = _atExeBase is null
            ? "0x140000000: no line for it arrived. Nothing is mapped there, or the line was dropped. Tap again."
            : _protection == "---"
                ? $"0x140000000: reserved, as it should be before a session.\n{_atExeBase}"
                : $"0x140000000: taken by something else before pp_init.\n{_atExeBase}";
        var others = _others.Count == 0 ? string.Empty : string.Join('\n', _others) + "\n";
        return $"{exeBase}\n{others}{_totals ?? "The map's last line did not arrive. Tap again."}";
    }
}
