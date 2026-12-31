#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Scans app packages for what C-0009 section 6 lets no release hold, and fails if it finds any
// (S1.3.9, S9.1.3). The ios job runs it on both flavors of the app, and the release job on the
// release's .ipa and its notes, each with the allow-list eng/release/scan-allowlist.json.
//
// - What an Apple account leaves: a provisioning profile (provisioning-profile), and a team
//   identifier or an application-identifier prefix in a property list, XML or binary, or in a code
//   signature (team-identifier, app-identifier-prefix). Of each code signature in every 64-bit
//   Mach-O file, thin or in a fat file, it reads the code directories (slots 0 and 0x1000 to
//   0x1004), the entitlements in XML (slot 5) and in DER (slot 7), the launch constraints (slots 8
//   to 11), which are DER too, and the CMS blob (slot 0x10000). As structures it does not read the
//   requirements (slot 2), slots 0x10001 and 0x10002 or any other, nor the code directory's
//   identifier and hashes; the strings of all but the hashes still go through the content rules
//   below. A Mach-O file of a kind that it does not parse fails as unreadable. It lists the
//   entitlements of every code signature it finds, and fails a package that holds no app.
// - Personal data: the content rules of tools/Shared/PersonalData.cs, which tools/ScanPersonalData.cs
//   uses too, that C-0009 section 6 names: udid, ecid, serial-number, team-identifier,
//   app-identifier-prefix, email and local-path. It reads every entry: a text file line by line, a
//   property list as its keys, its string values and each key with its value, and any other file,
//   such as a Mach-O file, an assembly or an image, as the strings in it, runs of at least 4
//   printable characters, mostly 16 in machine code and in an asset catalog, in ASCII or UTF-8 and in
//   UTF-16LE, cut into windows of 64 Ki characters. A device model identifier, such as iPhone18,1 in a compat/ snapshot, matches no
//   rule. A hit shows
//   its line, with the nearest "## " heading above it in a Markdown file, the key above it in a
//   property list, or its byte offset in a binary file. A file whose matching would take more than
//   a few times its size, or longer than a pattern's time limit, fails as unreadable-content.
//   In a code signature, the strings leave out the bytes that hold hash values, the special and code
//   slots of a code directory and the content of the CMS blob, because printable runs among them
//   match a pattern by chance and no build step can leave text there. They are left out only of a
//   blob that lies inside its super blob and signature, clear of the other blobs, and of a code
//   directory whose hash size, slot counts and offsets agree with its layout; of any other, every
//   byte is read. The hashes are not recomputed. Everything else in a signature is read, and a hit
//   there also names the blob that it is in.
//   In a 64-bit little-endian Mach-O slice, thin or in a fat file, the strings also leave out the table
//   of function starts (LC_FUNCTION_STARTS), which holds the gaps between function starts as ULEB128
//   numbers: the gaps of 92 bytes between generated thunks read as two backslashes and match the UNC
//   path pattern by chance, and no build step can leave text there. It is left out only when its
//   command is 16 bytes long and its data is not empty, ends inside the slice (in a fat file, where
//   the fat header's size for the slice says) and inside the file, and lies inside the file range of
//   a __LINKEDIT segment of the slice (whose offset and size fit the file), clear of the code
//   signature, the symbol table and its strings, the dyld info, the tables of the dynamic symbol
//   table and the data of every other linkedit_data_command (segment split info, data in code, the
//   code signature DRs, the linker optimization hint, the atom info and any other 16-byte command
//   with the high bit set, such as the exports trie and the chained fixups); of any other slice
//   every byte is read. The symbol and string tables, the chained fixups, the exports trie and every
//   other byte of __LINKEDIT are read, since symbol names are text.
//   In a managed assembly, the strings leave out the bodies of its methods, its metadata tables and
//   its GUID heap, which hold instructions, tokens, flags, indexes and GUIDs, because printable runs
//   among them can match a pattern by chance and no build step can leave text there. The string
//   heaps, the blob heap, the resources, the debug directory's data, the fields' data and every
//   other byte are read, and a hit in a heap, in the resources or in the debug directory also names
//   it. They are left out only when every method body lies inside its section and clear of those
//   parts, of the metadata and of the start of each field's data; of any other assembly, and of one
//   that cannot be read for any reason, every byte is read.
//   In machine code, a run counts from 16 printable characters on, or from 4 on when a zero byte stands
//   behind it, as behind a string of C: two instructions beside each other can have the shape of an
//   e-mail address. Machine code is a section of a 64-bit little-endian Mach-O slice that is marked as
//   instructions alone, and a section with code and no data of a PE file that is no managed assembly.
//   It must lie inside its segment, its slice and the file, clear of every section of another kind, of
//   the headers and of __LINKEDIT; anywhere else a run counts from 4 on. A hit there says that it is in
//   machine code.
//   In an asset catalog, a run counts in the same way: its compressed pictures are as good as random
//   bytes, and the first icon of the app held seven of them with the shape of an e-mail address. An asset
//   catalog is a file named Assets.car that begins with the mark of its format, "BOMStore".
// - Signatures: every code directory carries the ad-hoc flag and not the linker's
//   (signature-not-ad-hoc, signature-linker-signed). With --entitlements, a Mach-O file without a
//   code signature fails (unsigned), and the app's executable must carry exactly the declared
//   entitlements in its XML and in its DER form, and every other Mach-O file none
//   (entitlements-differ).
// - Debug symbols: a STABS entry in a symbol table, other than the marker that Apple's strip writes
//   as the first entry of a file that it leaves without local symbols, or a __DWARF segment
//   (debug-symbols).
// - The exclusions of C-0009 section 4, by name (excluded-file): Valve's client, Microsoft's
//   runtimes and their installers, unless Wine built the file, Wine Mono, Wine Gecko, any .msi file
//   and Apple's Metal Shader Converter.
// - Build paths: a file that holds a --build-path, in UTF-8 or in UTF-16LE (build-path).
//
//   dotnet run tools/ScanPackage.cs -- [<option>...] <package.ipa>...  scan packages
//   dotnet run tools/ScanPackage.cs -- --self-test                     check every rule on generated packages
//
//   --allow-list <file>            excuse a content hit by its file and the SHA-256 of its text
//   --strict-allow-list            fail on an entry that excused nothing in a file that was scanned
//   --entitlements <plist>         the entitlements that the app's executable must carry
//   --extended-virtual-addressing  declare com.apple.developer.kernel.extended-virtual-addressing too
//   --build-path <text>            a folder of the build, such as $GITHUB_WORKSPACE; repeatable
//   --text <file>                  a text file outside the packages to scan too; repeatable
//
// A finding names the package, the file inside it and the rule, and for a content rule the SHA-256
// of the matched text and where it is, never the value, because CI logs are as public as the
// repository; a name in the file's path that a content rule fires on is left out, with what lies
// below it. Only a content hit can be allowed, in one file and with one hash. Exit codes: 0 clean,
// 1 findings, or a stale entry with --strict-allow-list, 2 usage, an allow-list or entitlements file
// that cannot be read, or a package that cannot be read. docs/design/ios-app-head.md section 11 and
// docs/design/release-engineering.md section 9.4 describe the rules.

#:include Shared/PersonalData.cs
#:include Shared/PropertyList.cs
#:property PublishAot=false

using System.Buffers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

try
{
    return args is ["--self-test"] ? SelfTest.Run() : Cli.Run(args, File.OpenRead, Console.Out, Console.Error);
}
catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 2;
}

// A finding: the file inside the package and the rule it breaks. A content finding also holds the
// SHA-256 of the matched text, in lowercase hex, where in the file it is, and the path by which an
// entry of the allow-list names the file; some other rules add a detail that holds no value, such
// as the keys of the entitlements that differ.
internal sealed record Finding(string Entry, string Rule)
{
    public string? Sha256 { get; init; }

    public string? Where { get; init; }

    public string? AllowPath { get; init; }

    public string? Detail { get; init; }
}

// What one package holds: its findings, the entitlements of each code signature in it, the number
// of its entries, the size of its largest, and the files whose content it scanned, by the paths
// that the allow-list names them by.
internal sealed record PackageReport(
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<string> Entitlements,
    int Entries,
    long Largest,
    IReadOnlySet<string> Scanned);

internal static class Rules
{
    public const string ProvisioningProfile = "provisioning-profile";
    public const string TeamIdentifier = "team-identifier";
    public const string AppIdentifierPrefix = "app-identifier-prefix";
    public const string UnreadableSignature = "unreadable-signature";
    public const string UnreadablePropertyList = "unreadable-property-list";
    public const string NoApp = "no-app";
    public const string SignatureNotAdHoc = "signature-not-ad-hoc";
    public const string SignatureLinkerSigned = "signature-linker-signed";
    public const string Unsigned = "unsigned";
    public const string EntitlementsDiffer = "entitlements-differ";
    public const string DebugSymbols = "debug-symbols";
    public const string ExcludedFile = "excluded-file";
    public const string BuildPath = "build-path";
    public const string UnreadableContent = "unreadable-content";

    // The content rules of tools/Shared/PersonalData.cs that C-0009 section 6 names. They are the
    // only rules that the allow-list can excuse.
    public static readonly string[] ContentIds =
        ["udid", "ecid", "serial-number", TeamIdentifier, AppIdentifierPrefix, "email", "local-path"];

    public static readonly ContentRule[] Content =
        [.. ContentIds.Select(id => PersonalData.Rules.Single(rule => rule.Id == id))];

    // The Info.plist of an app at the top of its bundle, in the package's Payload folder.
    public static readonly Regex AppInfo = new(@"^Payload/[^/]+\.app/Info\.plist$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The folder of an app in the package's Payload folder, which the allow-list leaves out of a path.
    public static readonly Regex AppFolder =
        new(@"^Payload/[^/]+\.app/", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The number before the name of a license text, which the allow-list leaves out of a path too.
    public static readonly Regex LicenseTextNumber =
        new(@"(?<=^licenses/texts/)[0-9]+-(?=[^/]+$)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // Keys whose value is a team identifier or a list of them, in profiles, entitlements, launch
    // constraints and the property lists that Xcode or a signing tool writes.
    public static readonly HashSet<string> TeamKeys = new(StringComparer.Ordinal)
    {
        "TeamIdentifier",
        "com.apple.developer.team-identifier",
        "team-identifier",
        "AppIdentifierPrefix",
        "ApplicationIdentifierPrefix",
        "DEVELOPMENT_TEAM",
    };

    private const string TeamPattern = "^(?=[A-Z0-9]*[0-9])(?=[A-Z0-9]*[A-Z])[A-Z0-9]{10}$";

    private const string PrefixedPattern =
        @"(?:^|[^A-Za-z0-9])(?=[A-Z0-9]*[0-9])(?=[A-Z0-9]*[A-Z])[A-Z0-9]{10}\.[A-Za-z*]|[A-Za-z0-9-]\.(?=[A-Z0-9]*[0-9])(?=[A-Z0-9]*[A-Z])[A-Z0-9]{10}(?:$|[^A-Za-z0-9.])";

    // The longest that matching one text may take. A text that takes longer makes its file
    // unreadable; the self-test shortens the limit, so that a short text shows it.
    public static TimeSpan MatchTimeout { get; set; } = TimeSpan.FromSeconds(1);

    // A team identifier: ten capital letters and digits, with at least one of each.
    public static bool IsTeam(string text) => Regex.IsMatch(text, TeamPattern, RegexOptions.CultureInvariant, MatchTimeout);

    // A team identifier in front of a bundle identifier, as application-identifier and
    // keychain-access-groups hold it, or appended to one, as sideloading tools re-sign apps.
    public static bool IsPrefixed(string text) => Regex.IsMatch(text, PrefixedPattern, RegexOptions.CultureInvariant, MatchTimeout);
}

internal static class Scanner
{
    // An entry of a package may hold at most 256 MiB, which bounds the memory that reading one
    // takes. Each package of the ios job is about 18 MB, compressed, and the scan prints the size of
    // each package's largest entry, so every run shows how far below the cap it stays. A larger
    // declared size, or data that runs past or stops short of the declared size, makes the package
    // unreadable. So does a stored entry whose compressed size is not its size: the scan reads the
    // central directory itself for the methods (ZipDirectory), because .NET's reader stops a deflated
    // entry at its declared size, and a stored one at its compressed size in some releases and at its
    // declared size in others, so that the data alone cannot tell the two cases apart.
    internal const long MaxEntryBytes = 256L * 1024 * 1024;

    // Scans the packages without options.
    internal static int ScanPackages(
        IReadOnlyList<string> paths, Func<string, Stream> open, TextWriter output, TextWriter error) =>
        ScanAll(new Settings { Packages = paths }, open, output, error);

    // Scans the packages at the same time and then the texts in turn, and reports each in the order
    // of the arguments, as a scan of one after the other would. One that cannot be read is reported
    // and the scan goes on with the next, so that one run shows every package; the result is then 2,
    // otherwise 1 for findings that the allow-list does not excuse, or for a stale entry of it with
    // --strict-allow-list, and 0 for none. An entry is stale when its file was scanned in this run
    // and it excused nothing in any package or text of the run.
    internal static int ScanAll(Settings settings, Func<string, Stream> open, TextWriter output, TextWriter error)
    {
        var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        var total = 0;
        var unreadable = 0;
        var scanned = new HashSet<string>(StringComparer.Ordinal);
        var used = new HashSet<AllowEntry>();
        void print(string line)
        {
            output.WriteLine(line);
            if (annotate)
            {
                output.WriteLine(Output.Annotation(line));
            }
        }

        void summarize(string name, int count, int excused)
        {
            output.WriteLine($"{name}: {count} findings.");
            if (excused != 0)
            {
                output.WriteLine($"{name}: {excused} hits excused by {settings.AllowList.Path}.");
            }
        }

        // The scans share only the options, which none of them changes. The allow-list, which keeps
        // what it excused, is applied below, by one thread.
        Task<PackageReport>[] scans =
        [
            .. settings.Packages.Select(path => Task.Run(() =>
            {
                using var stream = open(path);
                return Scan(stream, settings.Options);
            })),
        ];
        foreach (var (path, scan) in settings.Packages.Zip(scans))
        {
            var package = Path.GetFileName(path);
            PackageReport report;
            try
            {
                // Throws what the scan threw, and not an AggregateException around it.
                report = scan.GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                unreadable++;
                error.WriteLine($"{package}: error: {exception.Message}");
                if (annotate)
                {
                    output.WriteLine(Output.Annotation($"{package}: cannot be read"));
                }

                continue;
            }

            foreach (var entitlement in report.Entitlements)
            {
                output.WriteLine($"{package}: {entitlement}");
            }

            var (kept, excused) = settings.AllowList.Apply(report.Findings, used);
            foreach (var finding in kept)
            {
                print(Output.Line(package, finding));
            }

            scanned.UnionWith(report.Scanned);
            total += kept.Count;
            output.WriteLine($"{package}: {report.Entries} entries, the largest of {report.Largest} bytes.");
            summarize(package, kept.Count, excused);
        }

        foreach (var path in settings.Texts)
        {
            var name = Path.GetFileName(path);
            byte[] bytes;
            try
            {
                using var stream = open(path);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                unreadable++;
                error.WriteLine($"{name}: error: {exception.Message}");
                if (annotate)
                {
                    output.WriteLine(Output.Annotation($"{name}: cannot be read"));
                }

                continue;
            }

            var (kept, excused) = settings.AllowList.Apply(ScanText(name, bytes, settings.Options), used);
            foreach (var finding in kept)
            {
                print(Output.Line(null, finding));
            }

            scanned.Add(name);
            total += kept.Count;
            summarize(name, kept.Count, excused);
        }

        var stale = settings.AllowList.Stale(used, scanned);
        foreach (var entry in stale)
        {
            var line = $"{settings.AllowList.Path}: the entry for {entry.File}, {entry.Rule}, sha256 {entry.Sha256} "
                + "excused nothing in this run.";
            if (settings.Strict)
            {
                print(line);
            }
            else
            {
                output.WriteLine(line);
            }
        }

        return unreadable != 0 ? 2 : total != 0 || (settings.Strict && stale.Count != 0) ? 1 : 0;
    }

    // Scans one package, a zip archive such as an .ipa. A package needs an app: an Info.plist in
    // Payload/<name>.app/ whose CFBundleExecutable names a Mach-O file beside it, so that a
    // packaging mistake cannot pass for a clean package. Every entry but a provisioning profile,
    // which fails by its name alone, goes through the exclusions, the build paths and the content
    // rules, and every Mach-O file through the checks of its signatures and its symbols. The
    // entitlements are compared at the end, once the app's executable is known.
    public static PackageReport Scan(Stream package, ScanOptions? options = null)
    {
        options ??= new ScanOptions();
        if (!package.CanSeek)
        {
            // ZipArchive copies a stream that cannot seek, and so does the scan, which reads the
            // central directory itself as well.
            var copy = new MemoryStream();
            package.CopyTo(copy);
            package.Dispose();
            copy.Position = 0;
            package = copy;
        }

        using var archive = new ZipArchive(package, ZipArchiveMode.Read);
        RequireStoredSizes(package, archive);
        var findings = new List<Finding>();
        var entitlements = new List<string>();
        var machOFiles = new Dictionary<string, MachOFile>(StringComparer.Ordinal);
        var executables = new List<string>();
        var scanned = new HashSet<string>(StringComparer.Ordinal);
        var buildPaths = new BuildPaths(options.BuildPaths);
        var entries = 0;
        var largest = 0L;
        foreach (var entry in archive.Entries.Where(entry => !entry.FullName.EndsWith('/')).OrderBy(entry => entry.FullName, StringComparer.Ordinal))
        {
            entries++;
            largest = Math.Max(largest, entry.Length);
            var name = entry.FullName;
            if (name.EndsWith(".mobileprovision", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".provisionprofile", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new Finding(name, Rules.ProvisioningProfile));
                continue;
            }

            var bytes = Read(entry);
            var allowPath = AllowPath(name);
            if (Exclusions.Reason(name, bytes) is { } reason)
            {
                findings.Add(new Finding(name, Rules.ExcludedFile) { Detail = reason });
            }

            findings.AddRange(buildPaths.Find(name, bytes));
            var content = new ContentScan(name, allowPath, bytes.Length);
            var signatureMap = new SignatureMap();
            if (MachO.IsMachO(bytes))
            {
                var file = ScanSignature(name, bytes, findings, entitlements, content);
                machOFiles.Add(name, file);
                signatureMap = file.Map;
            }
            else if (Plist.IsPropertyList(name, bytes))
            {
                try
                {
                    var budget = new Budget();
                    var tree = Plist.Parse(bytes, budget);
                    Check(name, tree, findings, budget);
                    if (Rules.AppInfo.IsMatch(name) && tree is Dictionary<string, object> info
                        && info.GetValueOrDefault("CFBundleExecutable") is string executable)
                    {
                        executables.Add(name[..^"Info.plist".Length] + executable);
                    }

                    content.Tree(tree, name);
                }
                catch (Exception exception) when (exception is InvalidDataException or RegexMatchTimeoutException)
                {
                    findings.Add(new Finding(name, Rules.UnreadablePropertyList));
                }
            }

            content.Bytes(bytes, signatureMap, IsMarkdown(name));
            findings.AddRange(content.Findings);
            scanned.Add(allowPath);
        }

        if (!executables.Any(machOFiles.ContainsKey))
        {
            findings.Add(new Finding("Payload/", Rules.NoApp));
        }

        if (options.Entitlements is { } declared)
        {
            findings.AddRange(CheckEntitlements(machOFiles, executables, declared));
        }

        return new PackageReport([.. findings.Distinct()], [.. entitlements.Distinct()], entries, largest, scanned);
    }

    // Scans a text file outside the packages, such as the composed release notes, with the content
    // rules and the build paths. Its findings, and the allow-list, name it by its file name.
    public static List<Finding> ScanText(string name, byte[] bytes, ScanOptions options)
    {
        var findings = new BuildPaths(options.BuildPaths).Find(name, bytes).ToList();
        var content = new ContentScan(name, name, bytes.Length);
        content.Bytes(bytes, new SignatureMap(), IsMarkdown(name));
        findings.AddRange(content.Findings);
        return findings;
    }

    // The path by which the allow-list names an entry: the path below the app's folder, without
    // Payload/<name>.app/, so that one entry serves both flavors and the release, or the entry's
    // whole name outside an app. A license text goes without its number: tools/GenerateNotices.cs
    // counts the texts in the order of their names, so a new one moves those behind it.
    public static string AllowPath(string entry) => Rules.LicenseTextNumber.Replace(
        Rules.AppFolder.Match(entry) is { Success: true } app ? entry[app.Length..] : entry, string.Empty);

    private static bool IsMarkdown(string name) => name.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    // The signatures and symbols of a Mach-O file. A file whose signature cannot be read fails as
    // unreadable-signature, and the checks of its entitlements then skip it.
    private static MachOFile ScanSignature(
        string name, byte[] bytes, List<Finding> findings, List<string> entitlements, ContentScan content)
    {
        var signature = new Signature(bytes.Length);
        var file = new MachOFile(signature.Map);
        try
        {
            MachO.ReadSignatures(bytes, signature);
        }
        catch (InvalidDataException)
        {
            findings.Add(new Finding(name, Rules.UnreadableSignature));
            file.Unreadable = true;
            return file;
        }

        var signed = $"{name} (code signature)";

        // A code directory names a team, and the CMS blob holds a certificate, only when an Apple
        // identity signed the file; an ad-hoc signature has neither.
        if (signature.NamesTeam)
        {
            findings.Add(new Finding(signed, Rules.TeamIdentifier));
        }

        // codesign sets the ad-hoc flag in every code directory of an ad-hoc signature; the
        // signature that the linker writes for arm64 code carries the linker's flag beside it.
        if (signature.CodeDirectoryFlags.Any(flags => (flags & MachO.AdHocFlag) == 0))
        {
            findings.Add(new Finding(signed, Rules.SignatureNotAdHoc));
        }

        if (signature.CodeDirectoryFlags.Any(flags => (flags & MachO.LinkerSignedFlag) != 0))
        {
            findings.Add(new Finding(signed, Rules.SignatureLinkerSigned));
        }

        // Release device builds are stripped (C-0009 section 6): the linker's debug map leaves STABS
        // entries in the symbol table, and a dSYM file holds its DWARF in a segment of its own. The
        // one entry that strip writes itself names nothing of a build, and MachO lets it pass.
        var symbols = new List<string>();
        if (signature.Stabs)
        {
            symbols.Add("STABS entries in its symbol table");
        }

        if (signature.Dwarf)
        {
            symbols.Add("a __DWARF segment");
        }

        if (symbols.Count != 0)
        {
            findings.Add(new Finding(name, Rules.DebugSymbols) { Detail = string.Join(" and ", symbols) });
        }

        file.Unsigned = signature.UnsignedSlices != 0;

        // The DER of the entitlements and of the launch constraints is read as the XML form is, so
        // that each of its texts gets the same checks.
        foreach (var der in signature.Der)
        {
            try
            {
                var budget = new Budget();
                var tree = Der.Parse(der, budget);
                Check(signed, tree, findings, budget);
                var entitled = signature.DerEntitlements.Contains(der);
                if (entitled)
                {
                    // The DER holds a version and then the dictionary.
                    var dictionary = tree is List<object> { Count: 2 } parts ? parts[1] : tree;
                    file.Der.Add(dictionary is Dictionary<string, object> ? dictionary : tree);
                }

                content.Tree(tree, signed, entitled ? SignatureMap.DerEntitlements : SignatureMap.LaunchConstraint);
            }
            catch (Exception exception) when (exception is InvalidDataException or RegexMatchTimeoutException)
            {
                findings.Add(new Finding(name, Rules.UnreadableSignature));
                file.Unreadable = true;
            }
        }

        foreach (var xml in signature.Entitlements)
        {
            try
            {
                var budget = new Budget();
                var tree = Plist.Parse(xml, budget);
                if (tree is Dictionary<string, object> dictionary)
                {
                    foreach (var (key, value) in dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    {
                        // Only a Boolean value is printed; any other value could name the account,
                        // and so could a key that a content rule fires on.
                        var shown = value is bool flag ? (flag ? "true" : "false") : "(not shown)";
                        entitlements.Add($"{Output.Shown(name)}: entitlement {Entitlements.Key(key)} = {shown}");
                    }
                }

                Check(signed, tree, findings, budget);
                file.Xml.Add(tree);
                content.Tree(tree, signed, SignatureMap.Entitlements);
            }
            catch (Exception exception) when (exception is InvalidDataException or RegexMatchTimeoutException)
            {
                findings.Add(new Finding(name, Rules.UnreadableSignature));
                file.Unreadable = true;
            }
        }

        return file;
    }

    // With --entitlements: a Mach-O file with a slice that has no code directory fails as
    // unsigned, the app's executable must carry exactly the declared entitlements, in its XML and
    // in its DER form, and every other Mach-O file none. A file whose signature cannot be read has
    // failed already, and is skipped.
    private static IEnumerable<Finding> CheckEntitlements(
        Dictionary<string, MachOFile> files, List<string> executables, Dictionary<string, object> declared)
    {
        var readable = files.Where(pair => !pair.Value.Unreadable).OrderBy(pair => pair.Key, StringComparer.Ordinal);
        foreach (var (name, file) in readable)
        {
            if (file.Unsigned)
            {
                yield return new Finding(name, Rules.Unsigned);
                continue;
            }

            var expected = executables.Contains(name) ? declared : Entitlements.None;
            if (Entitlements.Differences(expected, file.Xml, file.Der) is { } detail)
            {
                yield return new Finding($"{name} (code signature)", Rules.EntitlementsDiffer) { Detail = detail };
            }
        }
    }

    // Walks a property list: a team key with a team identifier as its value, and any text that
    // holds a prefixed identifier. A text or container that the list shares is walked once, so the
    // walk follows the reader's own order and depth, and each visit counts against the budget that
    // reading the list began.
    private static void Check(string name, object tree, List<Finding> findings, Budget budget)
    {
        var walked = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void walk(object node)
        {
            budget.Spend();
            if (node is not (string or List<object> or Dictionary<string, object>) || !walked.Add(node))
            {
                return;
            }

            switch (node)
            {
                case Dictionary<string, object> dictionary:
                    foreach (var (key, value) in dictionary)
                    {
                        if (Rules.TeamKeys.Contains(key) && Texts(value).Any(Rules.IsTeam))
                        {
                            findings.Add(new Finding(name, Rules.TeamIdentifier));
                        }

                        if (Rules.IsPrefixed(key))
                        {
                            findings.Add(new Finding(name, Rules.AppIdentifierPrefix));
                        }

                        walk(value);
                    }

                    break;
                case List<object> list:
                    foreach (var item in list)
                    {
                        walk(item);
                    }

                    break;
                case string text when Rules.IsPrefixed(text):
                    findings.Add(new Finding(name, Rules.AppIdentifierPrefix));
                    break;
            }
        }

        walk(tree);
    }

    private static IEnumerable<string> Texts(object value) => value switch
    {
        string text => [text],
        List<object> list => list.OfType<string>(),
        _ => [],
    };

    // A stored entry holds its data as it is, so that its compressed size is its size. The scan checks
    // that in the central directory, whose methods it reads itself, and not in the data, which
    // depends on the .NET that runs the scan: 10.0.15 read a stored entry to its compressed size, and
    // 10.0.16 stops at its declared size, so that data past it went unseen. The sizes are those that
    // ZipArchive took from the same directory, with the Zip64 extra fields.
    private static void RequireStoredSizes(Stream package, ZipArchive archive)
    {
        var methods = ZipDirectory.Methods(package);
        var entries = archive.Entries;
        if (methods.Count != entries.Count)
        {
            throw new InvalidDataException("the central directory of the package lists another number of entries than the archive reader finds");
        }

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (methods[index] == ZipDirectory.Stored && entry.CompressedLength != entry.Length)
            {
                throw new InvalidDataException($"{entry.FullName} is stored, and its compressed size is not its size");
            }
        }
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntryBytes)
        {
            throw new InvalidDataException($"{entry.FullName} declares more than the {MaxEntryBytes} bytes that the scan reads of an entry");
        }

        var bytes = new byte[entry.Length];
        using var stream = entry.Open();
        try
        {
            stream.ReadExactly(bytes);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException($"the data of {entry.FullName} stops short of its declared size", exception);
        }

        return stream.ReadByte() < 0 ? bytes : throw new InvalidDataException($"the data of {entry.FullName} runs past its declared size");
    }
}

// The central directory of a zip archive, read here besides ZipArchive's own reading, for what
// ZipArchive does not show: the method of each entry. Every size comes from ZipArchive, which knows
// the Zip64 extra fields; the places of the directory come from the end record, or from the Zip64
// end record that its locator names, when the end record holds the largest value in a field.
internal static class ZipDirectory
{
    // The method of an entry that holds its data as it is.
    internal const ushort Stored = 0;

    private const uint EndSignature = 0x06054B50;
    private const uint LocatorSignature = 0x07064B50;
    private const uint End64Signature = 0x06064B50;
    private const uint EntrySignature = 0x02014B50;
    private const int EndSize = 22;
    private const int LocatorSize = 20;
    private const int End64Size = 56;
    private const int EntrySize = 46;
    private const int MaxComment = 0xFFFF;

    // The method of each entry, in the order of the directory. A directory that cannot be read is
    // an InvalidDataException; a stream that ends early is an EndOfStreamException.
    internal static List<ushort> Methods(Stream package)
    {
        var length = package.Length;
        var tail = new byte[(int)Math.Min(length, EndSize + MaxComment)];
        package.Seek(length - tail.Length, SeekOrigin.Begin);
        package.ReadExactly(tail);

        // The last end record, as ZipArchive finds it: the comment at its end may hold the signature.
        var end = -1;
        for (var offset = tail.Length - EndSize; offset >= 0 && end < 0; offset--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(offset)) == EndSignature)
            {
                end = offset;
            }
        }

        if (end < 0)
        {
            throw new InvalidDataException("the package has no end of central directory");
        }

        var record = tail.AsSpan(end);
        ulong count = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        ulong size = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        ulong start = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        if (count == 0xFFFF || size == 0xFFFFFFFF || start == 0xFFFFFFFF)
        {
            var endPosition = length - tail.Length + end;
            var locator = Block(package, endPosition - LocatorSize, LocatorSize, LocatorSignature);
            var end64 = Block(package, (long)BinaryPrimitives.ReadUInt64LittleEndian(locator.AsSpan(8)), End64Size, End64Signature);
            count = BinaryPrimitives.ReadUInt64LittleEndian(end64.AsSpan(32));
            size = BinaryPrimitives.ReadUInt64LittleEndian(end64.AsSpan(40));
            start = BinaryPrimitives.ReadUInt64LittleEndian(end64.AsSpan(48));
        }

        if (start > (ulong)length || size > (ulong)length - start || size > int.MaxValue)
        {
            throw new InvalidDataException("the central directory lies outside the package");
        }

        var directory = new byte[(int)size];
        package.Seek((long)start, SeekOrigin.Begin);
        package.ReadExactly(directory);
        var methods = new List<ushort>();
        for (var offset = 0; offset + EntrySize <= directory.Length
            && BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(offset)) == EntrySignature;)
        {
            methods.Add(BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 10)));

            // The name, the extra field and the comment follow the fixed part.
            var next = (long)offset + EntrySize
                + BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 28))
                + BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 30))
                + BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 32));
            if (next > directory.Length)
            {
                throw new InvalidDataException("an entry of the central directory runs past its end");
            }

            offset = (int)next;
        }

        return (ulong)methods.Count == count
            ? methods
            : throw new InvalidDataException("the central directory holds another number of entries than its end record declares");
    }

    // A block of the end of the archive, read from its place, that starts with the signature.
    private static byte[] Block(Stream package, long position, int size, uint signature)
    {
        if (position < 0 || position > package.Length - size)
        {
            throw new InvalidDataException("the Zip64 end of central directory lies outside the package");
        }

        var block = new byte[size];
        package.Seek(position, SeekOrigin.Begin);
        package.ReadExactly(block);
        return BinaryPrimitives.ReadUInt32LittleEndian(block) == signature
            ? block
            : throw new InvalidDataException("the Zip64 end of central directory is missing");
    }
}

// What one run scans, and with which options and allow-list.
internal sealed class Settings
{
    public IReadOnlyList<string> Packages { get; init; } = [];

    public IReadOnlyList<string> Texts { get; init; } = [];

    public AllowList AllowList { get; init; } = AllowList.Empty;

    public bool Strict { get; init; }

    public ScanOptions Options { get; init; } = new();
}

// The checks that options add to a scan: the entitlements that the app's executable must carry,
// which also make a Mach-O file without a code signature fail, and the build paths that no file
// may hold.
internal sealed class ScanOptions
{
    public Dictionary<string, object>? Entitlements { get; init; }

    public IReadOnlyList<string> BuildPaths { get; init; } = [];
}

// What the scan keeps of a Mach-O file for the checks that need the whole package: where the parts
// of its code signatures lie, whether a part of them could not be read, whether a slice has no code
// directory, and its entitlements in XML and in DER.
internal sealed class MachOFile(SignatureMap map)
{
    public SignatureMap Map { get; } = map;

    public bool Unreadable { get; set; }

    public bool Unsigned { get; set; }

    public List<object> Xml { get; } = [];

    public List<object> Der { get; } = [];
}

// Where the parts of a file's code signatures lie, for the strings that the content rules read: the
// byte range of each signature, the named parts that hold text, the other blobs, and the bytes that
// hold hash values, which the strings leave out. Of the bytes inside a signature, only hash values
// are left out, and never those of a part that holds text. Which bytes hold hash values is the file's
// own claim, taken only from a blob and a code directory that hold together (MachO.ReadSuperBlob and
// LocateCodeDirectory) and only within that blob's length. The hashes are not recomputed, so the
// slots of such a directory are taken at its word. Outside every signature, the tables of function
// starts that a slice's own claim places, which MachO.ReadThin takes only when it holds together, are
// left out too, and machine code is a part of its own, which gives fewer strings (Strings).
internal sealed class SignatureMap
{
    public const string MachineCode = "in machine code";
    public const string Identifier = "in a code directory's identifier";
    public const string TeamIdentifier = "in a code directory's team identifier";
    public const string CodeDirectory = "in a code directory";
    public const string Requirements = "in the requirements";
    public const string Entitlements = "in the entitlements";
    public const string DerEntitlements = "in the DER entitlements";
    public const string LaunchConstraint = "in a launch constraint";
    public const string Cms = "in the CMS blob";

    // More signatures, blobs and parts of them than a real file holds.
    private const int MaxParts = 4096;

    private readonly List<(long Start, long End)> _signatures = [];
    private readonly List<(long Start, long End, string Name)> _texts = [];
    private readonly List<(long Start, long End, string Name)> _blobs = [];
    private readonly List<(long Start, long End)> _hashes = [];
    private readonly List<(long Start, long End)> _tables = [];
    private readonly List<(long Start, long End)> _code = [];

    public void AddSignature(long start, long end) => Add(_signatures, (start, end));

    public void AddText(long start, long end, string name) => Add(_texts, (start, end, name));

    public void AddBlob(long start, long end, string name) => Add(_blobs, (start, end, name));

    public void AddHashes(long start, long end) => Add(_hashes, (start, end));

    // A table of function starts, which lies outside every signature.
    public void AddTable(long start, long end) => Add(_tables, (start, end));

    // A section that holds instructions alone, which lies outside every signature.
    public void AddCode(long start, long end) => Add(_code, (start, end));

    // The pieces of a file of the given length whose strings are read, in order, each with whether it
    // lies in a code signature and the name of the part that it is, or null outside every part.
    // Neighbors that are alike are one piece, so that only a change of part cuts a string.
    public IEnumerable<(int Start, int End, bool Signed, string? Part)> Pieces(int length)
    {
        int[] edges =
        [
            .. _signatures
                .Concat(_hashes)
                .Concat(_tables)
                .Concat(_code)
                .Concat(_texts.Select(part => (part.Start, part.End)))
                .Concat(_blobs.Select(part => (part.Start, part.End)))
                .SelectMany(range => new[] { range.Start, range.End })
                .Append(0)
                .Append(length)
                .Select(edge => (int)Math.Clamp(edge, 0, length))
                .Distinct()
                .Order(),
        ];
        var from = 0;
        (bool Signed, bool Read, string? Part) current = (false, true, null);
        for (var index = 0; index + 1 < edges.Length; index++)
        {
            var next = At(edges[index]);
            if (next == current)
            {
                continue;
            }

            if (current.Read && edges[index] > from)
            {
                yield return (from, edges[index], current.Signed, current.Part);
            }

            from = edges[index];
            current = next;
        }

        if (current.Read && length > from)
        {
            yield return (from, length, current.Signed, current.Part);
        }
    }

    // What the byte at the offset is: a part that holds text before anything, then a hash value,
    // then the blob around it.
    private (bool Signed, bool Read, string? Part) At(long offset)
    {
        bool holds(long start, long end) => offset >= start && offset < end;
        if (_tables.Any(range => holds(range.Start, range.End)))
        {
            return (false, false, null);
        }

        if (!_signatures.Any(range => holds(range.Start, range.End)))
        {
            return (false, true, _code.Any(range => holds(range.Start, range.End)) ? MachineCode : null);
        }

        if (_texts.FirstOrDefault(part => holds(part.Start, part.End)) is { Name: { } text })
        {
            return (true, true, text);
        }

        return _hashes.Any(range => holds(range.Start, range.End))
            ? (true, false, null)
            : (true, true, _blobs.FirstOrDefault(part => holds(part.Start, part.End)).Name);
    }

    private void Add<T>(List<T> list, T item)
    {
        if (_signatures.Count + _texts.Count + _blobs.Count + _hashes.Count + _tables.Count + _code.Count >= MaxParts)
        {
            throw new InvalidDataException("the code signatures have more parts than this reader reads");
        }

        list.Add(item);
    }
}

// The parts of a managed assembly whose strings the content rules read. Its text is in the string
// heaps, the blob heap, the resources, the data of its fields and its debug directory. The bodies of
// its methods, its metadata tables and its GUID heap hold instructions, tokens, flags, indexes and
// GUIDs: printable runs among them match a pattern by chance, and no build step leaves text there, so
// their bytes are left out, as the hash slots of a code signature are. Where they lie is the
// assembly's own claim, read with System.Reflection.Metadata, and it is taken only when it holds
// together: each method body lies inside its section, clear of the metadata, the heaps, the
// resources, the debug directory's data and the start of every field's data. Of an assembly whose
// claim does not hold, or that cannot be read, every byte is read.
// A custom attribute's value holds its strings one after another, each behind its length, and a
// length byte can be printable: that of 64 bytes is an at sign, which gives two names the shape of
// an address. So the blob heap, still read whole, is cut where such a string starts or ends beside
// an at sign, a letter or a digit, as far as the sizes of the types in its value are known. Beside
// any other byte it is not cut, so that a label in one string still meets its value in the next.
internal static class ManagedAssembly
{
    public const string UserStrings = "in the user strings";
    public const string Names = "in the string heap";
    public const string Blobs = "in the blob heap";
    public const string Resources = "in the managed resources";
    public const string Debug = "in the debug directory";

    // The pieces of the file whose strings are read, in order, each with the name of the part that
    // holds text that it is, or null elsewhere; null when every byte is to be read.
    public static List<(int Start, int End, bool Signed, string? Part)>? Pieces(byte[] bytes)
    {
        try
        {
            return (s_reader.Value ?? Read)(bytes);
        }
#pragma warning disable CA1031 // Whatever the reader throws, the safe answer is to read every byte.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    // A reader that the self-test puts in place of Read for its own flow only, so that a scan that
    // runs at the same time on another flow is not touched.
    private static readonly AsyncLocal<Func<byte[], List<(int Start, int End, bool Signed, string? Part)>?>?> s_reader = new();

    // Puts this reader in place of Read on the calling flow until the result is disposed, which puts
    // back the reader that was there before, so that scopes can nest.
    internal static IDisposable UseReader(Func<byte[], List<(int Start, int End, bool Signed, string? Part)>?> reader)
    {
        var scope = new ReaderScope(s_reader.Value);
        s_reader.Value = reader;
        return scope;
    }

    private sealed class ReaderScope(Func<byte[], List<(int Start, int End, bool Signed, string? Part)>?>? previous) : IDisposable
    {
        public void Dispose() => s_reader.Value = previous;
    }

    private static List<(int Start, int End, bool Signed, string? Part)>? Read(byte[] bytes)
    {
        using var pe = new PEReader(new MemoryStream(bytes, writable: false), PEStreamOptions.PrefetchEntireImage);
        if (!pe.HasMetadata)
        {
            return null;
        }

        var headers = pe.PEHeaders;
        var reader = pe.GetMetadataReader();
        var metadata = headers.MetadataStartOffset;
        var texts = new List<(long Start, long End, string Name)>();
        void heap(HeapIndex index, string name)
        {
            var start = metadata + (long)reader.GetHeapMetadataOffset(index);
            texts.Add((start, start + reader.GetHeapSize(index), name));
        }

        heap(HeapIndex.UserString, UserStrings);
        heap(HeapIndex.String, Names);
        heap(HeapIndex.Blob, Blobs);
        if (headers.CorHeader is { ResourcesDirectory: { RelativeVirtualAddress: not 0, Size: > 0 } resources })
        {
            var start = Offset(headers, resources.RelativeVirtualAddress).Start;
            texts.Add((start, start + resources.Size, Resources));
        }

        foreach (var entry in pe.ReadDebugDirectory())
        {
            if (entry.DataSize > 0)
            {
                texts.Add((entry.DataPointer, entry.DataPointer + (long)entry.DataSize, Debug));
            }
        }

        var bodies = new List<(long Start, long End)>();
        foreach (var handle in reader.MethodDefinitions)
        {
            var address = reader.GetMethodDefinition(handle).RelativeVirtualAddress;
            if (address != 0)
            {
                var (start, sectionEnd) = Offset(headers, address);
                var end = start + pe.GetMethodBody(address).Size;

                // System.Reflection.Metadata reads a body of a file only within the smaller of its
                // section's raw and virtual sizes, and throws otherwise, so today this check is
                // never reached; it stays for a reader that grows more lenient.
                if (end > sectionEnd)
                {
                    return null;
                }

                bodies.Add((start, end));
            }
        }

        // A body that covers text, or where the data of a field starts, is no body: the claim does
        // not hold. The data's length is its type's, which this reader does not work out.
        var code = Merge(bodies);
        var fields = reader.FieldDefinitions
            .Select(handle => reader.GetFieldDefinition(handle).GetRelativeVirtualAddress())
            .Where(address => address != 0)
            .Select(address => Offset(headers, address).Start);
        if (texts.Exists(part => Overlaps(code, part.Start, part.End))
            || Overlaps(code, metadata, metadata + (long)headers.MetadataSize)
            || fields.Any(start => Overlaps(code, start, start + 1)))
        {
            return null;
        }

        var unread = new List<(long Start, long End)>(code)
        {
            Range(metadata + (long)reader.GetHeapMetadataOffset(HeapIndex.Guid), reader.GetHeapSize(HeapIndex.Guid)),
        };
        var (tablesStart, tablesEnd) = (long.MaxValue, 0L);
        foreach (var table in Enum.GetValues<TableIndex>())
        {
            var rows = reader.GetTableRowCount(table);
            if (rows > 0)
            {
                var start = metadata + (long)reader.GetTableMetadataOffset(table);
                tablesStart = Math.Min(tablesStart, start);
                tablesEnd = Math.Max(tablesEnd, start + ((long)rows * reader.GetTableRowSize(table)));
            }
        }

        if (tablesEnd > 0)
        {
            unread.Add((tablesStart, tablesEnd));
        }

        return Split(bytes, Cut(bytes.Length, Merge(unread), texts), AttributeStrings(bytes, reader, metadata));
    }

    // The strings in the values of the custom attributes, as ranges of the file in order; none when
    // two of them lie over each other.
    private static List<(int Start, int End)> AttributeStrings(byte[] bytes, MetadataReader reader, int metadata)
    {
        var heap = metadata + reader.GetHeapMetadataOffset(HeapIndex.Blob);
        var left = (long)reader.GetHeapSize(HeapIndex.Blob);
        var seen = new HashSet<BlobHandle>();
        var strings = new List<(int Start, int End)>();
        var found = new List<(int Start, int End)>();
        foreach (var handle in reader.CustomAttributes)
        {
            try
            {
                var attribute = reader.GetCustomAttribute(handle);
                var offset = MetadataTokens.GetHeapOffset(attribute.Value);
                if (offset < 0 || !seen.Add(attribute.Value))
                {
                    continue; // a value that the reader makes up for Windows metadata, or one read already
                }

                // Only values that lie over each other can together be longer than the heap, and
                // reading them all could take the square of its size.
                var value = reader.GetBlobReader(attribute.Value);
                left -= value.Length;
                if (left < 0)
                {
                    return [];
                }

                var constructor = attribute.Constructor;
                var signature = constructor.Kind == HandleKind.MemberReference
                    ? reader.GetMemberReference((MemberReferenceHandle)constructor).Signature
                    : reader.GetMethodDefinition((MethodDefinitionHandle)constructor).Signature;
                found.Clear();
                ValueStrings(value, reader.GetBlobReader(signature), found);

                // A blob starts with its length, a compressed integer of 1, 2 or 4 bytes.
                var start = heap + offset;
                start += bytes[start] < 0x80 ? 1 : bytes[start] < 0xC0 ? 2 : 4;
                strings.AddRange(found.Select(text => (start + text.Start, start + text.End)));
            }
#pragma warning disable CA1031 // Whatever the reader throws, only this value stays whole.
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }

        strings.Sort();
        for (var index = 1; index < strings.Count; index++)
        {
            if (strings[index].Start < strings[index - 1].End)
            {
                return [];
            }
        }

        return strings;
    }

    // The strings of a value, as offsets in it, read by ECMA-335 II.23.3 with the signature of its
    // constructor. It stops where it no longer knows a size, at an enumeration or at a type code
    // that it does not know, and throws when the value does not hold together.
    private static void ValueStrings(BlobReader value, BlobReader signature, List<(int Start, int End)> strings)
    {
        var header = signature.ReadSignatureHeader();
        var parameters = signature.ReadCompressedInteger();
        if (header.Kind != SignatureKind.Method || header.IsGeneric || signature.ReadByte() != 0x01
            || value.ReadUInt16() != 1)
        {
            throw new BadImageFormatException("not a constructor's signature and an attribute's value");
        }

        for (; parameters > 0; parameters--)
        {
            var code = ParameterType(ref signature);
            var element = code == 0x1D ? ParameterType(ref signature) : (byte)0;
            if (!Argument(ref value, (code, element), strings, 0))
            {
                return;
            }
        }

        // Each named argument is a field (0x53) or a property (0x54): its type, name and value.
        for (int named = value.ReadUInt16(); named > 0; named--)
        {
            if (value.ReadByte() is not (0x53 or 0x54))
            {
                throw new BadImageFormatException("a named argument is no field and no property");
            }

            var type = ValueType(ref value, strings);
            if (type.Code is not ((>= 0x02 and <= 0x0E) or 0x1D or 0x50 or 0x51 or 0x55))
            {
                return;
            }

            SerializedString(ref value, strings);
            if (!Argument(ref value, type, strings, 0))
            {
                return;
            }
        }

        if (value.RemainingBytes != 0)
        {
            throw new BadImageFormatException("the value is longer than its arguments");
        }
    }

    // The next type in a constructor's signature, as the code that a value writes for it: a class
    // is System.Type (0x50), the only one that an attribute takes, an object is 0x51 and a value
    // type is an enumeration (0x55). The token of a class or a value type is passed over.
    private static byte ParameterType(ref BlobReader signature)
    {
        var code = signature.ReadByte();
        if (code is 0x11 or 0x12)
        {
            signature.ReadCompressedInteger();
        }

        return code switch { 0x11 => 0x55, 0x12 => 0x50, 0x1C => 0x51, _ => code };
    }

    // A type that a value writes itself, before a named argument's name and in a box, with the type
    // of the elements of an array and the name of an enumeration.
    private static (byte Code, byte Element) ValueType(ref BlobReader value, List<(int Start, int End)> strings)
    {
        var code = value.ReadByte();
        var element = code == 0x1D ? value.ReadByte() : (byte)0;
        if (code == 0x55 || element == 0x55)
        {
            SerializedString(ref value, strings);
        }

        return (code, element);
    }

    // One argument of the given type; false when its size is not known. The depth of boxes and
    // arrays is bounded, as a compiler writes only a few levels and a crafted value could write
    // millions.
    private static bool Argument(
        ref BlobReader value, (byte Code, byte Element) type, List<(int Start, int End)> strings, int depth)
    {
        switch (type.Code)
        {
            case 0x0E or 0x50: // a string, or a type by its name
                SerializedString(ref value, strings);
                return true;
            case 0x51 when depth < 8: // a box
                var boxed = ValueType(ref value, strings);
                return Argument(ref value, boxed, strings, depth + 1);
            // An array. Of an element that is no such type the signature may hold more than its code.
            case 0x1D when depth < 8 && type.Element is (>= 0x02 and <= 0x0E) or 0x50 or 0x51 or 0x55:
                var count = value.ReadUInt32();
                if (count == uint.MaxValue)
                {
                    return true;
                }

                if (count > value.RemainingBytes)
                {
                    throw new BadImageFormatException("an array has more elements than the value has bytes");
                }

                for (; count > 0; count--)
                {
                    if (!Argument(ref value, (type.Element, 0), strings, depth + 1))
                    {
                        return false;
                    }
                }

                return true;
            default:
                var size = type.Code switch
                {
                    0x02 or 0x04 or 0x05 => 1, // bool, int8, uint8
                    0x03 or 0x06 or 0x07 => 2, // char, int16, uint16
                    0x08 or 0x09 or 0x0C => 4, // int32, uint32, float32
                    0x0A or 0x0B or 0x0D => 8, // int64, uint64, float64
                    _ => 0,
                };
                value.Offset += size;
                return size > 0;
        }
    }

    // A string: the byte 0xFF for none, or its length as a compressed integer and its UTF-8 bytes.
    private static void SerializedString(ref BlobReader value, List<(int Start, int End)> strings)
    {
        if (value.ReadByte() == 0xFF)
        {
            return;
        }

        value.Offset--;
        var length = value.ReadCompressedInteger();
        var start = value.Offset;
        value.Offset += length; // throws past the end of the value
        if (length > 0)
        {
            strings.Add((start, value.Offset));
        }
    }

    // The pieces, those of the blob heap cut where one of the strings, which are in order and
    // apart, starts or ends beside an at sign, a letter or a digit.
    private static List<(int Start, int End, bool Signed, string? Part)> Split(
        byte[] bytes,
        List<(int Start, int End, bool Signed, string? Part)> pieces,
        List<(int Start, int End)> strings)
    {
        bool joins(int index) =>
            index < bytes.Length && (bytes[index] == '@' || char.IsAsciiLetterOrDigit((char)bytes[index]));
        int[] edges =
        [
            .. strings
                .SelectMany(text => new[] { (At: text.Start, Beside: text.Start - 1), (At: text.End, Beside: text.End) })
                .Where(edge => joins(edge.Beside))
                .Select(edge => edge.At),
        ];
        var next = 0;
        var split = new List<(int Start, int End, bool Signed, string? Part)>();
        foreach (var (start, end, signed, part) in pieces)
        {
            var from = start;
            for (; next < edges.Length && edges[next] < end; next++)
            {
                if (part == Blobs && edges[next] > from)
                {
                    split.Add((from, edges[next], signed, part));
                    from = edges[next];
                }
            }

            split.Add((from, end, signed, part));
        }

        return split;
    }

    private static (long Start, long End) Range(long start, long length) => (start, start + length);

    // The file offset of a relative virtual address in a section's raw data, and the end of that data.
    private static (long Start, long SectionEnd) Offset(PEHeaders headers, int address)
    {
        foreach (var section in headers.SectionHeaders)
        {
            if (address >= section.VirtualAddress && address - section.VirtualAddress < section.SizeOfRawData)
            {
                return (section.PointerToRawData + (long)(address - section.VirtualAddress),
                    section.PointerToRawData + (long)section.SizeOfRawData);
            }
        }

        throw new BadImageFormatException("an address lies in no section's data");
    }

    // The ranges in order, those that overlap or touch joined into one.
    private static List<(long Start, long End)> Merge(List<(long Start, long End)> ranges)
    {
        var merged = new List<(long Start, long End)>();
        foreach (var range in ranges.Where(range => range.End > range.Start).OrderBy(range => range.Start))
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return merged;
    }

    // Whether any of the ordered, joined ranges shares a byte with the given one.
    private static bool Overlaps(List<(long Start, long End)> merged, long start, long end)
    {
        var (low, high) = (0, merged.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (merged[middle].End <= start)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low < merged.Count && merged[low].Start < end;
    }

    // The pieces of a file of the given length without the unread ranges, which are ordered and
    // joined; a part that holds text comes before anything. Neighbors that are alike are one piece,
    // so that only a change of part cuts a string.
    private static List<(int Start, int End, bool Signed, string? Part)> Cut(
        int length,
        List<(long Start, long End)> unread,
        List<(long Start, long End, string Name)> texts)
    {
        int[] edges =
        [
            .. unread
                .Concat(texts.Select(part => (part.Start, part.End)))
                .SelectMany(range => new[] { range.Start, range.End })
                .Append(0)
                .Append(length)
                .Select(edge => (int)Math.Clamp(edge, 0, length))
                .Distinct()
                .Order(),
        ];

        // Called with offsets that only grow, so the unread ranges are walked once.
        var next = 0;
        (bool Read, string? Part) at(int offset)
        {
            while (next < unread.Count && unread[next].End <= offset)
            {
                next++;
            }

            return texts.Find(part => offset >= part.Start && offset < part.End) is { Name: { } name }
                ? (true, name)
                : (!(next < unread.Count && unread[next].Start <= offset), null);
        }

        var pieces = new List<(int Start, int End, bool Signed, string? Part)>();
        var from = 0;
        var current = at(0);
        for (var index = 1; index + 1 < edges.Length; index++)
        {
            var part = at(edges[index]);
            if (part == current)
            {
                continue;
            }

            if (current.Read && edges[index] > from)
            {
                pieces.Add((from, edges[index], false, current.Part));
            }

            from = edges[index];
            current = part;
        }

        if (current.Read && length > from)
        {
            pieces.Add((from, length, false, current.Part));
        }

        return pieces;
    }
}

// The machine code of a program file of Windows that is no managed assembly, whose code sections
// hold its metadata too and which ManagedAssembly reads.
internal static class WindowsProgram
{
    // The pieces of the file, as SignatureMap gives them. A section with code and no data is machine code,
    // up to its size in memory, when it lies inside the file, clear of the headers and of every other
    // section. A file whose headers cannot be read has none.
    public static IEnumerable<(int Start, int End, bool Signed, string? Part)> Pieces(byte[] bytes)
    {
        var map = new SignatureMap();
        try
        {
            var headers = new PEHeaders(new MemoryStream(bytes, writable: false));
            if (headers.PEHeader is { CorHeaderTableDirectory: { RelativeVirtualAddress: 0, Size: 0 } } header)
            {
                static (long Start, long End) range(SectionHeader section) =>
                    (section.PointerToRawData, section.PointerToRawData + (long)section.SizeOfRawData);
                const SectionCharacteristics Contents = SectionCharacteristics.ContainsCode
                    | SectionCharacteristics.ContainsInitializedData | SectionCharacteristics.ContainsUninitializedData;
                static bool code(SectionHeader section) =>
                    (section.SectionCharacteristics & Contents) == SectionCharacteristics.ContainsCode;
                (long Start, long End)[] others =
                    [(0, header.SizeOfHeaders), .. headers.SectionHeaders.Where(section => !code(section)).Select(range)];
                foreach (var section in headers.SectionHeaders.Where(code))
                {
                    var start = (long)section.PointerToRawData;
                    var end = start + Math.Min(section.VirtualSize, section.SizeOfRawData);
                    if (start < end && end <= bytes.Length && !others.Any(other => start < other.End && end > other.Start))
                    {
                        map.AddCode(start, end);
                    }
                }
            }
        }
        catch (Exception error) when (error is BadImageFormatException or InvalidDataException)
        {
            map = new SignatureMap();
        }

        return map.Pieces(bytes.Length);
    }
}

// The content rules over one file: its text line by line, its property list trees, or the strings
// in it, each hit kept once per file, rule and hash, where it was first found. A line goes to the
// rules in windows of at most 64 Ki characters that overlap by 256, so that no pattern meets an
// unbounded text, and the characters that one file may send to them are bounded by its size, so
// that no file, however its lines or keys are built, takes more matching than a few times its
// length. A file that would take more, or whose matching takes longer than a pattern's time limit,
// fails as unreadable-content, beside the hits found until then.
internal sealed class ContentScan(string entry, string allowPath, long length)
{
    public const int Window = 64 * 1024;
    public const int Overlap = 256;

    // The line of a key and its value keeps the end of the key, which holds a label, and the start
    // of the value, which holds what a label names.
    private const int PairPart = 256;

    private readonly Dictionary<(string Entry, string Rule, string Sha256), Finding> _hits = [];
    private long _left = Math.Max(1L << 20, 8 * length);
    private bool _unreadable;

    public IEnumerable<Finding> Findings =>
        _unreadable ? [.. _hits.Values, new Finding(entry, Rules.UnreadableContent)] : _hits.Values;

    // A file's text, or the strings in it. A Mach-O file, a binary property list and a PE file are
    // binary, whatever their first bytes look like; any other file is text when it decodes as the
    // repository scan decodes text. A string inside a code signature is reported as the signature's,
    // with the part of it that holds the string, and the hash values in it give no strings. Machine
    // code and the pictures of an asset catalog give only long ones and those that a zero byte ends, since
    // short ones come up in them by chance.
    public void Bytes(byte[] bytes, SignatureMap map, bool markdown) =>
        Guard(() =>
        {
            var binary = MachO.IsMachO(bytes)
                || bytes.AsSpan().StartsWith("bplist"u8)
                || bytes.AsSpan().StartsWith("MZ"u8);
            if (!binary && PersonalData.Decode(bytes) is { } text)
            {
                Text(text, markdown);
                return;
            }

            var signed = $"{entry} (code signature)";
            var pieces = bytes.AsSpan().StartsWith("MZ"u8)
                ? ManagedAssembly.Pieces(bytes) ?? WindowsProgram.Pieces(bytes)
                : map.Pieces(bytes.Length);
            var isCatalog = entry.EndsWith("/Assets.car", StringComparison.Ordinal)
                && bytes.AsSpan().StartsWith("BOMStore"u8);
            foreach (var (start, end, inSignature, part) in pieces)
            {
                var shortest = part == SignatureMap.MachineCode || isCatalog
                    ? Strings.ShortestInCode
                    : Strings.MinimumRun;
                foreach (var (offset, run) in Strings.Of(bytes, start, end, shortest))
                {
                    if (Match(run) is { } hits)
                    {
                        var where = part is null ? $"byte {offset}" : $"byte {offset}, {part}";
                        Record(inSignature ? signed : entry, hits, where);
                    }
                }
            }
        });

    // A property list, or the DER of a signature: each key and each text value as a line, and each
    // key with its text value, or with each text of its array, as one more line, so that a labeled
    // rule sees both. A text or container that the tree shares is read once, and the walk spends a
    // budget of its own, as the reader does. A hit names the key above it, unless a rule fires on
    // that key too, and in a code signature the blob that holds the tree.
    public void Tree(object tree, string shown, string? blob = null) =>
        Guard(() =>
        {
            var budget = new Budget();
            var walked = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var fired = new Dictionary<object, bool>(ReferenceEqualityComparer.Instance);
            void record(List<(string Rule, string Value)>? hits, string where) =>
                Record(shown, hits, blob is null ? where : $"{where}, {blob}");

            bool scan(string text, string where)
            {
                if (!fired.TryGetValue(text, out var hit))
                {
                    var hits = Match(text);
                    record(hits, where);
                    fired[text] = hit = hits is not null;
                }

                return hit;
            }

            void walk(object node, string? under)
            {
                budget.Spend();
                switch (node)
                {
                    case string text:
                        scan(text, under ?? "in a value");
                        break;
                    case List<object> list when walked.Add(list):
                        foreach (var item in list)
                        {
                            walk(item, under);
                        }

                        break;
                    case Dictionary<string, object> dictionary when walked.Add(dictionary):
                        foreach (var (key, value) in dictionary)
                        {
                            budget.Spend();
                            var label = scan(key, under is null ? "in a key" : $"in a key {under}")
                                ? "under a key that is not shown"
                                : $"under the key {Clip(key)}";
                            foreach (var text in Texts(value))
                            {
                                budget.Spend();
                                record(Match(Pair(key, text)), label);
                            }

                            walk(value, label);
                        }

                        break;
                }
            }

            walk(tree, null);
        });

    private static IEnumerable<string> Texts(object value) => value switch
    {
        string text => [text],
        List<object> list => list.OfType<string>(),
        _ => [],
    };

    private static string Pair(string key, string value) =>
        $"{(key.Length > PairPart ? key[^PairPart..] : key)}: {(value.Length > PairPart ? value[..PairPart] : value)}";

    // A key or a heading as a finding shows it: at most 80 characters, and a control character as ?.
    private static string Clip(string text)
    {
        var shown = text.Length > 80 ? $"{text[..80]}..." : text;
        return new([.. shown.Select(letter => char.IsControl(letter) ? '?' : letter)]);
    }

    // The lines of a text, as tools/ScanPersonalData.cs reads them, and in a Markdown file the
    // nearest "## " heading above each, unless a rule fires on that heading.
    private void Text(string text, bool markdown)
    {
        string? heading = null;
        string? below = null;
        var current = 0;
        foreach (var (number, line) in PersonalData.Lines(text))
        {
            if (number != current)
            {
                current = number;
                heading = below ?? heading;
                below = markdown && line.StartsWith("## ", StringComparison.Ordinal) ? line.TrimEnd() : null;
            }

            if (Match(line) is { } hits)
            {
                var where = heading is null
                    ? $"line {number}"
                    : Rules.Content.Any(rule => rule.FiresOn(heading, entry))
                        ? $"line {number}, below a heading that is not shown"
                        : $"line {number}, below \"{Clip(heading)}\"";
                Record(entry, hits, where);
            }
        }
    }

    // The hits of the rules in one line, window by window, or null for none.
    private List<(string Rule, string Value)>? Match(string line)
    {
        List<(string Rule, string Value)>? hits = null;
        for (var start = 0; ; start += Window - Overlap)
        {
            var size = Math.Min(Window, line.Length - start);
            _left -= size;
            if (_left < 0)
            {
                throw new InvalidDataException("the file needs more matching than its size allows");
            }

            var window = size == line.Length ? line : line.Substring(start, size);
            foreach (var rule in Rules.Content)
            {
                foreach (var value in rule.MatchesOn(window, entry))
                {
                    (hits ??= []).Add((rule.Id, value));
                }
            }

            if (start + size >= line.Length)
            {
                return hits;
            }
        }
    }

    private void Record(string shown, List<(string Rule, string Value)>? hits, string where)
    {
        foreach (var (rule, value) in hits ?? [])
        {
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            var hit = new Finding(shown, rule) { Sha256 = sha256, Where = where, AllowPath = allowPath };
            _hits.TryAdd((shown, rule, sha256), hit);
        }
    }

    private void Guard(Action scan)
    {
        try
        {
            scan();
        }
        catch (Exception exception) when (exception is InvalidDataException or RegexMatchTimeoutException)
        {
            _unreadable = true;
        }
    }
}

// The strings in a binary file, as the strings tool finds them: runs of at least 4 printable
// characters in ASCII or UTF-8, and in UTF-16LE, each with its byte offset. In UTF-16LE only the
// code units of Latin-1 count, as the strings tool reads 16-bit characters, so that the two bytes
// between two literals of a managed assembly end a run, and code read as UTF-16 starts none. A run
// longer than a window comes in windows that overlap, each with its own offset.
internal static class Strings
{
    public const int MinimumRun = 4;

    // In machine code, for a run that no zero byte ends. By an estimate, a package whose code is all new
    // holds one run or more of at least 4 characters that has the shape of an address by chance, and one of
    // at least 16 in less than a hundredth of the packages (release-engineering.md section 9.4). The same
    // number serves for an asset catalog.
    public const int ShortestInCode = 16;

    // A window of UTF-8 ends at the start of a character, and the next one starts up to 4 bytes for
    // each character of the overlap before that end.
    private const int Utf8Overlap = ContentScan.Overlap * 4;

    // The strings between the two offsets, as of a file of those bytes alone, with their offsets in
    // the whole file: runs of at least the given number of characters, or of the usual one when a zero
    // byte, in UTF-16 a zero unit, stands behind them, as behind a string of C.
    public static IEnumerable<(long Offset, string Text)> Of(byte[] bytes, int from, int to, int shortest) =>
        Utf8(bytes, from, to, shortest)
            .Concat(Utf16(bytes, from, to, shortest))
            .Concat(Utf16(bytes, from + 1, to, shortest));

    private static bool Counts(int characters, int shortest, bool endsInZero) =>
        characters >= (endsInZero ? MinimumRun : shortest);

    private static IEnumerable<(long Offset, string Text)> Utf8(byte[] bytes, int first, int last, int shortest)
    {
        var start = first;
        var characters = 0;
        for (var index = first; index <= last;)
        {
            var size = index < last ? Printable(bytes, index, last) : 0;
            if (size != 0)
            {
                start = characters == 0 ? index : start;
                characters++;
                index += size;
                continue;
            }

            if (Counts(characters, shortest, index < bytes.Length && bytes[index] == 0))
            {
                foreach (var window in Utf8Windows(bytes, start, index))
                {
                    yield return window;
                }
            }

            characters = 0;
            index++;
        }
    }

    private static IEnumerable<(long Offset, string Text)> Utf8Windows(byte[] bytes, int start, int end)
    {
        for (var from = start; ;)
        {
            var to = Math.Min(end, from + ContentScan.Window);
            while (to < end && IsContinuation(bytes[to]))
            {
                to--;
            }

            yield return (from, Encoding.UTF8.GetString(bytes, from, to - from));
            if (to >= end)
            {
                yield break;
            }

            from = to - Utf8Overlap;
            while (IsContinuation(bytes[from]))
            {
                from--;
            }
        }
    }

    private static IEnumerable<(long Offset, string Text)> Utf16(byte[] bytes, int alignment, int last, int shortest)
    {
        var start = alignment;
        var characters = 0;
        for (var index = alignment; ; index += 2)
        {
            if (index + 1 < last
                && bytes[index + 1] == 0
                && bytes[index] is 0x09 or (>= 0x20 and < 0x7F) or >= 0xA0)
            {
                start = characters == 0 ? index : start;
                characters++;
                continue;
            }

            var counts = Counts(
                characters, shortest, index + 1 < bytes.Length && bytes[index] == 0 && bytes[index + 1] == 0);
            for (var first = 0; counts; first += ContentScan.Window - ContentScan.Overlap)
            {
                var count = Math.Min(ContentScan.Window, characters - first);
                yield return (start + (2L * first), Encoding.Unicode.GetString(bytes, start + (2 * first), 2 * count));
                if (first + count >= characters)
                {
                    break;
                }
            }

            characters = 0;
            if (index + 1 >= last)
            {
                yield break;
            }
        }
    }

    // The length in bytes of the printable character at the index, or 0: a tab, printable ASCII, or a
    // valid UTF-8 sequence of a character that is neither a control or format character, nor a
    // separator of lines or paragraphs, nor a private or unassigned one.
    private static int Printable(byte[] bytes, int index, int last)
    {
        if (bytes[index] is 0x09 or (>= 0x20 and < 0x7F))
        {
            return 1;
        }

        var sequence = bytes.AsSpan(index, Math.Min(4, last - index));
        return bytes[index] is >= 0xC2 and <= 0xF4
            && Rune.DecodeFromUtf8(sequence, out var rune, out var size) == OperationStatus.Done
            && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse
                or UnicodeCategory.OtherNotAssigned)
                ? size
                : 0;
    }

    private static bool IsContinuation(byte value) => (value & 0xC0) == 0x80;
}

// The files that C-0009 section 4 keeps out of the bundle and the release (C-0003 sections 5 and 8),
// by name and without regard to case: Valve's client, Microsoft's runtimes and their installers,
// Wine Mono and Wine Gecko, any .msi file, and Apple's Metal Shader Converter, which is Under
// review. A PE file named like one of Microsoft's runtimes passes when it carries Wine's builtin
// marker, the text "Wine builtin DLL" right after the 64-byte DOS header, which winebuild --builtin
// writes into Wine's own modules of those names.
// eng/bundle-layout.json holds the same names as globs in its "excluded" list, which
// tools/CheckBundle.cs checks on the built app; keep the two lists the same.
internal static class Exclusions
{
    private static readonly string[] s_valve =
    [
        "steamclient", "steam_api", "libsteam_api", "tier0_s", "vstdlib_s", "gameoverlayrenderer", "gameoverlayui",
        "steamservice", "steamerrorreporter", "steamwebhelper", "crashhandler",
    ];

    private static readonly string[] s_valveNames = ["steam.exe", "steamui.dll"];

    private static readonly string[] s_installers = ["vc_redist", "vcredist", "dxsetup", "dxwebsetup"];

    // A * stands for any text.
    private static readonly string[] s_runtimes =
    [
        "vcruntime*.dll", "msvcp*.dll", "msvcr*.dll", "ucrtbase*.dll", "concrt*.dll", "vccorlib*.dll", "mfc*.dll",
        "vcomp*.dll", "api-ms-win-*.dll", "d3dx9_*.dll", "d3dx10*.dll", "d3dx11*.dll", "d3dcompiler_*.dll",
        "d3dcsx*.dll", "xinput*.dll", "xaudio2_*.dll", "x3daudio*.dll", "xapofx*.dll", "dxcompiler.dll", "dxil.dll",
    ];

    private static readonly string[] s_wine = ["wine-mono", "wine_mono", "wine-gecko", "wine_gecko"];

    private static readonly string[] s_wineShare = ["mono", "gecko"];

    private static readonly string[] s_metal = ["libmetalirconverter", "metalirconverter"];

    // Why an entry is excluded, or null when it is not.
    public static string? Reason(string entry, byte[] bytes)
    {
        var parts = entry.Split('/');
        var name = parts[^1];
        if (StartsWithAny(name, s_valve) || s_valveNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return "a part of Valve's client";
        }

        if (StartsWithAny(name, s_installers))
        {
            return "an installer of Microsoft's runtimes";
        }

        if (s_runtimes.Any(pattern => IsLike(name, pattern))
            && bytes.AsSpan().StartsWith("MZ"u8)
            && !IsWineBuiltin(bytes))
        {
            return "one of Microsoft's runtimes, without Wine's builtin marker";
        }

        if (parts.Any(part => StartsWithAny(part, s_wine)))
        {
            return "Wine Mono or Wine Gecko";
        }

        // Wine Mono as installed in a Windows prefix, which has no wine-mono name: C-0003 section 8
        // downloads it on the device when first needed. Wine's own share/wine/mono and gecko folders too.
        if (parts.Select((part, index) => (part, index)).Any(item => item.index > 0
                && ((item.part.Equals("mono", StringComparison.OrdinalIgnoreCase)
                        && parts[item.index - 1].Equals("windows", StringComparison.OrdinalIgnoreCase))
                    || (s_wineShare.Contains(item.part, StringComparer.OrdinalIgnoreCase)
                        && item.index > 1
                        && parts[item.index - 1].Equals("wine", StringComparison.OrdinalIgnoreCase)
                        && parts[item.index - 2].Equals("share", StringComparison.OrdinalIgnoreCase)))))
        {
            return "Wine Mono or Wine Gecko";
        }

        if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            return "an installer package";
        }

        return StartsWithAny(name, s_metal)
            ? "Apple's Metal Shader Converter, which C-0003 section 5 keeps Under review"
            : null;
    }

    private static bool StartsWithAny(string name, string[] prefixes) =>
        prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static bool IsLike(string name, string pattern)
    {
        var star = pattern.IndexOf('*', StringComparison.Ordinal);
        return star < 0
            ? name.Equals(pattern, StringComparison.OrdinalIgnoreCase)
            : name.Length >= pattern.Length - 1
                && name.StartsWith(pattern[..star], StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(pattern[(star + 1)..], StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWineBuiltin(byte[] bytes) =>
        bytes.Length >= 0x50 && bytes.AsSpan(0x40, 16).SequenceEqual("Wine builtin DLL"u8);
}

// The build paths that no file may hold, in UTF-8 or in UTF-16LE, such as the job's checkout
// folder: a path of our own build is fixed in the build, so no allow-list entry can excuse it. The
// finding shows the path, which is the job's own folder, and where it first is, but nothing else.
internal sealed class BuildPaths(IReadOnlyList<string> paths)
{
    private readonly (string Path, byte[] Utf8, byte[] Utf16)[] _paths =
        [.. paths.Select(path => (path, Encoding.UTF8.GetBytes(path), Encoding.Unicode.GetBytes(path)))];

    public IEnumerable<Finding> Find(string entry, byte[] bytes)
    {
        foreach (var (path, utf8, utf16) in _paths)
        {
            var at = IndexOf(bytes, utf8);
            var encoding = "UTF-8";
            if (at < 0)
            {
                at = IndexOf(bytes, utf16);
                encoding = "UTF-16LE";
            }

            if (at >= 0)
            {
                yield return new Finding(entry, Rules.BuildPath)
                {
                    Detail = $"holds the build path {path} in {encoding}, at byte {at}",
                };
            }
        }
    }

    private static int IndexOf(byte[] bytes, byte[] text) => bytes.AsSpan().IndexOf(text);
}

// Compares the entitlements of a Mach-O file with the declared ones: the same keys with the same
// values. A difference names keys and Boolean values only, as the entitlements that the scan lists
// do: a key names an entitlement, but any other value could name an account. A key that a content
// rule fires on is not shown either.
internal static class Entitlements
{
    public const string ExtendedVirtualAddressing = "com.apple.developer.kernel.extended-virtual-addressing";

    public static Dictionary<string, object> None { get; } = new(StringComparer.Ordinal);

    // What differs between the declared entitlements and each XML and each DER form of them that a
    // file carries, or null when every form holds exactly the declared ones. A file that must carry
    // entitlements needs both forms; one that must carry none may lack either.
    public static string? Differences(
        Dictionary<string, object> declared, IReadOnlyList<object> xml, IReadOnlyList<object> der)
    {
        var parts = new List<string>();
        Compare("XML", declared, xml, parts);
        Compare("DER", declared, der, parts);
        return parts.Count == 0 ? null : string.Join("; ", parts.Distinct());
    }

    private static void Compare(
        string form, Dictionary<string, object> declared, IReadOnlyList<object> trees, List<string> parts)
    {
        IReadOnlyList<object> carried = trees.Count == 0 ? [None] : trees;
        foreach (var tree in carried)
        {
            if (tree is not Dictionary<string, object> actual)
            {
                parts.Add($"the {form} entitlements are not a dictionary");
                continue;
            }

            var extra = actual.Keys.Where(key => !declared.ContainsKey(key)).ToList();
            if (extra.Count != 0)
            {
                parts.Add($"the {form} entitlements hold {Keys(extra)} too");
            }

            var missing = declared.Keys.Where(key => !actual.ContainsKey(key)).ToList();
            if (missing.Count != 0)
            {
                parts.Add($"the {form} entitlements lack {Keys(missing)}");
            }

            foreach (var key in declared.Keys.Where(actual.ContainsKey).Order(StringComparer.Ordinal))
            {
                if (!Same(actual[key], declared[key]))
                {
                    parts.Add(actual[key] is bool value && declared[key] is bool wanted
                        ? $"the {form} entitlements set {Key(key)} to {Text(value)}, not {Text(wanted)}"
                        : $"the {form} entitlements give {Key(key)} another value than the declared one");
                }
            }
        }
    }

    private static bool Same(object actual, object declared) => (actual, declared) switch
    {
        (bool left, bool right) => left == right,
        (string left, string right) => left == right,
        (List<object> left, List<object> right) =>
            left.Count == right.Count && left.Zip(right).All(pair => Same(pair.First, pair.Second)),
        (Dictionary<string, object> left, Dictionary<string, object> right) =>
            left.Count == right.Count
                && left.All(pair => right.TryGetValue(pair.Key, out var value) && Same(pair.Value, value)),
        _ => false,
    };

    private static string Keys(IEnumerable<string> keys) =>
        string.Join(", ", keys.Order(StringComparer.Ordinal).Select(Key));

    public static string Key(string key) =>
        Rules.Content.Any(rule => rule.FiresOn(key, string.Empty)) ? "a key that is not shown" : key;

    private static string Text(bool value) => value ? "true" : "false";
}

internal sealed record AllowEntry(string File, string Rule, string Sha256, string Reason);

// eng/release/scan-allowlist.json: each entry excuses one content hit, by the file that holds it,
// its rule and the SHA-256 of the matched text, and says why. Nothing is allowed by pattern alone,
// and nothing of a structural rule. The list is refused for an unknown key, a missing or empty
// field, a file by a path that no scan looks up, a hash that is not 64 lowercase hex digits, a rule
// that is not a content rule, and an entry given twice.
internal sealed class AllowList
{
    public static readonly AllowList Empty = new([], null);

    private static readonly string[] s_top = ["format", "entries"];
    private static readonly string[] s_fields = ["file", "rule", "sha256", "reason"];

    private readonly Dictionary<(string File, string Rule, string Sha256), AllowEntry> _entries;

    private AllowList(IEnumerable<AllowEntry> entries, string? path)
    {
        _entries = entries.ToDictionary(entry => (entry.File, entry.Rule, entry.Sha256));
        Path = path;
    }

    public string? Path { get; }

    public static AllowList Parse(string json, string path)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{path} is not valid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw Refused(path, "the list must be an object with \"format\" and \"entries\"");
            }

            var top = Properties(document.RootElement, path, "the list", s_top);
            if (top["format"] is not { ValueKind: JsonValueKind.Number } format
                || !format.TryGetInt32(out var version)
                || version != 1)
            {
                throw Refused(path, "\"format\" must be 1");
            }

            if (top["entries"].ValueKind != JsonValueKind.Array)
            {
                throw Refused(path, "\"entries\" must be an array");
            }

            var entries = new List<AllowEntry>();
            var number = 0;
            foreach (var element in top["entries"].EnumerateArray())
            {
                var what = $"entry {++number}";
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw Refused(path, $"{what} is not an object");
                }

                var fields = Properties(element, path, what, s_fields);
                string text(string field) =>
                    fields[field] is { ValueKind: JsonValueKind.String } value
                        && value.GetString() is { } content
                        && content.Trim().Length != 0
                        ? content
                        : throw Refused(path, $"{what} needs a non-empty text as \"{field}\"");
                var entry = new AllowEntry(text("file"), text("rule"), text("sha256"), text("reason"));
                if (Scanner.AllowPath(entry.File) is var looked && looked != entry.File)
                {
                    throw Refused(path, $"{what} names \"{entry.File}\", which the scan looks up as \"{looked}\"");
                }

                if (!Rules.ContentIds.Contains(entry.Rule))
                {
                    throw Refused(path, $"{what} names \"{entry.Rule}\", which is not a content rule");
                }

                if (entry.Sha256.Length != 64
                    || !entry.Sha256.All(digit => digit is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
                {
                    throw Refused(path, $"{what} needs 64 lowercase hex digits as \"sha256\"");
                }

                if (entries.Any(other => other with { Reason = entry.Reason } == entry))
                {
                    throw Refused(path, $"{what} is given twice");
                }

                entries.Add(entry);
            }

            return new AllowList(entries, path);
        }
    }

    // Splits the findings into those that no entry excuses and the number that one excuses, and
    // adds each entry that excused one to the used ones. Only a content hit, which has a hash, can
    // be excused, and only in its own file.
    public (List<Finding> Kept, int Excused) Apply(IEnumerable<Finding> findings, HashSet<AllowEntry> used)
    {
        var kept = new List<Finding>();
        var excused = 0;
        foreach (var finding in findings)
        {
            if (finding is { Sha256: { } sha256, AllowPath: { } file }
                && _entries.TryGetValue((file, finding.Rule, sha256), out var entry))
            {
                used.Add(entry);
                excused++;
            }
            else
            {
                kept.Add(finding);
            }
        }

        return (kept, excused);
    }

    // The entries that excused nothing although their file was scanned. An entry whose file was not
    // scanned at all, such as one for the notes in the ios job, is not judged.
    public List<AllowEntry> Stale(HashSet<AllowEntry> used, IReadOnlySet<string> scanned) =>
        [.. _entries.Values.Where(entry => scanned.Contains(entry.File) && !used.Contains(entry))];

    // The properties of an object, which must be exactly the given ones, each given once.
    private static Dictionary<string, JsonElement> Properties(
        JsonElement element, string path, string what, string[] names)
    {
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Refused(path, $"{what} has the unknown key \"{property.Name}\"");
            }

            if (!properties.TryAdd(property.Name, property.Value))
            {
                throw Refused(path, $"{what} gives \"{property.Name}\" twice");
            }
        }

        return names.FirstOrDefault(name => !properties.ContainsKey(name)) is { } missing
            ? throw Refused(path, $"{what} has no \"{missing}\"")
            : properties;
    }

    private static InvalidDataException Refused(string path, string reason) => new($"{path}: {reason}.");
}

// How a finding is printed: never with its value, and without any name in its path that a content
// rule fires on, and what lies below that name, as tools/ScanPersonalData.cs leaves such names out.
internal static class Output
{
    public const string NameNotShown = "<name not shown>";

    public static string Line(string? package, Finding finding)
    {
        var tail = finding switch
        {
            { Sha256: { } sha256 } => $": sha256 {sha256}, {finding.Where}",
            { Detail: { } detail } => $": {detail}",
            _ => string.Empty,
        };
        var line = $"{Shown(finding.Entry)}: {finding.Rule}{tail}";
        return package is null ? line : $"{package}: {line}";
    }

    // A GitHub Actions annotation, its data escaped as GitHub asks: %, CR and LF as %25, %0D and %0A.
    public static string Annotation(string line) =>
        "::error title=Package scan::" + line.Replace("%", "%25", StringComparison.Ordinal)
            .Replace("\r", "%0D", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal);

    public static string Shown(string entry)
    {
        var parts = entry.Split('/');
        for (var index = 0; index < parts.Length; index++)
        {
            if (Rules.Content.Any(rule => rule.FiresOn(parts[index], entry)))
            {
                return string.Concat(parts[..index].Select(part => $"{part}/")) + NameNotShown;
            }
        }

        return entry;
    }
}

// The command line: the options, the allow-list and the declared entitlements, then the scan. A
// wrong argument, and an allow-list or entitlements file that cannot be read, end the run with 2
// before anything is scanned.
internal static class Cli
{
    private const string Usage =
        "usage: dotnet run tools/ScanPackage.cs -- [--allow-list <file> [--strict-allow-list]] "
            + "[--entitlements <plist> [--extended-virtual-addressing]] [--build-path <text>]... [--text <file>]... "
            + "<package.ipa>... | --self-test";

    public static int Run(IReadOnlyList<string> args, Func<string, Stream> open, TextWriter output, TextWriter error)
    {
        string? allowList = null;
        string? entitlements = null;
        var strict = false;
        var extended = false;
        var buildPaths = new List<string>();
        var texts = new List<string>();
        var packages = new List<string>();
        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            var value = string.Empty;
            if (argument is "--allow-list" or "--entitlements" or "--build-path" or "--text")
            {
                if (index + 1 >= args.Count
                    || args[index + 1].StartsWith("--", StringComparison.Ordinal)
                    || args[index + 1].Trim().Length == 0)
                {
                    return Refuse(error);
                }

                value = args[++index];
            }

            switch (argument)
            {
                case "--allow-list" when allowList is null:
                    allowList = value;
                    break;
                case "--entitlements" when entitlements is null:
                    entitlements = value;
                    break;
                case "--build-path":
                    buildPaths.Add(value);
                    break;
                case "--text":
                    texts.Add(value);
                    break;
                case "--strict-allow-list" when !strict:
                    strict = true;
                    break;
                case "--extended-virtual-addressing" when !extended:
                    extended = true;
                    break;
                case var other when other.StartsWith("--", StringComparison.Ordinal):
                    return Refuse(error);
                default:
                    packages.Add(argument);
                    break;
            }
        }

        if ((packages.Count == 0 && texts.Count == 0)
            || (strict && allowList is null)
            || (extended && entitlements is null))
        {
            return Refuse(error);
        }

        var list = AllowList.Empty;
        Dictionary<string, object>? declared = null;
        try
        {
            if (allowList is not null)
            {
                list = AllowList.Parse(Encoding.UTF8.GetString(ReadAll(open, allowList)), allowList);
            }

            if (entitlements is not null)
            {
                declared = Declared(entitlements, ReadAll(open, entitlements));
                if (extended)
                {
                    declared[Entitlements.ExtendedVirtualAddressing] = true;
                }
            }
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"error: {exception.Message}");
            return 2;
        }

        var settings = new Settings
        {
            Packages = packages,
            Texts = texts,
            AllowList = list,
            Strict = strict,
            Options = new ScanOptions { Entitlements = declared, BuildPaths = buildPaths },
        };
        return Scanner.ScanAll(settings, open, output, error);
    }

    private static int Refuse(TextWriter error)
    {
        error.WriteLine(Usage);
        return 2;
    }

    private static byte[] ReadAll(Func<string, Stream> open, string path)
    {
        using var stream = open(path);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The entitlements that Entitlements.plist declares: a dictionary at the top of a property list.
    private static Dictionary<string, object> Declared(string path, byte[] bytes)
    {
        try
        {
            return Plist.Parse(bytes, new Budget()) is Dictionary<string, object> declared
                ? declared
                : throw new InvalidDataException("it holds no dictionary at its top");
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException($"{path} cannot be read as entitlements: {exception.Message}", exception);
        }
    }
}

// What the scan reads of a Mach-O file. Of its code signatures: every entitlements blob in XML,
// every blob in DER (the entitlements and the launch constraints) and which of them are the DER
// entitlements, the flags of every code directory, whether a code directory or a CMS blob names a
// team, where the parts of each signature lie, and the number of slices without a code directory. Of its
// load commands: whether a symbol table holds a STABS entry other than strip's marker and whether a
// segment is __DWARF. Each super blob is read once, and the blobs copied from a file may hold no
// more bytes together than the file, which a real signature, whose blobs do not overlap, never
// reaches.
internal sealed class Signature(long fileLength)
{
    private long _copied;

    public List<byte[]> Entitlements { get; } = [];

    public List<byte[]> Der { get; } = [];

    public List<byte[]> DerEntitlements { get; } = [];

    public HashSet<long> SuperBlobs { get; } = [];

    public List<uint> CodeDirectoryFlags { get; } = [];

    public SignatureMap Map { get; } = new();

    public bool NamesTeam { get; set; }

    public int UnsignedSlices { get; set; }

    public bool Stabs { get; set; }

    public bool Dwarf { get; set; }

    public byte[] Copy(ReadOnlySpan<byte> content)
    {
        _copied += content.Length;
        return _copied <= fileLength ? content.ToArray() : throw new InvalidDataException("the blobs of the code signature hold more bytes than the file");
    }
}

// The code signatures of a Mach-O file, as Apple's open-source mach-o/loader.h, mach-o/fat.h and
// the code signing blobs of cs_blobs.h describe them. Each LC_CODE_SIGNATURE of a 64-bit slice,
// thin or in a fat file, points at a super blob, whose index names the code directories (slots 0
// and 0x1000 to 0x1004), the entitlements in XML (slot 5) and in DER (slot 7), the launch
// constraints in DER (slots 8 to 11) and the CMS blob (slot 0x10000). A code directory of version
// 0x20200 or later holds the offset of a team identifier at byte 48, which an ad-hoc signature
// leaves at zero, and only a signature by an identity fills the CMS blob, with a certificate that
// names the team. The requirements (slot 2), slots 0x10001 and 0x10002 and any other, and the code
// directory's identifier and hashes are not read as structures; of a code directory only its flags
// (byte 12), among them CS_ADHOC (0x2) and CS_LINKER_SIGNED (0x20000). For the strings that the
// content rules read, every blob of the index is located: a code directory's identifier, whose
// offset is at byte 20, its team identifier and its hash slots, nSpecialSlots (byte 24) hashes of
// hashSize (byte 36) bytes before hashOffset (byte 16) and nCodeSlots (byte 28) after it, and the
// content of the CMS blob. The hash slots and that content are left out of the strings
// (SignatureMap), but only of a blob and a code directory that hold together (ReadSuperBlob,
// LocateCodeDirectory). Each slice needs a code directory to be signed. LC_SYMTAB gives the offset and
// the number of the symbol table's entries of 16 bytes
// (nlist_64), and the offset and the size of its strings; an entry's type byte has a bit of N_STAB
// (0xE0) set for a debugging entry, of which strip's marker alone passes (IsStripMarker). An
// LC_SEGMENT_64 names its segment in the 16 bytes after its size. A 32-bit or big-endian Mach-O
// file and a fat file with 64-bit offsets are not parsed, and so are unreadable, as are more slices
// or blobs than a real file holds and a symbol table, or the name of a marker, outside the file.
// LC_FUNCTION_STARTS (0x26) is a 16-byte linkedit_data_command, the offset and the size of a table
// of ULEB128 gaps between function starts; the strings leave it out when it is not empty, ends inside
// its slice (in a fat file, where the fat header's size for the slice says) and inside the file, and
// lies inside a __LINKEDIT segment of the slice (fileoff and filesize, at bytes 40 and 48 of the
// segment command, which must fit the file), clear of the code signature, the symbol table and its
// strings, the dyld info, the tables of the dynamic symbol table, and the data of the other
// linkedit_data_commands (LC_SEGMENT_SPLIT_INFO, LC_DATA_IN_CODE, LC_DYLIB_CODE_SIGN_DRS,
// LC_LINKER_OPTIMIZATION_HINT, LC_ATOM_INFO and any other command with the high bit set and 16 bytes
// long, such as LC_DYLD_EXPORTS_TRIE and LC_DYLD_CHAINED_FIXUPS), and the command is 16 bytes long
// (ReadThin, AddOtherLinkEditRanges).
// The 72 bytes of an LC_SEGMENT_64 are followed by its sections, 80 bytes each, whose number is at byte
// 64: a section's size is at byte 40, its file offset at byte 48 and its flags at byte 64. The low byte of
// the flags is the section's type, and the high bit says that it holds instructions alone (AddSections).
// Mach-O headers are little-endian on arm64; fat headers and signature blobs are big-endian.
// Offsets are long, so that no sum of the file's numbers overflows.
internal static class MachO
{
    public const uint AdHocFlag = 0x2;
    public const uint LinkerSignedFlag = 0x20000;

    private const uint Magic64 = 0xFEEDFACF;

    // The other Mach-O headers, as a little-endian read sees them: 32-bit, and 32-bit or 64-bit in
    // big-endian order.
    private const uint Magic32 = 0xFEEDFACE;
    private const uint Cigam32 = 0xCEFAEDFE;
    private const uint Cigam64 = 0xCFFAEDFE;
    private const uint FatMagic = 0xCAFEBABE;
    private const uint FatMagic64 = 0xCAFEBABF;
    private const uint MaxSlices = 16;
    private const uint MaxBlobs = 64;
    private const uint CodeSignatureCommand = 0x1D;
    private const uint FunctionStartsCommand = 0x26;
    private const uint LinkEditDataCommandSize = 16;
    private const uint SymbolTableCommand = 0x2;
    private const uint Segment64Command = 0x19;
    private const uint SymbolTableCommandSize = 24;
    private const uint Segment64CommandSize = 72;
    private const int SectionSize = 80;
    private const uint SectionTypeMask = 0xFF;
    private const uint OnlyInstructions = 0x80000000;
    private const int SymbolSize = 16;
    private const int SymbolTypeField = 4;
    private const int SymbolSectionField = 5;
    private const int SymbolDescriptionField = 6;
    private const int SymbolValueField = 8;
    private const byte StabMask = 0xE0;
    private const byte OptionStab = 0x3C;
    private const ulong StripMarkerValue = 0x05614542;
    private const int CodeDirectoryFlagsField = 12;
    private const uint SuperBlobMagic = 0xFADE0CC0;
    private const uint CodeDirectoryMagic = 0xFADE0C02;
    private const uint EntitlementsMagic = 0xFADE7171;
    private const uint DerEntitlementsMagic = 0xFADE7172;
    private const uint LaunchConstraintMagic = 0xFADE8181;
    private const uint CmsMagic = 0xFADE0B01;
    private const uint CodeDirectorySlot = 0;
    private const uint RequirementsSlot = 2;
    private const uint EntitlementsSlot = 5;
    private const uint DerEntitlementsSlot = 7;
    private const uint FirstLaunchConstraintSlot = 8;
    private const uint LastLaunchConstraintSlot = 11;
    private const uint AlternateCodeDirectorySlot = 0x1000;
    private const uint AlternateCodeDirectories = 5;
    private const uint CmsSlot = 0x10000;
    private const uint TeamOffsetVersion = 0x20200;
    private const int TeamOffsetField = 48;
    private const int CodeDirectoryVersionField = 8;
    private const int HashOffsetField = 16;
    private const int IdentifierOffsetField = 20;
    private const int SpecialSlotsField = 24;
    private const int CodeSlotsField = 28;
    private const int HashSizeField = 36;
    private const int CodeDirectoryHeader = 44;
    private const uint BlobHeader = 8;

    public static bool IsMachO(byte[] bytes) =>
        bytes.Length >= 32
        && (BinaryPrimitives.ReadUInt32LittleEndian(bytes) is Magic64 or Magic32 or Cigam32 or Cigam64
            || BinaryPrimitives.ReadUInt32BigEndian(bytes) is FatMagic or FatMagic64);

    // Reads the code signatures and the symbols of every slice into the signature, which keeps what
    // it read before a part that it cannot read.
    public static void ReadSignatures(byte[] bytes, Signature signature)
    {
        var magic = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        if (magic == FatMagic64)
        {
            throw new InvalidDataException("a fat file with 64-bit offsets, which this reader does not parse");
        }

        if (magic != FatMagic)
        {
            ReadThin(bytes, 0, bytes.Length, signature);
            return;
        }

        var count = BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, 4, 4));
        if (count > MaxSlices)
        {
            throw new InvalidDataException("the fat file has more slices than this reader reads");
        }

        // What a slice says of its own bytes is checked against that slice alone, so no other may share them.
        var slices = new List<(long Start, long End)>();
        for (var index = 0; index < count; index++)
        {
            var slice = BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, 8 + (index * 20) + 8, 4));
            var end = slice + (long)BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, 8 + (index * 20) + 12, 4));
            if (slices.Any(other => slice < other.End && end > other.Start))
            {
                throw new InvalidDataException("two slices of the fat file overlap");
            }

            slices.Add((slice, end));
        }

        foreach (var (start, end) in slices)
        {
            ReadThin(bytes, start, end, signature);
        }
    }

    // One slice, which lies from start up to sliceEnd, a limit that may lie beyond the file.
    private static void ReadThin(byte[] bytes, long start, long sliceEnd, Signature signature)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, start, 4)) != Magic64)
        {
            throw new InvalidDataException("not a 64-bit little-endian Mach-O file");
        }

        // Every LC_CODE_SIGNATURE is read, although a valid file holds one, and the super blob of
        // each once, even when several commands name it.
        var codeDirectories = signature.CodeDirectoryFlags.Count;
        var commands = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, start + 16, 4));
        var offset = start + 32;

        // What the claim about the table of function starts is checked against, each as a range of
        // file offsets: the table, __LINKEDIT, the code signature, the symbol table and its strings.
        // Then the sections with instructions alone, and the others.
        var starts = new List<(long Start, long End)>();
        var linkEdits = new List<(long Start, long End)>();
        var occupied = new List<(long Start, long End)>();
        var code = new List<(long Start, long End)>();
        var data = new List<(long Start, long End)>();
        for (var index = 0L; index < commands; index++)
        {
            var command = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset, 4));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 4, 4));
            if (size < 8
                || (command == SymbolTableCommand && size < SymbolTableCommandSize)
                || (command == Segment64Command && size < Segment64CommandSize))
            {
                throw new InvalidDataException("a load command is too short");
            }

            if (command == CodeSignatureCommand)
            {
                var superBlob = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 8, 4));
                var end = superBlob + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 12, 4));
                signature.Map.AddSignature(superBlob, Math.Min(end, bytes.Length));
                occupied.Add((superBlob, end));
                if (signature.SuperBlobs.Add(superBlob))
                {
                    ReadSuperBlob(bytes, superBlob, Math.Min(end, bytes.Length), signature);
                }
            }
            else if (command == SymbolTableCommand)
            {
                var symbols = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 8, 4));
                var count = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 12, 4));
                var table = Slice(bytes, symbols, count * (long)SymbolSize);
                var strings = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 16, 4));
                occupied.Add((symbols, symbols + (count * (long)SymbolSize)));
                var stringsSize = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 20, 4));
                occupied.Add((strings, strings + stringsSize));
                for (var entry = 0; entry < table.Length && !signature.Stabs; entry += SymbolSize)
                {
                    signature.Stabs = (table[entry + SymbolTypeField] & StabMask) != 0
                        && !(entry == 0 && IsStripMarker(bytes, start, offset, table[..SymbolSize]));
                }
            }
            else if (command == Segment64Command)
            {
                var name = Slice(bytes, offset + 8, 16);
                signature.Dwarf |= name.SequenceEqual("__DWARF\0\0\0\0\0\0\0\0\0"u8);
                if (name.SequenceEqual("__LINKEDIT\0\0\0\0\0\0"u8))
                {
                    // Unsigned, so that no value wraps into a range that holds every table: a segment
                    // whose offset and size do not fit the file claims nothing.
                    var fileOffset = BinaryPrimitives.ReadUInt64LittleEndian(Slice(bytes, offset + 40, 8));
                    var fileSize = BinaryPrimitives.ReadUInt64LittleEndian(Slice(bytes, offset + 48, 8));
                    if (fileOffset <= (ulong)bytes.Length && fileSize <= (ulong)bytes.Length)
                    {
                        var from = start + (long)fileOffset;
                        linkEdits.Add((from, from + (long)fileSize));
                    }
                }

                AddSections(bytes, start, offset, size, code, data);
            }
            else if (command == FunctionStartsCommand && size == LinkEditDataCommandSize)
            {
                var from = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 8, 4));
                starts.Add((from, from + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, offset + 12, 4))));
            }
            else if (command != FunctionStartsCommand)
            {
                AddOtherLinkEditRanges(bytes, start, offset, command, size, occupied);
            }

            offset += size;
        }

        // A table of function starts is left out of the strings only when the claim holds together: it
        // is not empty, ends inside the slice, which ends where sliceEnd says (for a slice of a fat file,
        // where the fat header's size says) and inside the file, lies inside a __LINKEDIT segment of the
        // slice, and is clear of the code signature, the symbol table and its strings, the dyld info, the
        // tables of the dynamic symbol table and the data of the other linkedit commands
        // (AddOtherLinkEditRanges), so that the names of symbols, which are text, are always read. Its
        // offset is added to the start of the slice, so it never starts before it.
        foreach (var (from, to) in starts)
        {
            if (to > from
                && to <= Math.Min(sliceEnd, bytes.Length)
                && linkEdits.Exists(own => from >= own.Start && to <= own.End)
                && !occupied.Exists(other => from < other.End && to > other.Start))
            {
                signature.Map.AddTable(from, to);
            }
        }

        // Machine code is taken at the file's word in the same way: a section with instructions alone
        // ends inside the slice and the file, and is clear of the header and the load commands, of every
        // section of another kind, of __LINKEDIT and of every table that a load command places, so that
        // only instructions are read as such.
        data.Add((start, offset));
        foreach (var (from, to) in code)
        {
            if (to <= Math.Min(sliceEnd, bytes.Length)
                && !data.Concat(linkEdits).Concat(occupied).Concat(starts).Any(other => from < other.End && to > other.Start))
            {
                signature.Map.AddCode(from, to);
            }
        }

        if (signature.CodeDirectoryFlags.Count == codeDirectories)
        {
            signature.UnsignedSlices++;
        }
    }

    // The sections of an LC_SEGMENT_64 that hold bytes of the file, each as a range of file offsets: a
    // regular section or one of symbol stubs that is marked as instructions alone and lies inside its
    // segment is code, and every other is data. A section that is filled with zeros (types 0x1, 0xC and
    // 0x12) has no bytes in the file.
    private static void AddSections(
        byte[] bytes, long start, long command, uint size, List<(long Start, long End)> code, List<(long Start, long End)> data)
    {
        var count = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + 64, 4));
        if (size < Segment64CommandSize + (count * (long)SectionSize))
        {
            throw new InvalidDataException("a load command is too short");
        }

        var limit = (ulong)bytes.Length;
        var segmentStart = BinaryPrimitives.ReadUInt64LittleEndian(Slice(bytes, command + 40, 8));
        var segmentSize = BinaryPrimitives.ReadUInt64LittleEndian(Slice(bytes, command + 48, 8));
        for (var index = 0L; index < count; index++)
        {
            var section = Slice(bytes, command + Segment64CommandSize + (index * SectionSize), SectionSize);
            var flags = BinaryPrimitives.ReadUInt32LittleEndian(section[64..]);
            var type = flags & SectionTypeMask;
            var length = BinaryPrimitives.ReadUInt64LittleEndian(section[40..]);
            if (type is 0x1 or 0xC or 0x12 || length == 0)
            {
                continue;
            }

            // Unsigned, and each checked against the file, so that no sum wraps.
            var at = (ulong)BinaryPrimitives.ReadUInt32LittleEndian(section[48..]);
            var inside = length <= limit && segmentStart <= limit && segmentSize <= limit
                && at >= segmentStart && at + length <= segmentStart + segmentSize;
            var from = start + (long)at;
            var isCode = (flags & OnlyInstructions) != 0 && type is 0x0 or 0x8 && inside;
            (isCode ? code : data).Add((from, from + (long)Math.Min(length, limit)));
        }
    }

    // The tables of the dyld info and of the dynamic symbol table, as pairs of the offset in the command
    // of a file offset that is followed by a count, and the bytes of one entry. The dyld info counts
    // bytes. The dynamic symbol table's entries are a dylib_table_of_contents of 8 bytes, a
    // dylib_module_64 of 56, a dylib_reference of 4, an indirect symbol index of 4, and two tables of
    // relocation_info of 8.
    private static (int At, int Entry)[] LinkEditTables(uint id) => id switch
    {
        0x22 or 0x80000022 => [(8, 1), (16, 1), (24, 1), (32, 1), (40, 1)],
        0xB => [(32, 8), (40, 56), (48, 4), (56, 4), (64, 8), (72, 8)],
        _ => [],
    };

    // Adds the data of a load command that points into __LINKEDIT, other than the code signature, the
    // symbol table and the table of function starts, to the ranges that a table must be clear of: the
    // dyld info (LC_DYLD_INFO 0x22 and LC_DYLD_INFO_ONLY 0x80000022), the tables of the dynamic symbol
    // table (LC_DYSYMTAB 0xB), and the linkedit_data_commands, which are LC_SEGMENT_SPLIT_INFO (0x1E),
    // LC_DATA_IN_CODE (0x29), LC_DYLIB_CODE_SIGN_DRS (0x2B), LC_LINKER_OPTIMIZATION_HINT (0x2E) and
    // LC_ATOM_INFO (0x36) by number, and any other command with the high bit set and 16 bytes long,
    // which covers LC_DYLD_EXPORTS_TRIE (0x80000033) and LC_DYLD_CHAINED_FIXUPS (0x80000034).
    private static void AddOtherLinkEditRanges(
        byte[] bytes, long start, long command, uint id, uint size, List<(long Start, long End)> occupied)
    {
        var tables = LinkEditTables(id);
        if (tables.Length > 0)
        {
            if (size < (id == 0xB ? 80u : 48u))
            {
                throw new InvalidDataException("a load command is too short");
            }

            foreach (var (at, entry) in tables)
            {
                var from = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + at, 4));
                var count = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + at + 4, 4));
                occupied.Add((from, from + (count * (long)entry)));
            }
        }
        else if (id is 0x1E or 0x29 or 0x2B or 0x2E or 0x36
            || ((id & 0x80000000) != 0 && size == LinkEditDataCommandSize))
        {
            if (size < LinkEditDataCommandSize)
            {
                throw new InvalidDataException("a load command is too short");
            }

            var from = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + 8, 4));
            occupied.Add((from, from + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + 12, 4))));
        }
    }

    // The name of strip's marker, with the zero byte that ends it in the strings.
    private static ReadOnlySpan<byte> StripMarkerName => "radr://5614542\0"u8;

    // Whether the first entry of the symbol table that the LC_SYMTAB at the given offset describes is
    // the one that Apple's strip writes into a file that it leaves with indirect symbols but no local
    // symbol, so that no indirect symbol gets the index 0, for a workaround in the dynamic linker
    // (cctools strip.c, radar 5614542): an N_OPT entry (0x3C) without a section or a description,
    // with the value 0x05614542 and the name radr://5614542 inside the table's strings. It holds no
    // debug information, and every form of strip but -N, which drops the whole table, keeps it.
    private static bool IsStripMarker(byte[] bytes, long start, long command, ReadOnlySpan<byte> entry)
    {
        var strings = start + BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + 16, 4));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(Slice(bytes, command + 20, 4));
        var name = BinaryPrimitives.ReadUInt32LittleEndian(entry);
        return entry[SymbolTypeField] == OptionStab
            && entry[SymbolSectionField] == 0
            && BinaryPrimitives.ReadUInt16LittleEndian(entry[SymbolDescriptionField..]) == 0
            && BinaryPrimitives.ReadUInt64LittleEndian(entry[SymbolValueField..]) == StripMarkerValue
            && name + (long)StripMarkerName.Length <= size
            && Slice(bytes, strings + name, StripMarkerName.Length).SequenceEqual(StripMarkerName);
    }

    private static void ReadSuperBlob(byte[] bytes, long superBlob, long signatureEnd, Signature signature)
    {
        if (BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob, 4)) != SuperBlobMagic)
        {
            throw new InvalidDataException("the code signature is not a super blob");
        }

        var count = BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob + 8, 4));
        if (count > MaxBlobs)
        {
            throw new InvalidDataException("the code signature has more blobs than this reader reads");
        }

        // A blob is whole when its own length keeps it inside the super blob and the signature and
        // clear of every other blob of the index. Only a whole one may leave bytes out of the strings.
        var limit = Math.Min(signatureEnd, superBlob + BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob + 4, 4)));
        var extents = new List<(long Start, long End)>();
        for (var index = 0; index < count; index++)
        {
            var start = superBlob + BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob + 16 + (index * 8), 4));
            if (start + BlobHeader <= bytes.Length)
            {
                var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan((int)start + 4, 4));
                extents.Add((start, start + Math.Max(length, BlobHeader)));
            }
        }

        bool whole(long blob) => extents.Any(own => own.Start == blob && own.End <= limit
            && !extents.Any(other => other.Start != blob && other.Start < own.End && other.End > blob));

        for (var index = 0; index < count; index++)
        {
            var slot = BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob + 12 + (index * 8), 4));
            var blob = superBlob + BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, superBlob + 16 + (index * 8), 4));
            Locate(bytes, slot, blob, whole(blob), signature.Map);
            switch (slot)
            {
                case EntitlementsSlot:
                    signature.Entitlements.Add(signature.Copy(Content(bytes, blob, EntitlementsMagic)));
                    break;
                case DerEntitlementsSlot:
                    var der = signature.Copy(Content(bytes, blob, DerEntitlementsMagic));
                    signature.Der.Add(der);
                    signature.DerEntitlements.Add(der);
                    break;
                case >= FirstLaunchConstraintSlot and <= LastLaunchConstraintSlot:
                    signature.Der.Add(signature.Copy(Content(bytes, blob, LaunchConstraintMagic)));
                    break;
                case CmsSlot:
                    // An ad-hoc signature's CMS blob is its 8-byte header alone.
                    signature.NamesTeam |= !Content(bytes, blob, CmsMagic).IsEmpty;
                    break;
                case CodeDirectorySlot or (>= AlternateCodeDirectorySlot and < AlternateCodeDirectorySlot + AlternateCodeDirectories):
                    signature.NamesTeam |= NamesTeam(bytes, blob);
                    var flags = Slice(bytes, blob + CodeDirectoryFlagsField, 4);
                    signature.CodeDirectoryFlags.Add(BinaryPrimitives.ReadUInt32BigEndian(flags));
                    break;
            }
        }
    }

    // Records where a blob and its parts lie, as far as it lies inside the file. It judges nothing:
    // what it cannot place is read with the strings like any other byte of the signature.
    private static void Locate(byte[] bytes, uint slot, long blob, bool whole, SignatureMap map)
    {
        if (blob < 0 || blob + BlobHeader > bytes.Length)
        {
            return;
        }

        var end = Math.Min(blob + BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan((int)blob + 4, 4)), bytes.Length);
        switch (slot)
        {
            case RequirementsSlot:
                map.AddText(blob, end, SignatureMap.Requirements);
                break;
            case EntitlementsSlot:
                map.AddText(blob, end, SignatureMap.Entitlements);
                break;
            case DerEntitlementsSlot:
                map.AddText(blob, end, SignatureMap.DerEntitlements);
                break;
            case >= FirstLaunchConstraintSlot and <= LastLaunchConstraintSlot:
                map.AddText(blob, end, SignatureMap.LaunchConstraint);
                break;
            case CmsSlot:
                if (whole)
                {
                    map.AddHashes(blob + BlobHeader, end);
                }

                map.AddBlob(blob, end, SignatureMap.Cms);
                break;
            case CodeDirectorySlot or (>= AlternateCodeDirectorySlot and < AlternateCodeDirectorySlot + AlternateCodeDirectories):
                LocateCodeDirectory(bytes, blob, end, whole, map);
                map.AddBlob(blob, end, SignatureMap.CodeDirectory);
                break;
            default:
                map.AddBlob(blob, end, $"in the blob of slot 0x{slot:X}");
                break;
        }
    }

    // The identifier, the team identifier and the hash slots of a code directory. The slots are one
    // run of bytes, the special ones before hashOffset and the code ones from it. They are recorded
    // only for a directory that is whole (ReadSuperBlob) and laid out as codesign and the linker lay
    // one out: a hash size of SHA-1, SHA-256, SHA-384 or SHA-512; slots that lie between the header
    // of its version and its end; and an identifier, and a team identifier if it has one, that
    // start after the header and end before the first slot. Of any other directory every byte is
    // read, so that no number of it hides anything. Nothing is clamped to make it fit.
    private static void LocateCodeDirectory(byte[] bytes, long blob, long end, bool whole, SignatureMap map)
    {
        if (end - blob < CodeDirectoryHeader)
        {
            return;
        }

        uint field(int offset) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan((int)blob + offset, 4));
        void text(uint offset, string name)
        {
            var start = blob + offset;
            if (offset != 0 && start < end)
            {
                var length = bytes.AsSpan((int)start, (int)(end - start)).IndexOf((byte)0);
                map.AddText(start, length < 0 ? end : start + length + 1, name);
            }
        }

        var version = field(CodeDirectoryVersionField);
        var identifier = field(IdentifierOffsetField);
        var team = version >= TeamOffsetVersion && end - blob >= TeamOffsetField + 4 ? field(TeamOffsetField) : 0;
        text(identifier, SignatureMap.Identifier);
        text(team, SignatureMap.TeamIdentifier);

        // Each number is at most 32 bits wide and a hash size 8, so no sum or product overflows.
        long header = version switch
        {
            >= 0x20600 => 108,
            >= 0x20500 => 96,
            >= 0x20400 => 88,
            >= 0x20300 => 64,
            >= 0x20200 => 52,
            >= 0x20100 => 48,
            _ => CodeDirectoryHeader,
        };
        long hashes = field(HashOffsetField);
        long size = bytes[blob + HashSizeField];
        var first = hashes - (field(SpecialSlotsField) * size);
        var last = hashes + (field(CodeSlotsField) * size);
        bool precedes(long offset) => offset >= header && offset < first
            && bytes.AsSpan((int)(blob + offset), (int)(first - offset)).Contains((byte)0);

        if (whole
            && size is 20 or 32 or 48 or 64
            && first >= header
            && last <= end - blob
            && precedes(identifier)
            && (team == 0 || precedes(team)))
        {
            map.AddHashes(blob + first, blob + last);
        }
    }

    // A blob's content, after its magic and its length.
    private static ReadOnlySpan<byte> Content(byte[] bytes, long blob, uint magic)
    {
        if (BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, blob, 4)) != magic)
        {
            throw new InvalidDataException("a blob of the code signature has another magic");
        }

        return Slice(bytes, blob + BlobHeader, (long)BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, blob + 4, 4)) - BlobHeader);
    }

    private static bool NamesTeam(byte[] bytes, long codeDirectory)
    {
        if (BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, codeDirectory, 4)) != CodeDirectoryMagic)
        {
            throw new InvalidDataException("a code directory has another magic");
        }

        var version = BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, codeDirectory + 8, 4));
        return version >= TeamOffsetVersion
            && BinaryPrimitives.ReadUInt32BigEndian(Slice(bytes, codeDirectory + TeamOffsetField, 4)) != 0;
    }

    private static ReadOnlySpan<byte> Slice(byte[] bytes, long offset, long length) =>
        offset < 0 || length < 0 || offset + length > bytes.Length
            ? throw new InvalidDataException("a structure lies outside the file")
            : bytes.AsSpan((int)offset, (int)length);
}

// The DER form of entitlements and launch constraints, as codesign writes it beside the XML form:
// one element of tag 0x70 that holds a version and a dictionary. A dictionary (tag 0xB0) holds
// pairs, each a sequence (0x30) of a key, a UTF8String, and a value: a Boolean, an integer, data, a
// UTF8String, a sequence of values or a dictionary. It is read into the trees that the XML form
// gives, so that its texts get the same checks: an integer of up to 8 bytes becomes its decimal
// text, as the XML form gives an integer, so that the entitlements of both forms compare, and a
// longer one and data become an empty text. Any other tag, such as another type of string or a
// constructed one, nesting deeper than a list may, a key given twice, text that is not UTF-8 or a
// length that leaves its element makes it unreadable; only zero bytes may follow the element.
internal static class Der
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static object Parse(byte[] bytes, Budget budget)
    {
        var offset = 0;
        var tag = Next(bytes, ref offset, out var content);
        return tag == 0x70 && bytes.AsSpan(offset).IndexOfAnyExcept((byte)0) < 0
            ? Values(content, budget, 1)
            : throw new InvalidDataException("the DER is not one element of tag 0x70");
    }

    private static List<object> Values(ReadOnlySpan<byte> bytes, Budget budget, int depth)
    {
        var values = new List<object>();
        var offset = 0;
        while (offset < bytes.Length)
        {
            var tag = Next(bytes, ref offset, out var content);
            values.Add(Value(tag, content, budget, depth));
        }

        return values;
    }

    private static object Value(byte tag, ReadOnlySpan<byte> content, Budget budget, int depth)
    {
        budget.Spend();
        if (depth > Plist.MaxDepth)
        {
            throw new InvalidDataException("the DER nests deeper than the scan reads");
        }

        return tag switch
        {
            0x01 => content.Length == 1 ? content[0] != 0 : throw new InvalidDataException("a DER Boolean is not one byte"),
            0x02 => Integer(content),
            0x04 => string.Empty,
            0x0C => Text(content),
            0x30 => Values(content, budget, depth + 1),
            0xB0 => Dictionary(content, budget, depth + 1),
            _ => throw new InvalidDataException("the DER holds a type that codesign does not write"),
        };
    }

    private static Dictionary<string, object> Dictionary(ReadOnlySpan<byte> bytes, Budget budget, int depth)
    {
        var dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
        var offset = 0;
        while (offset < bytes.Length)
        {
            if (Next(bytes, ref offset, out var pair) != 0x30)
            {
                throw new InvalidDataException("a DER dictionary holds something other than pairs");
            }

            var inner = 0;
            if (Next(pair, ref inner, out var key) != 0x0C)
            {
                throw new InvalidDataException("a DER key is not a UTF8String");
            }

            var tag = Next(pair, ref inner, out var value);
            if (inner != pair.Length)
            {
                throw new InvalidDataException("a DER pair holds more than a key and a value");
            }

            Plist.Add(dictionary, Text(key), Value(tag, value, budget, depth));
        }

        return dictionary;
    }

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return s_utf8.GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("a DER text is not UTF-8", exception);
        }
    }

    // A signed big-endian integer of 1 to 8 bytes as its decimal text, and any other as empty.
    private static string Integer(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > 8)
        {
            return string.Empty;
        }

        long value = (sbyte)bytes[0];
        foreach (var part in bytes[1..])
        {
            value = (value << 8) | part;
        }

        return value.ToString(CultureInfo.InvariantCulture);
    }

    // An element: a tag of one byte, a length in the short form or in a long form of up to four
    // bytes, and content that lies inside bytes.
    private static byte Next(ReadOnlySpan<byte> bytes, ref int offset, out ReadOnlySpan<byte> content)
    {
        if (bytes.Length - offset < 2)
        {
            throw new InvalidDataException("a DER element is cut short");
        }

        var tag = bytes[offset];
        var start = offset + 2;
        long length = bytes[offset + 1];
        if (length >= 0x80)
        {
            var size = (int)length & 0x7F;
            if (size is 0 or > 4 || bytes.Length - start < size)
            {
                throw new InvalidDataException("a DER length is not definite");
            }

            length = 0;
            foreach (var part in bytes.Slice(start, size))
            {
                length = (length << 8) | part;
            }

            start += size;
        }

        if (length > bytes.Length - start)
        {
            throw new InvalidDataException("a DER element runs past its container");
        }

        content = bytes.Slice(start, (int)length);
        offset = start + (int)length;
        return tag;
    }
}

// Checks every rule on packages that it builds in memory: a clean package, whose signatures are ad
// hoc, passes; a planted provisioning profile, team identifier or application-identifier prefix
// each fails and names its file, in every part of a code signature that the scan reads; a package
// without an app fails; a Mach-O file, property list or blob of DER that is malformed, hostile or
// of a kind the scan does not parse is reported, never crashed on; an entry larger than the scan
// reads, or with data that does not match its size, makes its package unreadable; and the scan
// goes on after a package that it cannot read. Then the rest of C-0009 section 6: a clean package
// with notices, a binary Info.plist, a compat/ snapshot and exactly the declared entitlements
// passes; each planted UDID, ECID, serial number, team identifier, e-mail address and local path
// fails in a text, in a binary property list, in ASCII and in UTF-16LE inside a binary and in a
// --text file, without its value in any report line; each signature, entitlements, symbol,
// exclusion and build-path rule fails on its fixture and passes on its counterpart; the allow-list
// excuses a hit only in its file and with its hash, refuses each malformed list and reports a stale
// entry; and on macOS, real signatures that clang and codesign make. The planted values are made up
// and exist only in memory, or in a temporary folder on macOS.
internal static class SelfTest
{
    private const string App = "Payload/Paneport.app/";
    private const string Team = "AB12CD34EF";
    private const string BundleId = "io.github.recelilious.paneport";
    private const string AppIdentifier = $"<key>application-identifier</key><string>{Team}.{BundleId}</string>";
    private const string IncreasedMemoryLimit = "com.apple.developer.kernel.increased-memory-limit";
    private const string Serial = "X1Y2Z3W4V5U6";
    private const string Email = "tester@example.com";
    private const string OtherEmail = "other@example.com";

    // An address as short as the ones that the bytes of a hash spell by chance.
    private const string ShortEmail = "a@b.cd";
    private const string LocalPath = "/Users/fixture/work/Paneport/obj/Release/host.o";
    private const string BuildPath = "/opt/build/ws-7f3a/Paneport";
    private const string Host = "Frameworks/paneport_host.framework/paneport_host";
    private const string ExtendedVirtualAddressing = global::Entitlements.ExtendedVirtualAddressing;
    private const string RealApp = "Payload/Probe.app/";
    private const int AotHeader = 24;
    private const int AssemblyHeader = 256;

    private static readonly List<string> s_skipped = [];

    // A UDID and an ECID, whose hex digits are built at run time, as tools/ScanPersonalData.cs builds
    // its own, so that no secret scanner mistakes this file for a leak.
    private static readonly string s_udid = $"0000FFFF-{Hex(16, 1)}";
    private static readonly string s_ecid = $"0x{Hex(14, 2)}";

    // The values that no report line may show; the e-mail addresses stand for the matched text of
    // the others too.
    private static readonly string[] s_planted =
        [Team, s_udid, s_ecid, Serial, Email, OtherEmail, ShortEmail, "/Users/fixture"];

    // The entry that Apple's strip writes as the first of a file that it leaves without local symbols
    // (MachO.IsStripMarker).
    private static readonly Symbol s_stripMarker = new(0x3C, "radr://5614542", Value: 0x05614542);

    private static int s_failures;
    private static int s_passed;

    // 1,000 nested elements, far deeper than a list may nest.
    private static string Deep { get; } = string.Concat(Enumerable.Repeat("<array>", 1000)) + string.Concat(Enumerable.Repeat("</array>", 1000));

    public static int Run()
    {
        var clean = Files();
        Expect("a clean package passes", clean, []);
        ExpectEntitlement("the clean package lists its entitlement", clean,
            $"{App}Paneport.iOS: entitlement com.apple.developer.kernel.increased-memory-limit = true");

        Expect("a provisioning profile fails", Files(("embedded.mobileprovision", [0x30, 0x82, 0x01, 0x00])),
            [new Finding($"{App}embedded.mobileprovision", Rules.ProvisioningProfile)]);
        Expect("a profile in another folder and case fails", Files(("Frameworks/Old.MobileProvision", [0x30])),
            [new Finding($"{App}Frameworks/Old.MobileProvision", Rules.ProvisioningProfile)]);

        Expect("a team identifier in an XML property list fails",
            Files(("Info.plist", Xml(InfoBody($"<key>TeamIdentifier</key><array><string>{Team}</string></array>")))),
            [new Finding($"{App}Info.plist", Rules.TeamIdentifier)]);
        Expect("a team identifier in a binary property list fails",
            Files(("Settings.bundle/Root.plist", BinaryPlist(new Dictionary<string, object>
            {
                ["com.apple.developer.team-identifier"] = Team,
                ["Title"] = "Paneport",
            }))),
            [new Finding($"{App}Settings.bundle/Root.plist", Rules.TeamIdentifier)]);
        Expect("an application-identifier prefix in the entitlements fails",
            Files(("Paneport.iOS", MachO(Entitlements($"<key>application-identifier</key><string>{Team}.{BundleId}</string>")))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("a team identifier appended to a bundle identifier fails",
            Files(("Info.plist", Xml(InfoBody($"<key>CFBundleURLName</key><string>{BundleId}.{Team}</string>")))),
            [new Finding($"{App}Info.plist", Rules.AppIdentifierPrefix)]);
        Expect("a keychain group with a prefix in a binary property list fails",
            Files(("Extra.plist", BinaryPlist(new Dictionary<string, object>
            {
                ["keychain-access-groups"] = new List<object> { $"{Team}.*" },
            }))),
            [new Finding($"{App}Extra.plist", Rules.AppIdentifierPrefix)]);

        Expect("a ten-character value under another key passes",
            Files(("Info.plist", Xml(InfoBody($"<key>DTPlatformBuild</key><string>{Team}</string>")))),
            []);
        Expect("bundle identifiers, namespaces and versions pass",
            Files(("Info.plist", Xml(InfoBody(
                "<key>A</key><string>io.github.recelilious.paneport.host</string>"
                    + "<key>B</key><string>Paneport.IOS.CompositionRoot</string><key>C</key><string>0.1.0</string>")))),
            []);
        Expect("an unreadable property list fails", Files(("Broken.plist", "<plist><dict>"u8.ToArray())),
            [new Finding($"{App}Broken.plist", Rules.UnreadablePropertyList)]);

        Expect("a code directory that names a team fails",
            Files(("Paneport.iOS", MachO(Entitlements(string.Empty), Team))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("a framework's code directory that names a team fails",
            Files(("Frameworks/paneport_host.framework/paneport_host", MachO(Entitlements(string.Empty), Team))),
            [new Finding($"{App}Frameworks/paneport_host.framework/paneport_host (code signature)", Rules.TeamIdentifier)]);
        Expect("an alternate code directory that names a team fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (0x1000, CodeDirectory(Team))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("an alternate code directory in slot 0x1004 that names a team fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (0x1004, CodeDirectory(Team))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("a fat file whose second slice names a team fails",
            Files(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), MachO(Entitlements(string.Empty), Team)))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("a code directory of version 0x20200 that names a team fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory(Team, 0x20200)), (5, XmlEntitlements(string.Empty))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("a code directory of version 0x201FF has no team offset to read",
            Files(("Paneport.iOS", Signed((0, CodeDirectory(Team, 0x201FF)), (5, XmlEntitlements(string.Empty))))),
            []);
        Expect("a code directory in slot 0x1005 is not one that the kernel reads",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (0x1005, CodeDirectory(Team))))),
            []);
        Expect("a team in a second code signature of the file fails",
            Files(("Paneport.iOS", Thin(SuperBlob(AdHoc(Entitlements(string.Empty))), SuperBlob((0, CodeDirectory(Team)))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("a CMS blob that holds a signature fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (0x10000, Blob(0xFADE0B01, [0x30, 0x80, 0x06, 0x09]))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("CMS blobs whose lengths, 4 and 0, are shorter than their header are unreadable",
            Files(
                ("Frameworks/A.framework/A", Signed((0, CodeDirectory()), (0x10000, Blob(0xFADE0B01, [], 4)))),
                ("Frameworks/B.framework/B", Signed((0, CodeDirectory()), (0x10000, Blob(0xFADE0B01, [], 0))))),
            [new Finding($"{App}Frameworks/A.framework/A", Rules.UnreadableSignature),
                new Finding($"{App}Frameworks/B.framework/B", Rules.UnreadableSignature)]);
        Expect("prefixed entitlements in a fat file's second slice fail",
            Files(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), MachO(Entitlements(AppIdentifier))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("prefixed entitlements in the first of two entitlements blobs fail",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(AppIdentifier)), (5, XmlEntitlements(string.Empty))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("1,000 nested elements make the entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements($"<key>com.paneport.self-test</key>{Deep}"))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        // The strings of the signature, which the content rules read, still show the prefix that
        // the unreadable list would hide; so do those of the binary property list further down.
        Expect("a key given twice makes the XML entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(
                $"{AppIdentifier}<key>application-identifier</key><string>{BundleId}</string>"))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature),
                new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("DER entitlements that name a team fail without XML ones",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(
                ("application-identifier", $"{Team}.{BundleId}"), ("com.apple.developer.team-identifier", Team)))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix),
                new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("prefixed DER entitlements beside clean XML ones fail",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (7, DerEntitlements(
                ("com.apple.developer.kernel.increased-memory-limit", true), ("application-identifier", $"{Team}.{BundleId}")))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("a keychain group with a prefix in DER entitlements fails without XML ones",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(("keychain-access-groups", new object[] { $"{Team}.*" })))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("a prefixed key-value store in DER entitlements beside clean XML ones fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (7, DerEntitlements(
                ("com.apple.developer.kernel.increased-memory-limit", true),
                ("com.apple.developer.ubiquity-kvstore-identifier", $"{Team}.{BundleId}")))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("a key of another string type makes the DER entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, Blob(0xFADE7172, Tlv(0x70, Tlv(0x02, [1]), Tlv(0xB0, Tlv(0x30,
                Tlv(0x1E, Encoding.BigEndianUnicode.GetBytes("application-identifier")), Tlv(0x0C, Encoding.UTF8.GetBytes($"{Team}.{BundleId}")))))))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature),
                new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("DER nested 100 levels deep makes the entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(("com.paneport.self-test", Nested(100))))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("a DER length that runs past its blob makes the entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, Blob(0xFADE7172, [0x70, 0x84, 0x7F, 0xFF, 0xFF, 0xFF, 0x02, 0x01, 0x01]))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("a key given twice makes the DER entitlements unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(
                ("application-identifier", $"{Team}.{BundleId}"), ("application-identifier", BundleId)))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature),
                new Finding($"{App}Paneport.iOS (code signature)", Rules.AppIdentifierPrefix)]);
        Expect("a team in a launch constraint fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (8, LaunchConstraint(
                ("ccat", 0), ("comp", 1), ("reqs", new (string, object)[] { ("team-identifier", Team) }), ("vers", 1)))))),
            [new Finding($"{App}Paneport.iOS (code signature)", Rules.TeamIdentifier)]);
        Expect("32-bit and big-endian Mach-O files and a fat file with 64-bit offsets are unreadable",
            Files(
                ("Frameworks/A.framework/A", Little(0xFEEDFACE, 12, 0, 6, 0, 0, 0, 0)),
                ("Frameworks/B.framework/B", Big(0xFEEDFACE, 18, 0, 6, 0, 0, 0, 0)),
                ("Frameworks/C.framework/C", Big(0xFEEDFACF, 0x01000012, 0, 6, 0, 0, 0, 0)),
                ("Frameworks/D.framework/D", [.. Big(0xCAFEBABF, 1), .. new byte[32]])),
            [new Finding($"{App}Frameworks/A.framework/A", Rules.UnreadableSignature),
                new Finding($"{App}Frameworks/B.framework/B", Rules.UnreadableSignature),
                new Finding($"{App}Frameworks/C.framework/C", Rules.UnreadableSignature),
                new Finding($"{App}Frameworks/D.framework/D", Rules.UnreadableSignature)]);
        Expect("a fat file of more than 16 slices is unreadable",
            Files(("Paneport.iOS", Fat([.. Enumerable.Repeat(MachO(Entitlements(string.Empty)), 17)]))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("a code signature of more than 64 blobs is unreadable",
            Files(("Paneport.iOS", Signed([.. Enumerable.Repeat((2U, Requirements()), 64), (0U, CodeDirectory(Team))]))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("two code signature commands that name one super blob are read once",
            Files(("Paneport.iOS", TwiceNamed(SuperBlob((0, CodeDirectory()), (5, XmlEntitlements(
                $"<key>com.paneport.self-test</key><string>{new string('a', 4096)}</string>")))))),
            []);
        Expect("64 index entries that name one entitlements blob are unreadable",
            Files(("Paneport.iOS", Thin(OneBlobNamed(5, XmlEntitlements(string.Empty), 64)))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("a fat slice at 0x7FFFFFFD is unreadable",
            Files(("Paneport.iOS", [.. Big(0xCAFEBABE, 1, 0x0100000C, 0, 0x7FFFFFFD, 64, 4), 0, 0, 0, 0])),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("an entitlements blob that claims 0x7FFFFFF0 bytes is unreadable",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, Blob(0xFADE7171, Xml(Entitlements(string.Empty)), 0x7FFFFFF0))))),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("a code directory that the index puts at 0x7FFFFFFE is unreadable",
            Files(("Paneport.iOS", FarCodeDirectory())),
            [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        Expect("an empty package fails", Package(), [new Finding("Payload/", Rules.NoApp)]);
        Expect("a package without an app fails", Package(("README.txt", "Paneport"u8.ToArray())),
            [new Finding("Payload/", Rules.NoApp)]);
        Expect("an app without its executable fails", Files(("Paneport.iOS", null)),
            [new Finding("Payload/", Rules.NoApp)]);
        Expect("a binary property list that claims more objects than it holds is unreadable",
            Files(("Huge.plist", RawBinaryPlist([0x09], count: 1UL << 40))),
            [new Finding($"{App}Huge.plist", Rules.UnreadablePropertyList)]);
        Expect("a binary property list whose array is longer than the file is unreadable",
            Files(("Long.plist", RawBinaryPlist([0xAF, 0x12, 0x7F, 0xFF, 0xFF, 0xFF], count: 1))),
            [new Finding($"{App}Long.plist", Rules.UnreadablePropertyList)]);
        Expect("a binary property list of 40 arrays that share references is read once",
            Files(("Shared.plist", SharedReferencePlist(40))), []);
        Expect("the same list after 4 MiB of zero bytes is read once",
            Files(("Shared.plist", SharedReferencePlist(40, padding: 4 << 20))), []);
        Expect("200,000 references to one text of 16,384 characters are read once",
            Files(("Shared.plist", RawPlist(0, ArrayOf(200_000, 1), Ascii(new string('a', 16_384))))), []);
        Expect("a binary property list of more nodes than the scan visits is unreadable",
            Files(("Many.plist", RawPlist(0, ArrayOf((int)Budget.Nodes, 1), [0x09]))),
            [new Finding($"{App}Many.plist", Rules.UnreadablePropertyList)]);
        Expect("a key given twice makes a binary property list unreadable",
            Files(("Twice.plist", RawPlist(0, [0xD2, 1, 1, 2, 3], Ascii("application-identifier"), Ascii($"{Team}.{BundleId}"), Ascii(BundleId)))),
            [new Finding($"{App}Twice.plist", Rules.UnreadablePropertyList),
                new Finding($"{App}Twice.plist", Rules.AppIdentifierPrefix)]);
        Expect("1,000 nested elements make an XML property list unreadable",
            Files(("Deep.plist", Xml(Deep))),
            [new Finding($"{App}Deep.plist", Rules.UnreadablePropertyList)]);
        Expect("an XML property list whose reading and checking visit more nodes than the scan does is unreadable",
            Files(("Many.plist", Xml($"<array>{string.Concat(Enumerable.Repeat("<true/>", 700_000))}</array>"))),
            [new Finding($"{App}Many.plist", Rules.UnreadablePropertyList)]);

        // A text that takes longer than the limit to match. For these cases the limit is a tenth of
        // a second, far above the steps of about 16 ms in which Windows' clock moves, so that no
        // short text times out by chance, and a text of 16 MiB, which takes most of a second,
        // shows the handling.
        var limit = Rules.MatchTimeout;
        Rules.MatchTimeout = TimeSpan.FromMilliseconds(100);
        try
        {
            var text = new string('a', 16 << 20);
            Expect("a text that takes too long to match makes a binary property list unreadable",
                Files(("Long.plist", RawPlist(0, Ascii(text)))),
                [new Finding($"{App}Long.plist", Rules.UnreadablePropertyList)]);
            Expect("a text that takes too long to match makes the entitlements unreadable",
                Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements($"<key>com.paneport.self-test</key><string>{text}</string>"))))),
                [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
            Expect("a text that takes too long to match makes the DER entitlements unreadable",
                Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(("com.paneport.self-test", text)))))),
                [new Finding($"{App}Paneport.iOS", Rules.UnreadableSignature)]);
        }
        finally
        {
            Rules.MatchTimeout = limit;
        }

        ExpectUnreadable("an entry of more than 256 MiB makes its package unreadable", Huge());
        // A stored entry holds its data as it is, so the scan checks its two sizes in the central
        // directory, which does not depend on how far the .NET that runs it reads a stored entry.
        CheckStoredEntries();
        ExpectTheScanGoesOn();
        CheckTwoPackages();
        CheckContent();
        CheckAttributeStrings();
        CheckSignatures();
        CheckSignatureStrings();
        CheckEntitlements();
        CheckSymbols();
        CheckMachineCode();
        CheckAssetCatalogs();
        CheckExclusions();
        CheckBuildPaths();
        CheckRuns();
        CheckRealSignatures();

        var skipped = s_skipped.Count == 0
            ? string.Empty
            : $", {s_skipped.Count} skipped ({string.Join("; ", s_skipped.Distinct())})";
        Console.WriteLine(s_failures == 0
            ? $"Self-test passed: {s_passed} checks as expected{skipped}."
            : $"Self-test failed: {s_failures} of {s_passed + s_failures} checks{skipped}.");
        return s_failures == 0 ? 0 : 1;
    }

    // A package whose findings, by file and rule, are exactly the expected ones, and none of whose
    // report lines shows a planted value.
    private static void Expect(string name, byte[] package, Finding[] expected, ScanOptions? options = null)
    {
        PackageReport report;
        try
        {
            report = Scanner.Scan(new MemoryStream(package), options);
        }
        catch (Exception exception)
        {
            Fail(name, $"the scan threw {exception.GetType().Name}");
            return;
        }

        var found = Pairs(report.Findings);
        var wanted = Pairs(expected);
        var leaks = Leaks(report);
        if (!found.SequenceEqual(wanted) || leaks.Count != 0)
        {
            var leak = leaks.Count != 0 ? ", and a report line shows the value" : string.Empty;
            Fail(name, $"found [{string.Join(", ", found)}], expected [{string.Join(", ", wanted)}]{leak}");
            return;
        }

        Pass(name);
    }

    private static void ExpectEntitlement(string name, byte[] package, string line)
    {
        var report = Scanner.Scan(new MemoryStream(package));
        if (!report.Entitlements.Contains(line))
        {
            Fail(name, $"[{string.Join("; ", report.Entitlements)}]");
            return;
        }

        Pass(name);
    }

    // The sizes of a stored entry, which the scan checks in the central directory, whatever the .NET
    // that runs it reads of the data: its compressed size and its size must be the same, and the
    // central directory must be read the same way as ZipArchive reads it, with a comment on the end
    // record and in the Zip64 form too.
    private static void CheckStoredEntries()
    {
        var stored = Files(CompressionLevel.NoCompression);
        var methods = ZipDirectory.Methods(new MemoryStream(stored));
        if (methods.Count == 0 || methods.Any(method => method != ZipDirectory.Stored))
        {
            Fail("the packages of the next checks hold stored entries", $"methods [{string.Join(", ", methods)}]");
        }
        else
        {
            Pass("the packages of the next checks hold stored entries");
        }

        ExpectUnreadable("a stored entry whose data runs past its declared size makes its package unreadable",
            DeclaredSize(Files(CompressionLevel.NoCompression), 16));
        ExpectUnreadable("a stored entry that declares a compressed size below its size makes its package unreadable",
            CompressedSize(Files(CompressionLevel.NoCompression), 16));
        ExpectScansAs("a stored package with a comment on its end record is read",
            WithComment(stored, "a comment of more than twenty-two bytes"u8.ToArray()));
        ExpectScansAs("a stored package with its numbers in the Zip64 form is read", Zip64End(stored));
        ExpectScansAs("a deflated package with its numbers in the Zip64 form is read", Zip64End(Files()));
    }

    // A package that the scan reads, whose findings are not looked at.
    private static void ExpectScansAs(string name, byte[] package)
    {
        try
        {
            Scanner.Scan(new MemoryStream(package));
            Pass(name);
        }
        catch (Exception exception)
        {
            Fail(name, $"the scan threw {exception.GetType().Name}: {exception.Message}");
        }
    }

    // A package that the scan refuses as a whole, which ScanPackages reports before it goes on.
    private static void ExpectUnreadable(string name, byte[] package)
    {
        try
        {
            Scanner.Scan(new MemoryStream(package));
            Fail(name, "the scan read the package");
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            Pass(name);
        }
        catch (Exception exception)
        {
            Fail(name, $"the scan threw {exception.GetType().Name}");
        }
    }

    private static List<(string Entry, string Rule)> Pairs(IEnumerable<Finding> findings) =>
    [
        .. findings.Select(finding => (finding.Entry, finding.Rule)).Distinct()
            .OrderBy(pair => pair.Entry, StringComparer.Ordinal).ThenBy(pair => pair.Rule, StringComparer.Ordinal),
    ];

    // The report lines of a package, as a run prints them, that show a planted value.
    private static List<string> Leaks(PackageReport report) =>
    [
        .. report.Entitlements.Concat(report.Findings.Select(finding => Output.Line("fixture.ipa", finding)))
            .Where(line => s_planted.Any(value => line.Contains(value, StringComparison.Ordinal))),
    ];

    private static void Pass(string name)
    {
        s_passed++;
        Console.WriteLine($"ok   {name}");
    }

    private static void Fail(string name, string detail)
    {
        s_failures++;
        Console.WriteLine($"FAIL {name}: {detail}.");
    }

    // A check that cannot run on this system: it counts neither as passed nor as failed, and the
    // summary names its reason, as tools/GenerateNotices.cs reports such a check.
    private static void Skip(string name, string reason)
    {
        s_skipped.Add(reason);
        Console.WriteLine($"skip {name} ({reason})");
    }

    // A scan of two packages, the first of which is no archive: it reports that one, scans the
    // second and exits with 2.
    private static void ExpectTheScanGoesOn()
    {
        var name = "the scan goes on after a package that it cannot read";
        var packages = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["broken.ipa"] = "not a package"u8.ToArray(),
            ["flagged.ipa"] = Files(("embedded.mobileprovision", [0x30])),
        };
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        int result;
        try
        {
            result = Scanner.ScanPackages(["broken.ipa", "flagged.ipa"], path => new MemoryStream(packages[path]), output, error);
        }
        catch (Exception exception)
        {
            Fail(name, $"the scan threw {exception.GetType().Name}");
            return;
        }

        if (result != 2 || !error.ToString().StartsWith("broken.ipa: error: ", StringComparison.Ordinal)
            || !output.ToString().Contains("flagged.ipa: 1 findings.", StringComparison.Ordinal))
        {
            Fail(name, $"exit {result}, output [{output}], errors [{error}]");
            return;
        }

        Pass(name);
    }

    // Two packages in one run, in both orders of finishing: the output is that of each package alone,
    // one after the other, the result is the worse of the two, and an exception that no scan expects
    // ends the run.
    private static void CheckTwoPackages()
    {
        var clean = CleanPackage();
        var flagged = Files(("embedded.mobileprovision", [0x30]), ("licenses/NOTES.md", Notes($"Contact: {Email}")));
        var broken = "not a package"u8.ToArray();
        ExpectTheOutputInOrder("two clean packages pass", clean, clean, 0);
        ExpectTheOutputInOrder("findings in the first of two packages fail", flagged, clean, 1);
        ExpectTheOutputInOrder("findings in the second of two packages fail", clean, flagged, 1);
        ExpectTheOutputInOrder("findings in both of two packages fail", flagged, flagged, 1);
        ExpectTheOutputInOrder("the first of two packages cannot be read", broken, flagged, 2);
        ExpectTheOutputInOrder("the second of two packages cannot be read", flagged, broken, 2);

        var alone = RunOf(path => new MemoryStream(flagged), "first.ipa").Output;
        ExpectTheExceptionOf("first.ipa", flagged, string.Empty);
        ExpectTheExceptionOf("second.ipa", flagged, alone);
    }

    // Scans two packages, once with each held back until the scan of the other has closed its file,
    // which for the first package never happens when the packages are scanned in turn.
    private static void ExpectTheOutputInOrder(string name, byte[] first, byte[] second, int exit)
    {
        var one = RunOf(path => new MemoryStream(first), "first.ipa");
        var two = RunOf(path => new MemoryStream(second), "second.ipa");
        foreach (var held in new[] { "first.ipa", "second.ipa" })
        {
            var check = $"{name}, reported in order when {held} is the last to finish";
            var closed = new TaskCompletionSource();
            Stream open(string path)
            {
                var bytes = path == "first.ipa" ? first : second;
                if (path != held)
                {
                    return new ClosingStream(bytes, () => closed.TrySetResult());
                }

                return closed.Task.Wait(TimeSpan.FromSeconds(30))
                    ? new MemoryStream(bytes)
                    : throw new InvalidOperationException("the packages are scanned in turn");
            }

            try
            {
                var both = RunOf(open, "first.ipa", "second.ipa");
                Check(check,
                    both == (Math.Max(one.Result, two.Result), one.Output + two.Output, one.Error + two.Error)
                        && both.Result == exit,
                    $"exit {both.Result}, output [{both.Output}], errors [{both.Error}]");
            }
            catch (InvalidOperationException exception)
            {
                Fail(check, exception.Message);
            }
        }
    }

    // Scans two packages of which one throws an exception that no scan expects: the run ends with
    // that exception itself, after the report of a package before it.
    private static void ExpectTheExceptionOf(string failing, byte[] package, string shows)
    {
        var name = $"an unexpected exception of {failing} of two packages ends the run";
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        try
        {
            var result = Scanner.ScanPackages(
                ["first.ipa", "second.ipa"],
                path => path == failing ? throw new InvalidOperationException(failing) : new MemoryStream(package),
                output,
                error);
            Fail(name, $"exit {result}");
        }
        catch (Exception exception)
        {
            Check(name,
                exception is InvalidOperationException && exception.Message == failing && output.ToString() == shows,
                $"the scan threw {exception.GetType().Name}, output [{output}]");
        }
    }

    private static (int Result, string Output, string Error) RunOf(Func<string, Stream> open, params string[] packages)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var result = Scanner.ScanPackages(packages, open, output, error);
        return (result, output.ToString(), error.ToString());
    }

    // A package that tells when its scan has closed it.
    private sealed class ClosingStream(byte[] bytes, Action closed) : MemoryStream(bytes, writable: false)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            closed();
        }
    }

    // Strings that stand one after another in an attribute's value join into no match, and what one
    // of them holds is still found. The name of a type has 64 bytes, whose length is an at sign, so
    // that it and the text before it have the shape of an address when they are read as one.
    private static void CheckAttributeStrings()
    {
        const string Dll = $"{App}Paneport.Core.dll";
        const string Callback = "callback_64_Probe_ViewDidLoad";
        const string TypeName = "Example.Fixture.Pages.ListViewController+__Registrar_Callbacks__";
        var joined = $"{Callback}@{TypeName[..TypeName.IndexOf('+')]}";
        const string Hidden = $"Written to {OtherEmail}";
        const string Part = global::ManagedAssembly.Blobs;

        static byte[] ser(string? text)
        {
            var builder = new BlobBuilder();
            builder.WriteSerializedString(text);
            return builder.ToArray();
        }

        byte[] callback = ser(Callback), name = ser(TypeName);
        byte[] plain = [1, 0, .. callback, .. name, 0, 0];
        (byte Count, byte[] Types, byte[] Value) strings = (2, [0x0E, 0x0E], plain);

        // A module whose first method holds an address, and an attribute of each value, with the
        // types of its constructor's parameters. The token 0x05 is System.Type, 0x09 an enumeration
        // of another assembly.
        static byte[] assembly(params (byte Count, byte[] Types, byte[] Value)[] attributes) =>
            RealAssembly(Hidden, Place.Code, metadata =>
            {
                var library = metadata.AddAssemblyReference(
                    metadata.GetOrAddString("Example.Library"), new Version(1, 0, 0, 0), default, default, 0, default);
                TypeReferenceHandle type(string named) => metadata.AddTypeReference(
                    library, metadata.GetOrAddString("Example"), metadata.GetOrAddString(named));
                type("Type");
                type("Kind");
                var attribute = type("ProbeAttribute");
                foreach (var (count, types, value) in attributes)
                {
                    var constructor = metadata.AddMemberReference(
                        attribute,
                        metadata.GetOrAddString(".ctor"),
                        metadata.GetOrAddBlob((byte[])[0x20, count, 0x01, .. types]));
                    metadata.AddCustomAttribute(
                        EntityHandle.ModuleDefinition, constructor, metadata.GetOrAddBlob(value));
                }
            });

        void passes(string what, params (byte Count, byte[] Types, byte[] Value)[] attributes) =>
            Expect($"a name of 64 bytes joins nothing {what}", Files(("Paneport.Core.dll", assembly(attributes))), []);

        passes("after a string argument", strings);
        passes("in a System.Type argument", (2, [0x0E, 0x12, 0x05], plain));
        passes("as a named argument's value", (0, [], [1, 0, 1, 0, 0x54, 0x0E, .. callback, .. name]));
        passes("in a string array", (1, [0x1D, 0x0E], [1, 0, 2, 0, 0, 0, .. callback, .. name, 0, 0]));
        passes("after a boxed string", (2, [0x1C, 0x0E], [1, 0, 0x0E, .. callback, .. name, 0, 0]));
        passes("as the name after a named enumeration's type",
            (0, [], [1, 0, 1, 0, 0x54, 0x55, .. callback, .. name, 1, 0, 0, 0]));
        passes("as a boxed enumeration's type", (1, [0x1C], [1, 0, 0x55, .. name, 1, 0, 0, 0, 0, 0]));
        passes("after values of each size, nulls, arrays and boxes, in a long value",
            (16,
            [
                0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D,
                0x1D, 0x08, 0x0E, 0x1D, 0x1C, 0x0E,
            ],
            [
                1, 0, .. new byte[1 + 2 + 1 + 1 + 2 + 2 + 4 + 4 + 8 + 8 + 4 + 8],
                0xFF, 0xFF, 0xFF, 0xFF, .. ser(null),
                2, 0, 0, 0, 0x08, 1, 2, 3, 4, 0x1D, 0x0E, 1, 0, 0, 0, .. ser(new string('~', 200)),
                .. callback, 2, 0, 0x53, 0x1D, 0x0E, .. ser("Names"), 1, 0, 0, 0, .. name,
                0x54, 0x51, .. ser("Boxed"), 0x50, .. name,
            ]));
        passes("in a value that two attributes share", strings, strings);
        passes("before an enumeration",
            (3, [0x0E, 0x0E, 0x11, 0x09], [1, 0, .. callback, .. name, 2, 0, 0, 0, 0, 0]));
        passes("beside a value that does not hold together", (1, [0x0E], [2, 0, 0, 0, 0]), strings);

        // The address, and only it, at the start of its string. Read as one, a string of 64 bytes
        // would start at its length, or at the text before that.
        var long64 = ser($"Contact: {Email}".PadRight(64));
        var short27 = ser($"Contact: {Email}");
        foreach (var (what, attribute) in new (string, (byte, byte[], byte[]))[]
        {
            ("the first string", (2, [0x0E, 0x0E], [1, 0, .. long64, .. callback, 0, 0])),
            ("the second string", (2, [0x0E, 0x0E], [1, 0, .. ser(new string('~', 200)), .. long64, 0, 0])),
            ("a string after an enumeration", (2, [0x11, 0x09, 0x0E], [1, 0, 2, 0, 0, 0, .. short27, 0, 0])),
            // The signature names the array's element by the number of a type parameter.
            ("a string after a null array of a type parameter",
                (4,
                [0x1D, 0x13, 0x02, 0x0E, 0x11, 0x09, 0x08],
                [
                    1, 0, 0xFF, 0xFF, 0xFF, 0xFF, .. ser($"Contact: {new string('~', 50)} {Email}".PadRight(127)),
                    1, 0, 0, 0, 7, 0, 0, 0, 0, 0,
                ])),
        })
        {
            var real = assembly(attribute);
            ExpectHit(
                $"an address in {what} of an attribute's value names its byte offset and part",
                Files(("Paneport.Core.dll", real)),
                Dll,
                "email",
                Email,
                $"byte {real.AsSpan().IndexOf("Contact: "u8)}, {Part}");
        }

        // The length byte of 40 digits is an opening parenthesis, which may stand between a label
        // and its value.
        Expect(
            "a UDID in the string after its label fails",
            Files(("Paneport.Core.dll",
                assembly((2, [0x0E, 0x0E], [1, 0, .. ser("DeviceUdid"), .. ser(Hex(40, 5)), 0, 0])))),
            [new Finding(Dll, "udid")]);

        // The two names are read as one again, and still not the code.
        void joins(string what, params (byte Count, byte[] Types, byte[] Value)[] attributes)
        {
            var report = Scanner.Scan(new MemoryStream(Files(("Paneport.Core.dll", assembly(attributes)))));
            Check(
                $"an attribute's value {what} is read as one, and the code is still not read",
                report.Findings is [{ Entry: Dll, Rule: "email" } hit] && hit.Sha256 == Sha(joined),
                $"found [{string.Join(", ", report.Findings.Select(finding => $"{finding.Rule} {finding.Where}"))}]");
        }

        joins("with another prolog", (2, [0x0E, 0x0E], [2, 0, .. callback, .. name, 0, 0]));
        joins("with a named argument past its end", (2, [0x0E, 0x0E], [1, 0, .. callback, .. name, 1, 0]));
        joins("with a string past its end", (3, [0x0E, 0x0E, 0x0E], [1, 0, .. callback, .. name, 60, 0]));
        joins("with an array past its end",
            (3, [0x0E, 0x0E, 0x1D, 0x08], [1, 0, .. callback, .. name, 0, 1, 0, 0]));
        joins("with more bytes than its arguments", (2, [0x0E, 0x0E], [.. plain, 0]));
        joins("whose constructor's signature ends early", (3, [0x0E, 0x0E], plain));

        // A string of the first value holds the whole second one, so that their strings overlap,
        // and then no string is split.
        byte[] inner = [1, 0, .. ser("in"), 0, 0];
        byte[] holder = [1, 0, (byte)(inner.Length + 1), (byte)inner.Length, .. inner, 0, 0];
        var overlapping = RealAssembly(Hidden, Place.Code, metadata =>
        {
            var attribute = metadata.AddTypeReference(
                EntityHandle.ModuleDefinition, default, metadata.GetOrAddString("ProbeAttribute"));
            MemberReferenceHandle taking(params byte[] parameters) => metadata.AddMemberReference(
                attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(parameters));
            var constructor = taking(0x20, 1, 0x01, 0x0E);
            var both = taking(0x20, 2, 0x01, 0x0E, 0x0E);
            var outer = metadata.GetOrAddBlob(holder);
            metadata.AddCustomAttribute(EntityHandle.ModuleDefinition, constructor, outer);

            // The second value starts after the first one's length, prolog and string's length.
            metadata.AddCustomAttribute(
                EntityHandle.ModuleDefinition,
                constructor,
                MetadataTokens.BlobHandle(MetadataTokens.GetHeapOffset(outer) + 4));
            metadata.AddCustomAttribute(EntityHandle.ModuleDefinition, both, metadata.GetOrAddBlob(plain));
        });
        ExpectHit(
            "strings that lie over each other leave every string of the assembly whole",
            Files(("Paneport.Core.dll", overlapping)),
            Dll,
            "email",
            joined,
            $"byte {overlapping.AsSpan().IndexOf(callback) + 1}, {Part}");
    }

    // The content rules of C-0009 section 6 in each kind of file that a package holds.
    private static void CheckContent()
    {
        Expect(
            "a clean package with notices, a binary Info.plist, a compat/ snapshot and exactly the declared "
                + "entitlements passes",
            CleanPackage(),
            [],
            new ScanOptions { Entitlements = Declared() });
        foreach (var (rule, line, key, value) in Planted())
        {
            Expect($"{rule} in a text fails", Files(("licenses/NOTES.md", Notes(line))),
                [new Finding($"{App}licenses/NOTES.md", rule)]);
            Expect($"{rule} in a binary property list fails",
                Files(("Settings.bundle/Root.plist", BinaryPlist(new Dictionary<string, object> { [key] = value }))),
                [new Finding($"{App}Settings.bundle/Root.plist", rule)]);
            Expect($"{rule} in ASCII inside a binary fails",
                Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.UTF8.GetBytes(line)))),
                [new Finding($"{App}Paneport.Core.aotdata.arm64", rule)]);
            Expect($"{rule} in UTF-16LE inside an assembly fails", Files(("Paneport.Core.dll", ManagedAssembly(line))),
                [new Finding($"{App}Paneport.Core.dll", rule)]);
            Expect($"{rule} among the literals of a real assembly fails",
                Files(("Paneport.Core.dll", RealAssembly(line, Place.Literal))),
                [new Finding($"{App}Paneport.Core.dll", rule)]);
            Expect($"{rule} in the code of a method of a real assembly is not read",
                Files(("Paneport.Core.dll", RealAssembly(line, Place.Code))),
                []);
            ExpectRun($"{rule} in a --text file fails", ["--text", "notes.md"], new() { ["notes.md"] = Notes(line) }, 1,
                [$"notes.md: {rule}: sha256 "], []);
        }

        // A chip identifier that a property list stores as an integer, as device records do, is
        // read as its decimal text.
        Expect("an ECID stored as an integer in a binary property list fails",
            Files(("Settings.bundle/Root.plist", BinaryPlist(new Dictionary<string, object> { ["UniqueChipID"] = 0x0001_2A3B_4C5D_6E7FL }))),
            [new Finding($"{App}Settings.bundle/Root.plist", "ecid")]);

        var notes = $"{App}licenses/NOTES.md";
        var data = $"{App}Paneport.Core.aotdata.arm64";
        var settings = $"{App}Settings.bundle/Root.plist";
        ExpectHit(
            "a hit in a Markdown file names its line and the heading above it, and the SHA-256 of its text",
            Files(("licenses/NOTES.md", Notes($"Contact: {Email}"))),
            notes,
            "email",
            Email,
            "line 5, below \"## Planted\"");
        ExpectHit(
            "a hit below a heading that a rule fires on does not show the heading",
            Files(("licenses/NOTES.md", Text($"# Notes\n\n## Contact {OtherEmail}\n\nBuilt in {LocalPath}\n"))),
            notes,
            "local-path",
            "/Users/fixture",
            "line 5, below a heading that is not shown");
        ExpectHit(
            "a hit in ASCII inside a binary names its byte offset",
            Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.UTF8.GetBytes($"Contact: {Email}")))),
            data,
            "email",
            Email,
            $"byte {AotHeader}");
        ExpectHit(
            "a hit in UTF-16LE inside an assembly names its byte offset",
            Files(("Paneport.Core.dll", ManagedAssembly($"Contact: {Email}"))),
            $"{App}Paneport.Core.dll",
            "email",
            Email,
            $"byte {AssemblyHeader}");
        foreach (var target in Enum.GetValues<Target>())
        {
            Expect($"a real assembly whose second method's body is claimed {target} is read whole",
                Files(("Paneport.Core.dll", Misplaced(target))),
                [new Finding($"{App}Paneport.Core.dll", "email")]);
        }

        using (global::ManagedAssembly.UseReader(_ => throw new NotSupportedException("planted")))
        {
            Expect("a real assembly whose reader throws anything is read whole",
                Files(("Paneport.Core.dll", RealAssembly($"Contact: {Email}", Place.Code))),
                [new Finding($"{App}Paneport.Core.dll", "email")]);
        }

        foreach (var (place, part) in new (Place, string?)[]
        {
            (Place.Literal, global::ManagedAssembly.UserStrings),
            (Place.Name, global::ManagedAssembly.Names),
            (Place.Blob, global::ManagedAssembly.Blobs),
            (Place.Resource, global::ManagedAssembly.Resources),
            (Place.FieldData, null),
            (Place.Debug, global::ManagedAssembly.Debug),
        })
        {
            var real = RealAssembly($"Contact: {Email}", place);
            var encoding = place == Place.Literal ? Encoding.Unicode : Encoding.UTF8;
            var offset = real.AsSpan().IndexOf(encoding.GetBytes("Contact: "));
            ExpectHit(
                $"a hit in a real assembly, {place}, names its byte offset" + (part is null ? string.Empty : " and its part"),
                Files(("Paneport.Core.dll", real)),
                $"{App}Paneport.Core.dll",
                "email",
                Email,
                part is null ? $"byte {offset}" : $"byte {offset}, {part}");
        }
        ExpectHit(
            "a hit in a property list names the key above it",
            Files(("Settings.bundle/Root.plist", BinaryPlist(new Dictionary<string, object> { ["Contact"] = Email }))),
            settings,
            "email",
            Email,
            "under the key Contact");
        var keyed = Files(
            ("Settings.bundle/Root.plist", BinaryPlist(new Dictionary<string, object> { [Email] = LocalPath })));
        Expect("a key that holds an e-mail address fails without being shown", keyed,
            [new Finding(settings, "email"), new Finding(settings, "local-path")]);
        ExpectHit("a value below such a key does not name it", keyed, settings, "local-path", "/Users/fixture",
            "under a key that is not shown");
        Expect("a local path after the end of the executable fails as the executable's",
            Files(("Paneport.iOS", [.. MachO(Entitlements(string.Empty)), 0, .. Encoding.UTF8.GetBytes(LocalPath), 0])),
            [new Finding($"{App}Paneport.iOS", "local-path")]);
        Expect("an e-mail address in the entitlements fails as the signature's",
            Files(("Paneport.iOS", MachO(Entitlements($"<key>com.example.contact</key><string>{Email}</string>")))),
            [new Finding($"{App}Paneport.iOS (code signature)", "email")]);
        var across = new string('~', ContentScan.Window - 8) + Email + new string('~', 4000);
        Expect("an e-mail address across the end of a window of a long string is found",
            Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.ASCII.GetBytes(across)))),
            [new Finding(data, "email")]);

        // A key of 60,000 characters with an array of 20 values below it: the lines of the key with
        // each value hold more characters than the scan matches for a file of this size.
        var values = string.Concat(Enumerable.Repeat("<string>x</string>\n", 20));
        Expect("a text that needs more matching than its size allows fails as unreadable-content",
            Files(("Notes.txt", Text($"<key>{new string('~', 60_000)}</key>\n<array>\n{values}</array>\n"))),
            [new Finding($"{App}Notes.txt", Rules.UnreadableContent)]);

        var named = Scanner.Scan(new MemoryStream(Files(($"logs/{Email}.txt", Text($"Contact: {Email}\n")))));
        var lines = named.Findings.Select(finding => Output.Line("fixture.ipa", finding)).ToList();
        var hidden = $"fixture.ipa: {App}logs/{Output.NameNotShown}: email: sha256 ";
        Check("a file named after an e-mail address is reported without its name",
            lines.Count == 1 && lines[0].StartsWith(hidden, StringComparison.Ordinal) && Leaks(named).Count == 0,
            string.Join("; ", lines));
        Check("an annotation escapes %, CR and LF",
            Output.Annotation("a%b\r\nc") == "::error title=Package scan::a%25b%0D%0Ac", Output.Annotation("a%b\r\nc"));
    }

    // The flags of the code directories.
    private static void CheckSignatures()
    {
        var signed = $"{App}Paneport.iOS (code signature)";
        Expect("a code directory without the ad-hoc flag fails",
            Files(("Paneport.iOS", Signed((0, CodeDirectory(flags: 0)), (5, XmlEntitlements(string.Empty))))),
            [new Finding(signed, Rules.SignatureNotAdHoc)]);
        Expect("an alternate code directory without the ad-hoc flag fails",
            Files(("Paneport.iOS",
                Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)), (0x1000, CodeDirectory(flags: 0))))),
            [new Finding(signed, Rules.SignatureNotAdHoc)]);
        const uint LinkerSigned = global::MachO.AdHocFlag | global::MachO.LinkerSignedFlag;
        Expect("a code directory that the linker signed fails",
            Files(("Paneport.iOS",
                Signed((0, CodeDirectory(flags: LinkerSigned)), (5, XmlEntitlements(string.Empty))))),
            [new Finding(signed, Rules.SignatureLinkerSigned)]);
        Expect("a framework without the ad-hoc flag fails",
            Files((Host, Signed((0, CodeDirectory(flags: 0))))),
            [new Finding($"{App}{Host} (code signature)", Rules.SignatureNotAdHoc)]);
    }

    // The strings of a code signature: the bytes of hash values give none, and a hit in any other
    // part still fails and names the blob that it is in.
    private static void CheckSignatureStrings()
    {
        var signed = $"{App}Paneport.iOS (code signature)";
        var plain = Encoding.ASCII.GetBytes(ShortEmail);
        var wide = Encoding.Unicode.GetBytes(ShortEmail);
        byte[] sha256 = [.. HashSlot(32, []), .. HashSlot(32, plain), .. HashSlot(32, wide)];
        byte[] sha1 = [.. HashSlot(20, plain), .. HashSlot(20, wide)];
        var hashed = Signed(
            (0, HashedDirectory(BundleId, 32, HashSlot(32, plain), sha256)),
            (5, XmlEntitlements(string.Empty)),
            (0x1000, HashedDirectory(BundleId, 20, HashSlot(20, plain), sha1)));
        Expect("an address in the bytes of the special and code slots, SHA-256 and SHA-1, passes",
            Files(("Paneport.iOS", hashed)), []);
        Expect("the same in the second slice of a fat file passes",
            Files(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), hashed))), []);
        Expect("the same bytes after the signature fail as the file's",
            Files(("Paneport.iOS", [.. MachO(Entitlements(string.Empty)), .. HashSlot(32, plain)])),
            [new Finding($"{App}Paneport.iOS", "email")]);
        Expect("the content of a CMS blob gives no strings, and fails by itself",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (0x10000, Blob(0xFADE0B01, HashSlot(32, plain)))))),
            [new Finding(signed, Rules.TeamIdentifier)]);

        // The same address in each part that holds text fails, and names that part.
        void named(string name, byte[] executable, string part)
        {
            // A hit gives where its string starts, which is before the address in a line of XML.
            var offset = executable.AsSpan().IndexOf(plain);
            while (offset > 0 && executable[offset - 1] is >= 0x20 and < 0x7F)
            {
                offset--;
            }

            ExpectHit(name, Files(("Paneport.iOS", executable)), signed, "email", ShortEmail, $"byte {offset}, {part}");
        }

        named("an address as a code directory's identifier fails and names it",
            Signed((0, HashedDirectory(ShortEmail, 32, [], HashSlot(32, [])))),
            "in a code directory's identifier");
        named("an address as a code directory's team identifier fails and names it",
            Signed((0, HashedDirectory(BundleId, 32, [], HashSlot(32, []), ShortEmail))),
            "in a code directory's team identifier");
        named("an address in a code directory after its last slot fails",
            Signed((0, [.. Blob(0xFADE0C02, [.. HashedDirectory(BundleId, 32, [], HashSlot(32, []))[8..], 0, .. plain])])),
            "in a code directory");
        named("an address in the requirements fails and names them",
            Signed((0, CodeDirectory()), (2, Blob(0xFADE0C01, [.. Big(0), .. plain]))),
            "in the requirements");
        named("an address in a comment of the entitlements fails and names them",
            Signed((0, CodeDirectory()), (5, XmlEntitlements($"<!-- {ShortEmail} -->"))),
            "in the entitlements");
        named("an address in a blob of another slot fails and names the slot",
            Signed((0, CodeDirectory()), (0x10001, Blob(0xFADE8181, plain))),
            "in the blob of slot 0x10001");
        ExpectHit("an address in a value of the entitlements fails and names them",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(
                $"<key>com.example.contact</key><string>{ShortEmail}</string>"))))),
            signed, "email", ShortEmail, "under the key com.example.contact, in the entitlements");
        ExpectHit("an address in a value of the DER entitlements fails and names them",
            Files(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements(("com.example.contact", ShortEmail)))))),
            signed, "email", ShortEmail, "under the key com.example.contact, in the DER entitlements");

        // A directory or a blob that does not hold together leaves nothing out. The blob after each
        // directory here holds no text part, so that only the checks of the numbers can keep it read.
        var next = Blob(0xFADE8181, HashSlot(56, plain));
        var claiming = Patched(HashedDirectory(BundleId, 32, [], HashSlot(32, [])), (28, uint.MaxValue));
        named("slots that run past their directory hide nothing of the next blob",
            Signed((0, claiming), (0x10001, Blob(0xFADE8181, plain))),
            "in the blob of slot 0x10001");

        // A length that reaches 64 bytes further, with two more slots to fill it: each number then
        // agrees with every other, and only what lies there tells.
        var longer = HashedDirectory(BundleId, 32, [], HashSlot(32, []));
        Patched(longer, (4, (uint)longer.Length + 64), (28, 3));
        named("a directory whose length reaches past the next blob leaves nothing out",
            Signed((0, longer), (0x10001, next)),
            "in a code directory");
        named("a directory whose length reaches past its super blob leaves nothing out",
            Thin([.. SuperBlob((0, longer)), .. HashSlot(64, plain)]),
            "in a code directory");
        var cut = Signed((0, HashedDirectory(BundleId, 32, [], [.. HashSlot(32, plain), .. HashSlot(32, [])])));
        BinaryPrimitives.WriteUInt32LittleEndian(cut.AsSpan(44), BinaryPrimitives.ReadUInt32LittleEndian(cut.AsSpan(44)) - 32);
        named("a directory that reaches past the code signature leaves nothing out", cut, "in a code directory");
        var cms = Blob(0xFADE0B01, [], (uint)(8 + next.Length));
        named("a CMS blob whose length reaches past the next blob leaves nothing out",
            Signed((0, CodeDirectory()), (0x10000, cms), (0x10001, next)),
            "in the CMS blob");

        // Each way in which a directory's own numbers can disagree. Left alone, this one leaves its
        // slot out, as the first cases show.
        byte[] own(byte hashSize = 32) => HashedDirectory(BundleId, hashSize, [], HashSlot(hashSize, plain));
        void read(string name, byte[] directory) => named(name, Signed((0, directory)), "in a code directory");
        read("a hash size of 24 bytes leaves nothing out", own(24));
        read("special slots that reach into the header leave nothing out", Patched(own(), (24, 100)));
        read("code slots that run past the end leave nothing out", Patched(own(), (28, 1000)));
        var beyond = own();
        read("a hash offset beyond the directory leaves nothing out",
            Patched(beyond, (16, (uint)beyond.Length + 32), (24, 2)));
        read("an identifier offset of zero leaves nothing out", Patched(own(), (20, 0)));
        byte[] two() => HashedDirectory(BundleId, 32, [], [.. HashSlot(32, plain), .. HashSlot(32, [])]);
        var amid = two();
        read("an identifier among the slots leaves nothing out", Patched(amid, (20, (uint)amid.Length - 32)));
        var teamed = two();
        read("a team identifier among the slots leaves nothing out", Patched(teamed, (48, (uint)teamed.Length - 32)));
        var inside = HashedDirectory(BundleId, 32, [], [.. HashSlot(32, []), .. HashSlot(32, plain)]);
        read("slots that begin inside the identifier leave nothing out", Patched(inside, (16, 100)));
        var overlapping = Patched(HashedDirectory(ShortEmail, 32, [], HashSlot(32, [])), (16, 88));
        named("slots that begin at the identifier do not hide it",
            Signed((0, overlapping)),
            "in a code directory's identifier");
    }

    // The directory with each given 32-bit field set, in place.
    private static byte[] Patched(byte[] directory, params (int Offset, uint Value)[] fields)
    {
        foreach (var (offset, value) in fields)
        {
            BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(offset), value);
        }

        return directory;
    }

    // The entitlements of --entitlements, and a Mach-O file without a signature.
    private static void CheckEntitlements()
    {
        var options = new ScanOptions { Entitlements = Declared() };
        var main = $"{App}Paneport.iOS (code signature)";
        const string Limit = IncreasedMemoryLimit;
        ExpectDetail(
            "an extra entitlement fails and names its key in both forms",
            SignedFiles(("Paneport.iOS",
                Entitled(Entitlements("<key>get-task-allow</key><true/>"), (Limit, true), ("get-task-allow", true)))),
            options,
            main,
            ["the XML entitlements hold get-task-allow too", "the DER entitlements hold get-task-allow too"],
            []);
        ExpectDetail(
            "a missing entitlement fails and names its key in both forms",
            SignedFiles(("Paneport.iOS", Entitled("<dict/>"))),
            options,
            main,
            [$"the XML entitlements lack {Limit}", $"the DER entitlements lack {Limit}"],
            []);
        ExpectDetail(
            "a different Boolean value fails and shows both values",
            SignedFiles(("Paneport.iOS", Entitled($"<dict><key>{Limit}</key><false/></dict>", (Limit, false)))),
            options,
            main,
            [$"the XML entitlements set {Limit} to false, not true", $"the DER entitlements set {Limit} to false"],
            []);
        ExpectDetail(
            "a value of another type fails without being shown",
            SignedFiles(("Paneport.iOS",
                Entitled($"<dict><key>{Limit}</key><string>yes</string></dict>", (Limit, "yes")))),
            options,
            main,
            [$"the XML entitlements give {Limit} another value", $"the DER entitlements give {Limit} another value"],
            ["yes"]);
        ExpectDetail(
            "DER entitlements that differ from correct XML ones fail",
            SignedFiles(("Paneport.iOS",
                Entitled(Entitlements(string.Empty), (Limit, true), ("com.apple.security.app-sandbox", true)))),
            options,
            main,
            ["the DER entitlements hold com.apple.security.app-sandbox too"],
            ["the XML entitlements"]);
        ExpectDetail(
            "an executable without DER entitlements fails",
            SignedFiles(("Paneport.iOS", Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty))))),
            options,
            main,
            [$"the DER entitlements lack {Limit}"],
            ["the XML entitlements"]);
        ExpectDetail(
            "an executable without XML entitlements fails",
            SignedFiles(("Paneport.iOS", Signed((0, CodeDirectory()), (7, DerEntitlements((Limit, true)))))),
            options,
            main,
            [$"the XML entitlements lack {Limit}"],
            ["the DER entitlements"]);
        ExpectDetail(
            "entitlements on a framework fail",
            Files((Host, MachO(Entitlements(string.Empty)))),
            options,
            $"{App}{Host} (code signature)",
            [$"the XML entitlements hold {Limit} too", $"the DER entitlements hold {Limit} too"],
            []);
        var extended = new ScanOptions { Entitlements = Declared(extended: true) };
        ExpectDetail(
            "--extended-virtual-addressing requires that entitlement",
            SignedFiles(),
            extended,
            main,
            [
                $"the XML entitlements lack {ExtendedVirtualAddressing}",
                $"the DER entitlements lack {ExtendedVirtualAddressing}",
            ],
            []);
        var both = Entitlements($"<key>{ExtendedVirtualAddressing}</key><true/>");
        Expect("--extended-virtual-addressing passes an executable that carries both entitlements",
            SignedFiles(("Paneport.iOS", Entitled(both, (Limit, true), (ExtendedVirtualAddressing, true)))),
            [],
            extended);
        Expect("with --entitlements an unsigned framework fails", Files(),
            [new Finding($"{App}{Host}", Rules.Unsigned)], options);
        Expect("with --entitlements an unsigned executable fails", SignedFiles(("Paneport.iOS", MachO(null))),
            [new Finding($"{App}Paneport.iOS", Rules.Unsigned)], options);
        Expect("with --entitlements a fat file with an unsigned slice fails",
            SignedFiles(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), MachO(null)))),
            [new Finding($"{App}Paneport.iOS", Rules.Unsigned)], options);
        Expect("without --entitlements neither the entitlements nor a missing signature are checked",
            Files(("Paneport.iOS", Entitled("<dict/>"))), []);
        Expect("an entitlement whose key holds an e-mail address fails without the key",
            SignedFiles(("Paneport.iOS", Entitled(Entitlements($"<key>{Email}</key><true/>"), (Limit, true)))),
            [new Finding(main, "email"), new Finding(main, Rules.EntitlementsDiffer)], options);
    }

    // Debug symbols: STABS entries and a __DWARF segment.
    private static void CheckSymbols()
    {
        var executable = $"{App}Paneport.iOS";
        Expect("a STABS entry in the symbol table fails", Files(("Paneport.iOS", WithSymbols([0x0F, 0x64]))),
            [new Finding(executable, Rules.DebugSymbols)]);
        Expect("a symbol table without STABS entries passes",
            Files(("Paneport.iOS", WithSymbols([0x0F, 0x01, 0x1E]))), []);
        Expect("a __DWARF segment fails", Files(("Paneport.iOS", WithSymbols([], "__DWARF"))),
            [new Finding(executable, Rules.DebugSymbols)]);
        Expect("a __TEXT segment passes", Files(("Paneport.iOS", WithSymbols([], "__TEXT"))), []);
        Expect("a STABS entry in a framework fails", Files((Host, WithSymbols([0x24]))),
            [new Finding($"{App}{Host}", Rules.DebugSymbols)]);
        Expect("a symbol table that runs past the file is unreadable",
            Files(("Paneport.iOS", WithSymbols([0x0F], symbols: 0x7FFFFFF0))),
            [new Finding(executable, Rules.UnreadableSignature)]);

        // Strip's marker passes only as the first entry and only with every part as strip writes it.
        Finding[] debug = [new Finding(executable, Rules.DebugSymbols)];
        Expect("strip's marker as the first entry, before global symbols, passes",
            Files(("Paneport.iOS", WithTable([s_stripMarker, new(0x0F, "_main"), new(0x01, "_puts")]))), []);
        Expect("strip's marker alone in a framework passes", Files((Host, WithTable([s_stripMarker]))), []);
        Expect("strip's marker before a debug map fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker, new(0x64, "probe.c")]))), debug);
        Expect("strip's marker after another entry fails",
            Files(("Paneport.iOS", WithTable([new(0x0F, "_main"), s_stripMarker]))), debug);
        Expect("another STABS type with the marker's name and value fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Type = 0x64 }]))), debug);
        Expect("the marker with a section fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Section = 1 }]))), debug);
        Expect("the marker with a description fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Description = 1 }]))), debug);
        Expect("the marker with another value fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Value = 0x05614543 }]))), debug);
        Expect("an N_OPT entry with another name fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Name = "gcc2_compiled." }]))), debug);
        Expect("a longer name that starts with the marker's fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker with { Name = "radr://5614542/" }]))), debug);
        Expect("the marker's name past the end of the strings fails",
            Files(("Paneport.iOS", WithTable([s_stripMarker], stringsSize: 8))), debug);
        Expect("strings of the marker outside the file are unreadable",
            Files(("Paneport.iOS", WithTable([s_stripMarker], strings: 0x7FFFFFF0))),
            [new Finding(executable, Rules.UnreadableSignature)]);

        // The table of function starts holds gaps as ULEB128 numbers, and two gaps of 92 read as two
        // backslashes: with the next bytes they match the UNC path rule, as nine thunks of opengl32 did.
        // The table is left out only when the file's claim holds together; otherwise it is read.
        byte[] gaps = [.. "\\\\X\\llHXX"u8];
        Finding[] path = [new Finding(executable, "local-path")];
        Expect("a table of function starts with gaps that read as a UNC path passes",
            Files(("Paneport.iOS", WithFunctionStarts(gaps))), []);
        Expect("the same table in a framework passes", Files((Host, WithFunctionStarts(gaps))), []);
        Expect("the same table in the second slice of a fat file passes",
            Files(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), WithFunctionStarts(gaps)))), []);
        Expect("the same table in the first slice of a fat file passes",
            Files(("Paneport.iOS", Fat(WithFunctionStarts(gaps), MachO(Entitlements(string.Empty))))), []);
        Expect("the same text in the string table fails",
            Files(("Paneport.iOS", WithFunctionStarts([4, 4, 4, 4], gaps))), path);
        Expect("a table that runs past the end of its slice is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, extra: 4, order: FunctionStartsOrder.Last))), path);
        Expect("a table that starts before __LINKEDIT is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, linkEditSkip: 4))), path);
        Expect("a table that runs past the end of __LINKEDIT is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, linkEditShort: 4, order: FunctionStartsOrder.Last))), path);
        Expect("a table that overlaps the code signature is read",
            Files(("Paneport.iOS",
                WithFunctionStarts(gaps, extra: 4, order: FunctionStartsOrder.BeforeSignature))), path);
        Expect("a table that overlaps the string table is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, [4, 4, 4, 4], extra: 4))), path);
        Expect("a table that lies in the data of another linkedit command is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, otherCommand: 0x80000034))), path);
        Expect("a table that lies in the exports trie is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, otherCommand: 0x80000033))), path);
        Expect("a table after the strings and the code signature passes",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, order: FunctionStartsOrder.Last))), []);
        Expect("a table that lies in the data of the linker optimization hint is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, otherCommand: 0x2E))), path);
        Expect("a table that lies in the data of the atom info is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, otherCommand: 0x36))), path);
        string[] dyldTables = ["rebase info", "binding info", "weak binding info", "lazy binding info", "export info"];
        for (var table = 0; table < dyldTables.Length; table++)
        {
            Expect($"a table that lies in the {dyldTables[table]} of the dyld info is read",
                Files(("Paneport.iOS", WithFunctionStarts(
                    gaps, otherCommand: 0x80000022, otherTable: table, order: FunctionStartsOrder.Last))),
                path);
        }

        Expect("a table that no table of the dyld info and of the dynamic symbol table touches passes",
            Files(("Paneport.iOS", Fat(
                WithFunctionStarts(gaps, otherCommand: 0x80000022, otherTable: -1, order: FunctionStartsOrder.Last),
                WithFunctionStarts(gaps, otherCommand: 0xB, otherTable: -1, order: FunctionStartsOrder.Last)))),
            []);
        Expect("a table that lies in the old dyld info is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, otherCommand: 0x22, order: FunctionStartsOrder.Last))),
            path);
        string[] symbolTables =
            ["table of contents", "module table", "referenced symbols", "indirect symbols", "external relocations",
                "local relocations"];
        for (var table = 0; table < symbolTables.Length; table++)
        {
            Expect($"a table that lies in the {symbolTables[table]} of the dynamic symbol table is read",
                Files(("Paneport.iOS", WithFunctionStarts(
                    gaps, otherCommand: 0xB, otherTable: table, order: FunctionStartsOrder.Last))),
                path);
        }
        Expect("a table that overlaps the entries of the symbol table is read",
            Files(("Paneport.iOS",
                WithFunctionStarts([.. gaps, .. new byte[16]], symbolsInTable: true, order: FunctionStartsOrder.Last))),
            path);
        Expect("a table that runs past the end of the file, in a slice that does too, is read",
            Files(("Paneport.iOS",
                FatPastEnd(WithFunctionStarts(gaps, extra: 32, order: FunctionStartsOrder.Last)))),
            path);
        Expect("a __LINKEDIT segment whose offset and size wrap is no claim",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, wrapSegment: true))), path);
        Expect("a command of another size than 16 is read",
            Files(("Paneport.iOS", WithFunctionStarts(gaps, commandSize: 24))), path);
        Expect("a table that overlaps the string table in a slice of a fat file is read",
            Files(("Paneport.iOS",
                Fat(MachO(Entitlements(string.Empty)), WithFunctionStarts(gaps, [4, 4, 4, 4], extra: 4)))),
            path);
        Expect("a table that runs past its slice in a fat file is read, although the file goes on",
            Files(("Paneport.iOS",
                Fat(
                    WithFunctionStarts(gaps, extra: 4, order: FunctionStartsOrder.Last),
                    MachO(Entitlements(string.Empty))))),
            path);
    }

    // Machine code, in which two instructions beside each other can have the shape of an address: a load
    // of a byte and a shift did in the app of #280. Only a text of 16 characters or more, or one that a zero
    // byte ends, counts there.
    private static void CheckMachineCode()
    {
        const string Program = "wine/aarch64-windows/probe.dll";
        const string Executable = $"{App}Paneport.iOS";
        byte[] instructions = [0xE8, 0x5F, 0x40, 0x39, 0x2E, 0x4F, 0x79, 0xD3];
        var address = Encoding.ASCII.GetBytes(Email);
        byte[] text = [0, .. address, 0];
        Finding[] found = [new Finding(Executable, "email")];
        Finding[] foundInProgram = [new Finding($"{App}{Program}", "email")];
        static byte[] file(uint skip = 0, uint extra = 0, uint segmentShort = 0, params TestSection[] sections) =>
            WithSections(sections, skip, extra, segmentShort);
        const int First = 32 + 72 + SectionHeader + 16;
        static TestSection code(byte[] bytes) => new("__text", bytes, PureInstructions);
        static TestSection data(byte[] bytes) => new("__const", bytes);

        Expect("two instructions with the shape of an address pass",
            Files(("Paneport.iOS", file(sections: [code(instructions)]))), []);
        Expect("the same bytes in symbol stubs pass",
            Files(("Paneport.iOS", file(sections: [new("__stubs", instructions, PureInstructions | 0x8)]))), []);
        Expect("the same bytes in a framework pass", Files((Host, file(sections: [code(instructions)]))), []);
        Expect("the same bytes in the second slice of a fat file pass",
            Files(("Paneport.iOS", Fat(MachO(Entitlements(string.Empty)), file(sections: [code(instructions)])))), []);
        Expect("the same bytes in a section of data fail",
            Files(("Paneport.iOS", file(sections: [code([1, 2, 3, 4]), data(instructions)]))), found);
        Expect("the same bytes in a section with some instructions fail",
            Files(("Paneport.iOS", file(sections: [new("__text", instructions, 0x400)]))), found);
        Expect("the same bytes in a section of strings that is marked as instructions fail",
            Files(("Paneport.iOS", file(sections: [new("__cstring", instructions, PureInstructions | 0x2)]))), found);
        ExpectHit("a whole address in machine code fails, and the hit says where it is",
            Files(("Paneport.iOS", file(sections: [code(text)]))), Executable, "email", Email,
            $"byte {First + 1}, in machine code");
        Expect("an address in 15 characters passes when no zero byte ends it",
            Files(("Paneport.iOS", file(sections: [code([0, .. "tester@ab.co.uk"u8, 1])]))), []);
        Expect("an address in 16 characters fails",
            Files(("Paneport.iOS", file(sections: [code([0, .. "tester@abc.co.uk"u8, 1])]))), found);
        Expect("a short address that a zero byte ends fails",
            Files(("Paneport.iOS", file(sections: [code([1, .. Encoding.ASCII.GetBytes(ShortEmail), 0])]))), found);
        Expect("a short address in UTF-16 passes when only one zero byte ends it",
            Files(("Paneport.iOS", file(sections: [code([1, 1, .. Encoding.Unicode.GetBytes(ShortEmail), 0, 1])]))), []);
        Expect("a short address in UTF-16 that a zero unit ends fails",
            Files(("Paneport.iOS", file(sections: [code([1, 1, .. Encoding.Unicode.GetBytes(ShortEmail), 0, 0])]))), found);
        Expect("a long address in UTF-16 fails",
            Files(("Paneport.iOS", file(sections: [code([1, 1, .. Encoding.Unicode.GetBytes(Email), 1, 1])]))), found);

        // Real files have such sections, which have no bytes, at offset 0 and longer than the way to the code.
        foreach (var type in new uint[] { 0x1, 0xC, 0x12 })
        {
            Expect($"machine code beside a section of type 0x{type:X} that is filled with zeros passes",
                Files(("Paneport.iOS", file(sections: [code(instructions), new("__bss", [], type, 0x100000)]))), []);
        }

        // What the file says of its code counts only where it holds together.
        Expect("machine code that overlaps a section of data is read",
            Files(("Paneport.iOS", file(extra: 1, sections: [code(instructions), data([1, 2, 3, 4])]))), found);
        Expect("machine code that overlaps the load commands is read",
            Files(("Paneport.iOS", file(skip: 4, sections: [code(instructions)]))), found);
        Expect("machine code that runs past the end of its segment is read",
            Files(("Paneport.iOS", file(segmentShort: 1, sections: [code(instructions)]))), found);
        Expect("machine code that runs into the code signature is read",
            Files(("Paneport.iOS", file(extra: 4, sections: [code(instructions)]))), found);
        Expect("machine code that starts before its segment is read",
            Files(("Paneport.iOS", WithSections([code(instructions)], segmentStart: First + 1))), found);
        Expect("machine code that lies in __LINKEDIT is read",
            Files(("Paneport.iOS", WithSections([code(instructions)], linkEdit: true))), found);
        Expect("machine code that is also called the table of function starts is read",
            Files(("Paneport.iOS", WithSections([code(instructions)], functionStarts: true))), found);
        Expect("machine code that is longer than the file is read",
            Files(("Paneport.iOS", file(extra: 0x7FFFFFF0, sections: [code(instructions)]))), found);
        Expect("machine code that runs past the end of its slice is read",
            Files(("Paneport.iOS", FatOfSize(file(sections: [code(instructions)]), First + 7))), found);
        // The code of the first slice is the whole second slice, whose data has the same bytes.
        var inner = file(sections: [code([1, 2, 3, 4]), data(instructions)]);
        Expect("a fat file with two slices that share bytes is unreadable, and is read",
            Files(("Paneport.iOS", Nested(file(sections: [code(inner)]), First, inner.Length))),
            [new Finding(Executable, Rules.UnreadableSignature), .. found]);
        Expect("a segment whose command is too short for its sections is unreadable",
            Files(("Paneport.iOS", WithSections([code(instructions)], count: 2))),
            [new Finding(Executable, Rules.UnreadableSignature), .. found]);

        // The program files of Windows, which hold most of the machine code of a package.
        static byte[] program(int overlap = 0, uint cor = 0, params TestSection[] sections) =>
            WindowsFile(sections, overlap, cor);
        static TestSection windowsCode(byte[] bytes) => new(".text", bytes, 0x60000020);
        static TestSection windowsData(byte[] bytes) => new(".rdata", bytes, 0x40000040);
        Expect("two instructions with the shape of an address pass in a program file of Windows",
            Files((Program, program(sections: [windowsCode(instructions), windowsData([1, 2, 3, 4])]))), []);
        Expect("the same bytes in the data of a program file fail",
            Files((Program, program(sections: [windowsCode([1, 2, 3, 4]), windowsData(instructions)]))), foundInProgram);
        ExpectHit("a whole address in the code of a program file fails, and the hit says where it is",
            Files((Program, program(sections: [windowsCode(text)]))), $"{App}{Program}", "email", Email,
            $"byte {WindowsHeaders + 1}, in machine code");
        Expect("code of a program file that overlaps its data is read",
            Files((Program, program(1, sections: [windowsCode(instructions), windowsData([1, 2, 3, 4])]))), foundInProgram);
        Expect("the same bytes in a section of a program file with code and data fail",
            Files((Program, program(sections: [new(".text", instructions, 0x60000060)]))), foundInProgram);
        Expect("code of a program file that overlaps its headers is read",
            Files((Program, WindowsFile([windowsCode(instructions)], headersSize: WindowsHeaders + 1))), foundInProgram);
        Expect("the bytes of a program file behind the size of its code in memory are read",
            Files((Program, WindowsFile([windowsCode([1, 2, 3, 4, .. instructions])], memorySize: 4))), foundInProgram);
        Expect("code past the end of a program file is read",
            Files((Program, program(1, sections: [windowsCode(instructions)]))), foundInProgram);
        Expect("the code of an assembly that cannot be read as one is read",
            Files((Program, program(cor: 0x2008, sections: [windowsCode(instructions)]))), foundInProgram);
        byte[] broken = program(sections: [windowsCode(instructions)]);
        broken[WindowsHeader] = 0;
        Expect("a program file whose headers cannot be read is read", Files((Program, broken)), foundInProgram);
    }

    // The exclusions of C-0009 section 4, by name.
    // The pictures of an asset catalog are compressed, and bytes among them can have the shape of an
    // address, as seven in the app's first icon did. A text of the catalog itself, such as the name of a
    // picture, ends in a zero byte.
    private static void CheckAssetCatalogs()
    {
        const string Catalog = "Assets.car";
        var plain = Encoding.ASCII.GetBytes(ShortEmail);
        var wide = Encoding.Unicode.GetBytes(ShortEmail);
        static byte[] catalog(params byte[] pictures) => [.. "BOMStore"u8, 0, 0, 0, 1, 0xFF, 0xFE, 0x81, .. pictures];
        Finding[] found = [new Finding($"{App}{Catalog}", "email")];

        Expect("bytes with the shape of an address in an asset catalog pass",
            Files((Catalog, catalog([.. plain, 0x81, 1, 1, .. wide, 0, 1]))), []);
        Expect("the same bytes in a file of another name fail",
            Files(("pictures.bin", catalog([.. plain, 0x81]))), [new Finding($"{App}pictures.bin", "email")]);
        Expect("the same bytes in a file of that name without the mark of a catalog fail",
            Files((Catalog, [0x81, 0xFE, .. plain, 0x81])), found);
        Expect("a short address in an asset catalog that a zero byte ends fails",
            Files((Catalog, catalog([.. plain, 0]))), found);
        Expect("a short address in UTF-16 in an asset catalog that a zero unit ends fails",
            Files((Catalog, catalog([1, .. wide, 0, 0]))), found);
        ExpectHit("a long address in an asset catalog fails, and the hit says where it is",
            Files((Catalog, catalog([.. Encoding.ASCII.GetBytes(Email), 0x81]))),
            $"{App}{Catalog}", "email", Email, "byte 15");
    }

    private static void CheckExclusions()
    {
        (string Path, byte[] Bytes)[] excluded =
        [
            ("wine/x86_64-windows/steamclient64.dll", Pe(marker: false)),
            ("wine/x86_64-windows/SteamClient64.DLL", Pe(marker: true)),
            ("wine/i386-windows/steam_api.dll", Pe(marker: false)),
            ("Frameworks/libsteam_api.dylib", [1, 2, 3, 4]),
            ("wine/i386-windows/tier0_s.dll", Pe(marker: false)),
            ("wine/i386-windows/Steam.exe", Pe(marker: false)),
            ("wine/x86_64-windows/vcruntime140.dll", Pe(marker: false)),
            ("wine/x86_64-windows/D3DCompiler_47.dll", Pe(marker: false)),
            ("wine/x86_64-windows/api-ms-win-crt-runtime-l1-1-0.dll", Pe(marker: false)),
            ("wine/x86_64-windows/xinput1_3.dll", Pe(marker: false)),
            ("redist/VC_redist.x64.exe", [1, 2, 3, 4]),
            ("wine/mono/wine-mono-9.4.0/lib/mono.dll", [1, 2, 3, 4]),
            ("gecko/wine_gecko/xul.dll", [1, 2, 3, 4]),
            ("drive_c/windows/mono/mono-2.0/lib.bin", [1, 2, 3, 4]),
            ("wine/prefix-template/drive_c/Windows/Mono/x.dll", [1, 2, 3, 4]),
            ("Resources/share/wine/mono/a.cab", [1, 2, 3, 4]),
            ("Resources/share/wine/gecko/b.cab", [1, 2, 3, 4]),
            ("wine/x86_64-windows/vcomp140.dll", Pe(marker: false)),
            ("wine/x86_64-windows/mfc140u.dll", Pe(marker: false)),
            ("share/setup.MSI", [1, 2, 3, 4]),
            ("Frameworks/libmetalirconverter.dylib", [1, 2, 3, 4]),
            ("Frameworks/MetalIRConverter.framework/MetalIRConverter", [1, 2, 3, 4]),
        ];
        foreach (var (path, bytes) in excluded)
        {
            Expect($"{path} fails as excluded", Files((path, bytes)),
                [new Finding($"{App}{path}", Rules.ExcludedFile)]);
        }

        Expect("Microsoft runtime names that Wine built, with its builtin marker, pass",
            Files(
                ("wine/x86_64-windows/vcruntime140.dll", Pe(marker: true)),
                ("wine/x86_64-windows/msvcp140.dll", Pe(marker: true)),
                ("wine/x86_64-windows/xinput1_3.dll", Pe(marker: true)),
                ("wine/i386-windows/d3dx9_43.dll", Pe(marker: true))),
            []);
        Expect("a file named like a runtime that is no PE file passes",
            Files(("wine/x86_64-windows/msvcp140.dll", Text("not a module"))), []);
        Expect("names that hold such names after their start pass",
            Files(
                ("Paneport.Steam.dll", Pe(marker: false)),
                ("wine/x86_64-windows/kernel32.dll", Pe(marker: false)),
                ("licenses/my_steam_api_notes.txt", Text("notes")),
                ("licenses/wine-notes.txt", Text("notes")),
                ("licenses/windows/monotype.txt", Text("notes")),
                ("Resources/fonts/mono/a.ttf", Text("notes"))),
            []);
    }

    // The build paths of --build-path.
    private static void CheckBuildPaths()
    {
        var options = new ScanOptions { BuildPaths = [BuildPath] };
        var source = $"{BuildPath}/src/Paneport.Core/Steam.cs";
        ExpectDetail(
            "a build path in UTF-8 fails and names the path",
            Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.UTF8.GetBytes(source)))),
            options,
            $"{App}Paneport.Core.aotdata.arm64",
            [$"holds the build path {BuildPath} in UTF-8, at byte {AotHeader}"],
            ["Steam.cs"],
            Rules.BuildPath);
        ExpectDetail(
            "a build path in UTF-16LE fails and names the path",
            Files(("Paneport.Core.dll", ManagedAssembly(source))),
            options,
            $"{App}Paneport.Core.dll",
            [$"holds the build path {BuildPath} in UTF-16LE, at byte {AssemblyHeader}"],
            ["Steam.cs"],
            Rules.BuildPath);
        Expect("a build path in a text fails", Files(("licenses/NOTES.md", Notes($"Built in {BuildPath}."))),
            [new Finding($"{App}licenses/NOTES.md", Rules.BuildPath)], options);
        Expect("another path passes",
            Files(("Paneport.Core.aotdata.arm64", AotData("/opt/build/other/Paneport/src"u8))), [], options);
    }

    // Whole runs, as the jobs call the tool: the options, --text, the allow-list and its refusals.
    private static void CheckRuns()
    {
        const string Notices = "licenses/THIRD_PARTY_NOTICES.md";
        var allowed = Files((Notices, Notes($"Contact: {Email}")));
        var clean = Files((Notices, Notes("Copyright (c) The Example Authors.")));
        var list = ListOf(EntryOf(Notices, "email", Sha(Email)));
        ExpectRun("the scan without options takes packages as before", ["a.ipa"], new() { ["a.ipa"] = Files() }, 0,
            ["a.ipa: 0 findings."], []);
        ExpectRun("an allowed hit passes", ["--allow-list", "list.json", "a.ipa"],
            new() { ["list.json"] = list, ["a.ipa"] = allowed }, 0,
            ["a.ipa: 0 findings.", "a.ipa: 1 hits excused by list.json."], [": email:", "excused nothing"]);
        ExpectRun("the same text in another file fails", ["--allow-list", "list.json", "a.ipa"],
            new()
            {
                ["list.json"] = list,
                ["a.ipa"] = Files(
                    (Notices, Notes($"Contact: {Email}")), ("licenses/OTHER.md", Notes($"Contact: {Email}"))),
            },
            1, [$"a.ipa: {App}licenses/OTHER.md: email: sha256 {Sha(Email)}"], [$"{App}{Notices}: email"]);
        ExpectRun("an allowed hit in a license text passes, whatever number the text has",
            ["--allow-list", "list.json", "--strict-allow-list", "a.ipa"],
            new()
            {
                ["list.json"] = ListOf(EntryOf("licenses/texts/zlib.txt", "email", Sha(Email))),
                ["a.ipa"] = Files(("licenses/texts/55-zlib.txt", Notes($"Contact: {Email}"))),
            },
            0, ["a.ipa: 1 hits excused by list.json."], [": email:"]);
        ExpectRun("the same text in another license text fails", ["--allow-list", "list.json", "a.ipa"],
            new()
            {
                ["list.json"] = ListOf(EntryOf("licenses/texts/zlib.txt", "email", Sha(Email))),
                ["a.ipa"] = Files(("licenses/texts/55-other-zlib.txt", Notes($"Contact: {Email}"))),
            },
            1, [$"a.ipa: {App}licenses/texts/55-other-zlib.txt: email: sha256 {Sha(Email)}"], []);
        ExpectRun("another text in the allowed file fails", ["--allow-list", "list.json", "a.ipa"],
            new() { ["list.json"] = list, ["a.ipa"] = Files((Notices, Notes($"Contact: {Email}, {OtherEmail}"))) }, 1,
            [$"a.ipa: {App}{Notices}: email: sha256 {Sha(OtherEmail)}"],
            [$"{App}{Notices}: email: sha256 {Sha(Email)}"]);
        ExpectRun("a stale entry is printed, and passes without --strict-allow-list",
            ["--allow-list", "list.json", "a.ipa"],
            new() { ["list.json"] = list, ["a.ipa"] = clean }, 0,
            [$"list.json: the entry for {Notices}, email, sha256 {Sha(Email)} excused nothing"], []);
        ExpectRun("a stale entry fails with --strict-allow-list",
            ["--allow-list", "list.json", "--strict-allow-list", "a.ipa"],
            new() { ["list.json"] = list, ["a.ipa"] = clean }, 1, ["excused nothing"], []);
        ExpectRun("an entry whose file was not scanned is not judged",
            ["--allow-list", "list.json", "--strict-allow-list", "a.ipa"],
            new() { ["list.json"] = ListOf(EntryOf("licenses/MISSING.md", "email", Sha(Email))), ["a.ipa"] = clean }, 0,
            [], ["excused nothing"]);
        ExpectRun("an entry that one of two packages uses is not stale",
            ["--allow-list", "list.json", "--strict-allow-list", "main.ipa", "test.ipa"],
            new() { ["list.json"] = list, ["main.ipa"] = allowed, ["test.ipa"] = clean }, 0,
            ["main.ipa: 1 hits excused"], ["excused nothing"]);
        ExpectRun("a hit in a --text file names the file, its line and its heading", ["--text", "notes.md"],
            new() { ["notes.md"] = Notes($"Contact: {Email}") }, 1,
            [$"notes.md: email: sha256 {Sha(Email)}, line 5, below \"## Planted\""], []);
        ExpectRun("an allowed hit in a --text file passes", ["--allow-list", "list.json", "--text", "notes.md"],
            new()
            {
                ["list.json"] = ListOf(EntryOf("notes.md", "email", Sha(Email))),
                ["notes.md"] = Notes($"Contact: {Email}"),
            },
            0, ["notes.md: 1 hits excused"], []);
        ExpectRun("a build path in a --text file fails", ["--build-path", BuildPath, "--text", "notes.md"],
            new() { ["notes.md"] = Notes($"Built in {BuildPath}.") }, 1,
            [$"notes.md: build-path: holds the build path {BuildPath} in UTF-8"], []);
        ExpectRun("a --text file that cannot be read makes the run exit with 2", ["--text", "missing.md"], new(), 2,
            [], []);
        ExpectRun(
            "a build path is never excused, while the local path in it is",
            ["--allow-list", "list.json", "--build-path", "/Users/fixture/work/Paneport", "a.ipa"],
            new()
            {
                ["list.json"] = ListOf(EntryOf("Paneport.Core.aotdata.arm64", "local-path", Sha("/Users/fixture"))),
                ["a.ipa"] = Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.UTF8.GetBytes(LocalPath)))),
            },
            1,
            ["build-path: holds the build path /Users/fixture/work/Paneport in UTF-8", "a.ipa: 1 hits excused"],
            [": local-path:", "obj/Release"],
            leaks: false);

        // NuGet's packages folder and the SDK's lie below the same home folder as the build agent's paths that
        // the allow-list excuses in the executables, so each is a build path of its own.
        string[] buildPaths =
        [
            "--allow-list", "list.json", "--build-path", "/Users/fixture/work/Paneport",
            "--build-path", "/Users/fixture/.nuget/packages", "--build-path", "/Users/fixture/.dotnet", "a.ipa",
        ];
        Dictionary<string, byte[]> executable(string path) => new()
        {
            ["list.json"] = ListOf(EntryOf("Paneport.Core.aotdata.arm64", "local-path", Sha("/Users/fixture"))),
            ["a.ipa"] = Files(("Paneport.Core.aotdata.arm64", AotData(Encoding.UTF8.GetBytes(path)))),
        };
        ExpectRun("a path in NuGet's folder fails although the list excuses its home folder", buildPaths,
            executable("/Users/fixture/.nuget/packages/sample/1.0.0/a.c"), 1,
            ["build-path: holds the build path /Users/fixture/.nuget/packages in UTF-8", "a.ipa: 1 hits excused"],
            [": local-path:", "sample/1.0.0"],
            leaks: false);
        ExpectRun("a path in the SDK's folder fails although the list excuses its home folder", buildPaths,
            executable("/Users/fixture/.dotnet/packs/sample/a.c"), 1,
            ["build-path: holds the build path /Users/fixture/.dotnet in UTF-8", "a.ipa: 1 hits excused"],
            [": local-path:", "packs/sample"],
            leaks: false);
        ExpectRun("a path elsewhere below the excused home folder stays excused", buildPaths,
            executable("/Users/fixture/work/1/s/a.c"), 0,
            ["a.ipa: 0 findings.", "a.ipa: 1 hits excused"],
            ["build-path", ": local-path:"]);
        var entitlements = Xml(Entitlements(string.Empty));
        ExpectRun("--entitlements reads Entitlements.plist and a clean package passes",
            ["--entitlements", "Entitlements.plist", "a.ipa"],
            new() { ["Entitlements.plist"] = entitlements, ["a.ipa"] = SignedFiles() }, 0, ["a.ipa: 0 findings."], []);
        ExpectRun("--extended-virtual-addressing adds that entitlement to the declared ones",
            ["--entitlements", "Entitlements.plist", "--extended-virtual-addressing", "a.ipa"],
            new() { ["Entitlements.plist"] = entitlements, ["a.ipa"] = SignedFiles() }, 1,
            [$"entitlements-differ: the XML entitlements lack {ExtendedVirtualAddressing}"], []);

        var sha256 = Sha(Email);
        string[] malformed =
        [
            "{",
            "[]",
            """{ "format": 1, "entries": [], "note": "x" }""",
            """{ "entries": [] }""",
            """{ "format": 2, "entries": [] }""",
            """{ "format": "1", "entries": [] }""",
            """{ "format": 1 }""",
            """{ "format": 1, "entries": {} }""",
            """{ "format": 1, "entries": [ 1 ] }""",
            """{ "format": 1, "format": 1, "entries": [] }""",
            ListText($$"""{ "file": "a.md", "rule": "email", "sha256": "{{sha256}}", "reason": "T.", "note": "x" }"""),
            ListText($$"""{ "file": "a.md", "rule": "email", "sha256": "{{sha256}}" }"""),
            ListText($$"""{ "rule": "email", "sha256": "{{sha256}}", "reason": "Test." }"""),
            ListText($$"""{ "file": "a.md", "rule": "email", "sha256": "{{sha256}}", "reason": " " }"""),
            ListText($$"""{ "file": "", "rule": "email", "sha256": "{{sha256}}", "reason": "Test." }"""),
            ListText($$"""{ "file": 1, "rule": "email", "sha256": "{{sha256}}", "reason": "Test." }"""),
            ListText($$"""{ "file": "a", "file": "b", "rule": "email", "sha256": "{{sha256}}", "reason": "T." }"""),
            ListText(EntryOf("licenses/texts/55-zlib.txt", "email", sha256)),
            ListText(EntryOf($"{App}a.md", "email", sha256)),
            ListText(EntryOf("a.md", "email", sha256.ToUpperInvariant())),
            ListText(EntryOf("a.md", "email", sha256[..63])),
            ListText(EntryOf("a.md", "email", $"{sha256[..63]}g")),
            ListText(EntryOf("a.md", Rules.ProvisioningProfile, sha256)),
            ListText(EntryOf("a.md", Rules.BuildPath, sha256)),
            ListText(EntryOf("a.md", Rules.SignatureNotAdHoc, sha256)),
            ListText(EntryOf("a.md", Rules.ExcludedFile, sha256)),
            ListText(EntryOf("a.md", Rules.DebugSymbols, sha256)),
            ListText(EntryOf("a.md", "steam-id", sha256)),
            ListText(EntryOf("a.md", "no-such-rule", sha256)),
            ListText(EntryOf("a.md", "email", sha256), EntryOf("a.md", "email", sha256)),
        ];
        foreach (var json in malformed)
        {
            ExpectRun($"the allow-list {json} is refused", ["--allow-list", "list.json", "a.ipa"],
                new() { ["list.json"] = Text(json), ["a.ipa"] = Files() }, 2, [], ["a.ipa:"]);
        }

        ExpectRun("an allow-list that does not exist makes the run exit with 2",
            ["--allow-list", "missing.json", "a.ipa"], new() { ["a.ipa"] = Files() }, 2, [], ["a.ipa:"]);
        ExpectRun("an entitlements file that is not a property list makes the run exit with 2",
            ["--entitlements", "Entitlements.plist", "a.ipa"],
            new() { ["Entitlements.plist"] = Text("<dict>"), ["a.ipa"] = Files() }, 2, [], ["a.ipa:"]);
        ExpectRun("an entitlements file without a dictionary makes the run exit with 2",
            ["--entitlements", "Entitlements.plist", "a.ipa"],
            new() { ["Entitlements.plist"] = Xml("<array/>"), ["a.ipa"] = Files() }, 2, [], ["a.ipa:"]);
        string[][] usages =
        [
            [],
            ["--strict", "a.ipa"],
            ["--strict-allow-list", "a.ipa"],
            ["--extended-virtual-addressing", "a.ipa"],
            ["--allow-list", "list.json", "--allow-list", "list.json", "a.ipa"],
            ["--text"],
            ["--text", "--strict-allow-list", "a.ipa"],
            ["--build-path", " ", "a.ipa"],
            ["--self-test", "a.ipa"],
        ];
        foreach (var arguments in usages)
        {
            ExpectRun($"the arguments [{string.Join(' ', arguments)}] are refused", arguments,
                new() { ["list.json"] = ListOf(), ["a.ipa"] = Files() }, 2, [], ["a.ipa:"]);
        }
    }

    // Real signatures, made on macOS: clang links a small program, whose linker signature fails;
    // codesign signs it ad hoc with the declared entitlements, which passes, and a copy without
    // entitlements, which passes as a framework; a copy without a signature fails with
    // --entitlements; and a program linked with debug information fails, as does its dSYM file.
    private static void CheckRealSignatures()
    {
        string[] names =
        [
            "a real linker signature fails as the linker's",
            "a real ad-hoc signature with exactly the declared entitlements passes, beside a framework without any",
            "a real file without a signature fails with --entitlements",
            "a real program linked with debug information fails",
            "a real dSYM file fails",
            "a real program that Apple's strip leaves with its marker passes",
            "the hash slots of a real linker signature and of a real codesign one are left out",
            "the table of function starts of a real dylib, which holds many small functions, is left out",
        ];
        if (!OperatingSystem.IsMacOS())
        {
            foreach (var name in names)
            {
                Skip(name, "clang and codesign run only on macOS");
            }

            return;
        }

        var folder = Directory.CreateTempSubdirectory("scan-package-");
        try
        {
            string file(string name) => Path.Combine(folder.FullName, name);
            byte[] read(string name) => File.ReadAllBytes(file(name));
            File.WriteAllText(file("probe.c"), "int main(void) { return 0; }\n");
            // A call through a stub gives the program an indirect symbol, so that strip writes its
            // marker once it has removed the local symbols.
            File.WriteAllText(file("calls.c"), "#include <stdio.h>\nint main(void) { return puts(\"probe\") < 0; }\n");
            // Several small functions, so that the table of function starts holds many gaps.
            File.WriteAllText(
                file("lib.c"),
                string.Concat(Enumerable.Range(0, 12).Select(n => $"int f{n}(int x) {{ return x * {n + 2}; }}\n")));
            File.WriteAllBytes(file("Entitlements.plist"), Xml(Entitlements(string.Empty)));
            if (!Tool("xcrun", "clang", "-arch", "arm64", "-o", file("Probe"), file("probe.c"))
                || !Tool("xcrun", "clang", "-arch", "arm64", "-g", "-o", file("Debug"), file("probe.c"))
                || !Tool("xcrun", "clang", "-arch", "arm64", "-o", file("Calls"), file("calls.c"))
                || !Tool("xcrun", "clang", "-arch", "arm64", "-dynamiclib", "-o", file("Lib"), file("lib.c")))
            {
                foreach (var name in names)
                {
                    Fail(name, "clang could not link the programs");
                }

                return;
            }

            ExpectSome(names[0], Real(read("Probe")), null, $"{RealApp}Probe (code signature)",
                Rules.SignatureLinkerSigned);
            var linked = read("Probe");
            File.Copy(file("Probe"), file("Framework"));
            File.Copy(file("Probe"), file("Unsigned"));
            string[] sign =
                ["--force", "--sign", "-", "--entitlements", file("Entitlements.plist"), "--generate-entitlement-der"];
            if (!Tool("codesign", [.. sign, file("Probe")])
                || !Tool("codesign", "--force", "--sign", "-", file("Framework"))
                || !Tool("codesign", "--remove-signature", file("Unsigned"))
                || !Tool("xcrun", "dsymutil", file("Debug"), "-o", file("Debug.dSYM"))
                || !Tool("xcrun", "strip", "-S", "-x", file("Calls"))
                || !Tool("codesign", "--force", "--sign", "-", file("Calls"))
                || !Tool("codesign", "--remove-signature", file("Lib")))
            {
                foreach (var name in names[1..])
                {
                    Fail(name, "codesign, dsymutil or strip failed");
                }

                return;
            }

            const string Framework = "Frameworks/Probe.framework/Probe";
            const string Dwarf = "Probe.dSYM/Contents/Resources/DWARF/Probe";
            var options = new ScanOptions { Entitlements = Declared() };
            Expect(names[1], Real(read("Probe"), (Framework, read("Framework"))), [], options);
            Expect(names[2], Real(read("Probe"), (Framework, read("Unsigned"))),
                [new Finding($"{RealApp}{Framework}", Rules.Unsigned)], options);
            ExpectSome(names[3], Real(read("Debug")), null, $"{RealApp}Probe", Rules.DebugSymbols);
            ExpectSome(names[4], Real(read("Probe"), (Dwarf, read("Debug.dSYM/Contents/Resources/DWARF/Debug"))), null,
                $"{RealApp}{Dwarf}", Rules.DebugSymbols);
            var stripped = read("Calls");
            if (stripped.AsSpan().IndexOf("radr://5614542\0"u8) < 0)
            {
                Fail(names[5], "strip left no marker in the program");
            }
            else
            {
                Expect(names[5], Real(stripped), []);
            }

            // The checks of a code directory's layout must hold of what the real tools write, or the
            // strings would read the hashes again. Both signatures are ad hoc, with an empty CMS
            // blob, so every byte that is left out belongs to a hash slot.
            static int leftOut(byte[] binary)
            {
                var signature = new Signature(binary.Length);
                global::MachO.ReadSignatures(binary, signature);
                return binary.Length - signature.Map.Pieces(binary.Length).Sum(piece => piece.End - piece.Start);
            }

            var (byLinker, byCodesign) = (leftOut(linked), leftOut(read("Probe")));
            Check(names[6], byLinker >= 32 && byCodesign >= 32, $"{byLinker} and {byCodesign} bytes left out");

            // The table that LC_FUNCTION_STARTS names is all that a dylib without a signature leaves out.
            var lib = read("Lib");
            var tableSize = 0L;
            var commandAt = 32;
            for (var command = 0U; command < BinaryPrimitives.ReadUInt32LittleEndian(lib.AsSpan(16)); command++)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(lib.AsSpan(commandAt)) == 0x26)
                {
                    tableSize = BinaryPrimitives.ReadUInt32LittleEndian(lib.AsSpan(commandAt + 12));
                }

                commandAt += (int)BinaryPrimitives.ReadUInt32LittleEndian(lib.AsSpan(commandAt + 4));
            }

            var left = leftOut(lib);
            Check(names[7], tableSize > 0 && left == tableSize, $"{left} bytes left of a table of {tableSize}");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // A hit of the rule in the entry, with the SHA-256 of the given text and the given place.
    private static void ExpectHit(string name, byte[] package, string entry, string rule, string text, string where)
    {
        var report = Scanner.Scan(new MemoryStream(package));
        var hit = report.Findings.FirstOrDefault(finding => finding.Entry == entry && finding.Rule == rule);
        Check(name, hit is not null && hit.Sha256 == Sha(text) && hit.Where == where && Leaks(report).Count == 0,
            hit is null ? "no such hit" : $"sha256 {hit.Sha256}, {hit.Where}");
    }

    // Exactly one finding, of the rule in the entry, whose detail shows each given text and none of
    // the others.
    private static void ExpectDetail(
        string name,
        byte[] package,
        ScanOptions options,
        string entry,
        string[] shows,
        string[] lacks,
        string rule = Rules.EntitlementsDiffer)
    {
        var report = Scanner.Scan(new MemoryStream(package), options);
        var pairs = Pairs(report.Findings);
        var detail = report.Findings.FirstOrDefault(finding => finding.Entry == entry && finding.Rule == rule)?.Detail
            ?? string.Empty;
        Check(name,
            pairs.SequenceEqual([(entry, rule)])
                && shows.All(text => detail.Contains(text, StringComparison.Ordinal))
                && !lacks.Any(text => detail.Contains(text, StringComparison.Ordinal))
                && Leaks(report).Count == 0,
            $"found [{string.Join(", ", pairs)}], detail [{detail}]");
    }

    // A finding of the rule in the entry among any others.
    private static void ExpectSome(string name, byte[] package, ScanOptions? options, string entry, string rule)
    {
        var report = Scanner.Scan(new MemoryStream(package), options);
        Check(name, report.Findings.Any(finding => finding.Entry == entry && finding.Rule == rule),
            $"found [{string.Join(", ", Pairs(report.Findings))}]");
    }

    // A run of the command line over files in memory: its exit code, and the texts that its output
    // shows and lacks. Unless told otherwise, no line of it may show a planted value.
    private static void ExpectRun(
        string name,
        string[] arguments,
        Dictionary<string, byte[]> files,
        int exit,
        string[] shows,
        string[] lacks,
        bool leaks = true)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        int result;
        try
        {
            result = Cli.Run(
                arguments,
                path => files.TryGetValue(path, out var bytes)
                    ? new MemoryStream(bytes)
                    : throw new FileNotFoundException($"{path} does not exist"),
                output,
                error);
        }
        catch (Exception exception)
        {
            Fail(name, $"the run threw {exception.GetType().Name}");
            return;
        }

        var text = output.ToString();
        var shown = $"{text}{error}";
        Check(name,
            result == exit
                && shows.All(part => text.Contains(part, StringComparison.Ordinal))
                && !lacks.Any(part => text.Contains(part, StringComparison.Ordinal))
                && (!leaks || !s_planted.Any(value => shown.Contains(value, StringComparison.Ordinal))),
            $"exit {result}, output [{text.Trim()}], errors [{error.ToString().Trim()}]");
    }

    private static void Check(string name, bool passed, string detail)
    {
        if (passed)
        {
            Pass(name);
        }
        else
        {
            Fail(name, detail);
        }
    }

    // Runs a tool of the system, such as clang or codesign, and tells whether it succeeded.
    private static bool Tool(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            var errors = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            _ = errors.Result;
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    // Each planted value with its rule, a line that holds it with its label, and a key and value
    // of a property list that hold it.
    private static (string Rule, string Line, string Key, string Value)[] Planted() =>
    [
        ("udid", $"Device: {s_udid}", "Device", s_udid),
        ("ecid", $"ECID: {s_ecid}", "UniqueChipID", s_ecid),
        ("serial-number", $"Serial Number: {Serial}", "SerialNumber", Serial),
        (Rules.TeamIdentifier, $"Team ID: {Team}", "TeamIdentifier", Team),
        ("email", $"Contact: {Email}", "Contact", Email),
        ("local-path", $"Built in {LocalPath}", "Path", LocalPath),
    ];

    private static Dictionary<string, object> Declared(bool extended = false)
    {
        var declared = new Dictionary<string, object>(StringComparer.Ordinal) { [IncreasedMemoryLimit] = true };
        if (extended)
        {
            declared[ExtendedVirtualAddressing] = true;
        }

        return declared;
    }

    private static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // An entry of the allow-list, as JSON.
    private static string EntryOf(string file, string rule, string sha256) =>
        $$"""{ "file": "{{file}}", "rule": "{{rule}}", "sha256": "{{sha256}}", "reason": "Synthetic." }""";

    // An allow-list of the given entries, as JSON.
    private static string ListText(params string[] entries) =>
        $"{{ \"format\": 1, \"entries\": [ {string.Join(", ", entries)} ] }}";

    // The same, as the bytes of a file.
    private static byte[] ListOf(params string[] entries) => Text(ListText(entries));

    // The files of a clean app, with the given files added, replaced or, for null, removed, as a
    // package.
    private static byte[] Files(params (string Name, byte[]? Bytes)[] changes) => Files(CompressionLevel.Optimal, changes);

    // The same, as a package whose entries have the given compression.
    private static byte[] Files(CompressionLevel compression, params (string Name, byte[]? Bytes)[] changes)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["Info.plist"] = Xml(InfoBody(string.Empty)),
            ["Paneport.iOS"] = MachO(Entitlements(string.Empty)),
            ["Frameworks/paneport_host.framework/paneport_host"] = MachO(null),
            ["Frameworks/paneport_host.framework/Info.plist"] = BinaryPlist(new Dictionary<string, object>
            {
                ["CFBundleIdentifier"] = BundleId + ".host",
                ["CFBundleSupportedPlatforms"] = new List<object> { "iPhoneOS" },
                ["UIRequiresFullScreen"] = true,
            }),
            ["_CodeSignature/CodeResources"] = Xml("<dict><key>files</key><dict/></dict>"),
        };
        foreach (var (name, bytes) in changes)
        {
            if (bytes is null)
            {
                files.Remove(name);
            }
            else
            {
                files[name] = bytes;
            }
        }

        return Package(compression, [.. files.Select(file => (App + file.Key, file.Value))]);
    }

    // A package of the given entries, by their full names.
    private static byte[] Package(params (string Name, byte[] Bytes)[] entries) => Package(CompressionLevel.Optimal, entries);

    private static byte[] Package(CompressionLevel compression, params (string Name, byte[] Bytes)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                using var entry = archive.CreateEntry(name, compression).Open();
                entry.Write(bytes);
            }
        }

        return stream.ToArray();
    }

    private static string InfoBody(string extra) =>
        $"<dict><key>CFBundleIdentifier</key><string>{BundleId}</string><key>CFBundleDisplayName</key><string>Paneport</string>"
            + $"<key>CFBundleExecutable</key><string>Paneport.iOS</string>{extra}</dict>";

    private static string Entitlements(string extra) =>
        $"<dict><key>com.apple.developer.kernel.increased-memory-limit</key><true/>{extra}</dict>";

    private static byte[] Xml(string body) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + $"<plist version=\"1.0\">{body}</plist>\n");

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    // A Markdown file whose fifth line, below the heading "## Planted", is the given one.
    private static byte[] Notes(string line) => Text($"# Notes\n\n## Planted\n\n{line}\n");

    // Ahead-of-time data that holds the given text as a string after a binary header of 24 bytes.
    private static byte[] AotData(ReadOnlySpan<byte> text) =>
        [0x4D, 0x41, 0x4F, 0x54, 1, 0, 0, 0, 0xFF, 0xFE, 0, 0x10, .. new byte[AotHeader - 12], .. text, 0, 0xFF, 0, 1];

    // A managed assembly that holds the given text in UTF-16LE, as its literals are, after a PE
    // header of 256 bytes.
    private static byte[] ManagedAssembly(string text) =>
        [.. "MZ"u8, .. new byte[AssemblyHeader - 2], .. Encoding.Unicode.GetBytes(text), 0, 0];

    // A managed assembly as a compiler writes one, with a method whose body loads a literal and
    // returns, a second one that only returns, one field with data, a resource, a debug entry and the
    // given text at the given place. In the code, the text
    // follows the return, where it lies in the method's body without being reached. More rows and
    // blobs may be added.
    private static byte[] RealAssembly(string text, Place place, Action<MetadataBuilder>? more = null)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var literal = place == Place.Literal ? text : "Copyright (c) The Example Authors.";
        var code = place == Place.Code ? bytes : [];
        var metadata = new MetadataBuilder();
        if (place == Place.Name)
        {
            metadata.GetOrAddString(text);
        }

        if (place == Place.Blob)
        {
            metadata.GetOrAddBlob(bytes);
        }

        var resources = new BlobBuilder();
        var resource = place == Place.Resource ? bytes : Encoding.UTF8.GetBytes("Probe resource");
        resources.WriteInt32(resource.Length);
        resources.WriteBytes(resource);
        metadata.AddManifestResource(ManifestResourceAttributes.Public, metadata.GetOrAddString("Probe.txt"), default, 0);

        var fieldData = new BlobBuilder();
        fieldData.WriteBytes(place == Place.FieldData ? bytes : [1, 2, 3, 4, 5, 6, 7, 8]);
        var debug = new DebugDirectoryBuilder();
        debug.AddCodeViewEntry(
            place == Place.Debug ? text : "Probe.pdb",
            new BlobContentId(new Guid(0x5A1E_0003, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), 1),
            0x0100);

        metadata.AddModule(0, metadata.GetOrAddString("Probe.dll"), metadata.GetOrAddGuid(new Guid(0x5A1E_0001, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("Probe"), new Version(1, 0, 0, 0), default, default, 0, AssemblyHashAlgorithm.None);
        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(0, returnType => returnType.Void(), _ => { });
        var instructions = new BlobBuilder();
        instructions.WriteByte(0x72);
        instructions.WriteInt32(MetadataTokens.GetToken(metadata.GetOrAddUserString(literal)));
        instructions.WriteByte(0x26);
        instructions.WriteByte(0x2A);
        instructions.WriteBytes(code);
        var bodies = new MethodBodyStreamEncoder(new BlobBuilder());
        var body = bodies.AddMethodBody(new InstructionEncoder(instructions));
        var other = new BlobBuilder();
        other.WriteByte(0x2A);
        var otherBody = bodies.AddMethodBody(new InstructionEncoder(other));
        metadata.AddTypeDefinition(
            default,
            default,
            metadata.GetOrAddString("<Module>"),
            default,
            MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
        var fieldType = new BlobBuilder();
        new BlobEncoder(fieldType).Field().Type().Int64();
        var field = metadata.AddFieldDefinition(
            FieldAttributes.Assembly | FieldAttributes.Static | FieldAttributes.HasFieldRVA,
            metadata.GetOrAddString("Data"),
            metadata.GetOrAddBlob(fieldType));
        metadata.AddFieldRelativeVirtualAddress(field, 0);
        metadata.AddMethodDefinition(
            MethodAttributes.Public | MethodAttributes.Static,
            MethodImplAttributes.IL,
            metadata.GetOrAddString("Run"),
            metadata.GetOrAddBlob(signature),
            body,
            MetadataTokens.ParameterHandle(1));
        metadata.AddMethodDefinition(
            MethodAttributes.Public | MethodAttributes.Static,
            MethodImplAttributes.IL,
            metadata.GetOrAddString("Other"),
            metadata.GetOrAddBlob(signature),
            otherBody,
            MetadataTokens.ParameterHandle(1));
        more?.Invoke(metadata);
        var image = new BlobBuilder();
        new ManagedPEBuilder(
            PEHeaderBuilder.CreateLibraryHeader(),
            new MetadataRootBuilder(metadata),
            bodies.Builder,
            mappedFieldData: fieldData,
            managedResources: resources,
            debugDirectoryBuilder: debug,
            deterministicIdProvider: content => new BlobContentId(new Guid(0x5A1E_0002, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), 1)).Serialize(image);
        return image.ToArray();
    }

    // A real assembly with an address in the code of its first method, whose second method's body is
    // claimed where the target says: there the claim does not hold, and every byte must be read. The
    // byte there is made a tiny method header first, as the reader would otherwise refuse the body by
    // throwing, which reads the file whole too and so tests nothing. A body that runs past its
    // section is the exception: System.Reflection.Metadata refuses it by throwing before the scan's
    // own check, which a file cannot reach, so that case shows only the outcome. The user strings
    // lie inside the metadata, as every heap does, so that case meets both of those guards; the
    // resources and the debug data show the guard of the parts that hold text alone, and the
    // metadata's first byte shows the guard of the metadata alone.
    private static byte[] Misplaced(Target target)
    {
        var image = RealAssembly($"Contact: {Email}", Place.Code);
        long offset;
        long methods;
        int methodRow;
        long sectionEnd = 0;
        IReadOnlyList<SectionHeader> sections;
        using (var pe = new PEReader(new MemoryStream(image, writable: false), PEStreamOptions.PrefetchEntireImage))
        {
            var headers = pe.PEHeaders;
            var reader = pe.GetMetadataReader();
            var metadata = headers.MetadataStartOffset;
            sections = headers.SectionHeaders;
            long section(int address) =>
                sections.Where(s => address >= s.VirtualAddress && address - s.VirtualAddress < s.SizeOfRawData)
                    .Select(s => (long)s.PointerToRawData + address - s.VirtualAddress)
                    .First();
            var first = reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(1)).RelativeVirtualAddress;
            var text = sections.First(s => first >= s.VirtualAddress && first - s.VirtualAddress < s.SizeOfRawData);
            sectionEnd = text.PointerToRawData + (long)text.SizeOfRawData;
            offset = target switch
            {
                Target.UserStrings => metadata + reader.GetHeapMetadataOffset(HeapIndex.UserString) + 1,
                Target.Resources => section(headers.CorHeader!.ResourcesDirectory.RelativeVirtualAddress) + 1,
                Target.Debug => pe.ReadDebugDirectory()[0].DataPointer + 1,
                Target.Metadata => metadata,
                Target.FieldData => section(reader.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle(1)).GetRelativeVirtualAddress()),
                _ => sectionEnd - 1,
            };
            methods = metadata + reader.GetTableMetadataOffset(TableIndex.MethodDef);
            methodRow = reader.GetTableRowSize(TableIndex.MethodDef);
        }

        // Metadata starts with "BSJB", and B (0x42) is a tiny header already; 0xFE claims 63 bytes.
        if (target != Target.Metadata)
        {
            image[offset] = target == Target.PastSection ? (byte)0xFE : (byte)0x0A;
        }

        var holder = sections.First(s => offset >= s.PointerToRawData && offset < s.PointerToRawData + (long)s.SizeOfRawData);
        BinaryPrimitives.WriteInt32LittleEndian(
            image.AsSpan((int)(methods + methodRow)),
            (int)(offset - holder.PointerToRawData + holder.VirtualAddress));
        return image;
    }

    // Where Misplaced claims the second method's body.
    private enum Target
    {
        UserStrings,
        Resources,
        Debug,
        Metadata,
        FieldData,
        PastSection,
    }

    // Where RealAssembly puts its text.
    private enum Place
    {
        Literal,
        Code,
        Name,
        Blob,
        Resource,
        FieldData,
        Debug,
    }

    // A PE module, with or without the marker that winebuild --builtin writes after the DOS header.
    private static byte[] Pe(bool marker)
    {
        var bytes = new byte[0x80];
        "MZ"u8.CopyTo(bytes);
        if (marker)
        {
            "Wine builtin DLL"u8.CopyTo(bytes.AsSpan(0x40));
        }

        return bytes;
    }

    // A clean app with what a real bundle holds besides: the notices, a binary Info.plist, a compat/
    // snapshot with a device model identifier, a commit hash and a SHA-256 value, an assembly and
    // ahead-of-time data with harmless strings, and every Mach-O file signed ad hoc, the executable
    // with exactly the declared entitlements.
    private static byte[] CleanPackage() => SignedFiles(
        ("Info.plist", BinaryPlist(new Dictionary<string, object>
        {
            ["CFBundleIdentifier"] = BundleId,
            ["CFBundleDisplayName"] = "Paneport",
            ["CFBundleExecutable"] = "Paneport.iOS",
            ["CFBundleShortVersionString"] = "0.1.0",
            ["UIRequiredDeviceCapabilities"] = new List<object> { "arm64" },
        })),
        ("licenses/THIRD_PARTY_NOTICES.md",
            Text("# Third-party notices\n\n## Avalonia\n\nCopyright (c) The Avalonia Project.\n\n"
                + "Permission is hereby granted, free of charge, to any person obtaining a copy of this software.\n")),
        ("compat/steam/440.json",
            Text($"{{ \"appId\": 440, \"device\": \"iPhone18,1\", \"commit\": \"{Hex(40, 3)}\", "
                + $"\"exeSha256\": [\"{Hex(64, 4)}\"] }}\n")),
        ("Paneport.Core.dll", ManagedAssembly("https://example.com/home/tester/page")),
        ("Paneport.Core.aotdata.arm64",
            AotData("System.Private.CoreLib io.github.recelilious.paneport.host 1.2.3.4"u8)));

    // The files of a clean app whose framework is signed ad hoc too, without entitlements, as the
    // jobs sign it, with the given files added, replaced or removed.
    private static byte[] SignedFiles(params (string Name, byte[]? Bytes)[] changes) =>
        Files(
        [
            (Host, Signed((0, CodeDirectory()), (2, Requirements()), (0x1000, CodeDirectory()), (0x10000, Cms()))),
            .. changes,
        ]);

    // An executable signed ad hoc with the given XML dictionary of entitlements and the given DER ones.
    private static byte[] Entitled(string dictionary, params (string Key, object Value)[] der) =>
        Signed(
            (0, CodeDirectory()),
            (2, Requirements()),
            (5, Blob(0xFADE7171, Xml(dictionary))),
            (7, DerEntitlements(der)),
            (0x1000, CodeDirectory()),
            (0x10000, Cms()));

    // The CMS blob of an ad-hoc signature: its header alone.
    private static byte[] Cms() => Blob(0xFADE0B01, []);

    // A thin 64-bit Mach-O file signed ad hoc, whose LC_SYMTAB holds nlist_64 entries of the given
    // types, after the load commands or at the given offset, and, with a segment name, with an
    // LC_SEGMENT_64 of that segment.
    private static byte[] WithSymbols(byte[] types, string? segment = null, uint? symbols = null) =>
        WithTable([.. types.Select(type => new Symbol(type))], segment, symbols);

    // The same with whole entries, whose names follow them in the strings, which LC_SYMTAB gives with
    // their own offset and size or with the given ones. The strings start with the empty name and are
    // padded to a multiple of 4 bytes.
    private static byte[] WithTable(
        Symbol[] entries, string? segment = null, uint? symbols = null, uint? strings = null, uint? stringsSize = null)
    {
        const int Header = 32;
        const int SymbolTableCommand = 24;
        const int SegmentCommand = 72;
        const int SignatureCommand = 16;
        var superBlob = SuperBlob(AdHoc(Entitlements(string.Empty)));
        var commands = SymbolTableCommand + (segment is null ? 0 : SegmentCommand) + SignatureCommand;
        var table = Header + commands;
        var names = new List<byte> { 0 };
        var nlist = new byte[entries.Length * 16];
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = nlist.AsSpan(index * 16, 16);
            if (entries[index].Name.Length > 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(entry, (uint)names.Count);
                names.AddRange(Encoding.ASCII.GetBytes(entries[index].Name));
                names.Add(0);
            }

            entry[4] = entries[index].Type;
            entry[5] = entries[index].Section;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], entries[index].Description);
            BinaryPrimitives.WriteUInt64LittleEndian(entry[8..], entries[index].Value);
        }

        while (names.Count % 4 != 0)
        {
            names.Add(0);
        }

        var at = table + nlist.Length;
        var signature = at + names.Count;
        var segmentName = Encoding.ASCII.GetBytes((segment ?? string.Empty).PadRight(16, '\0'));
        byte[] segmentCommand = segment is null
            ? []
            : [.. Little(0x19, SegmentCommand), .. segmentName, .. new byte[48]];
        return Concat(
        [
            Little(0xFEEDFACF, 0x0100000C, 0, 2, segment is null ? 2U : 3U, (uint)commands, 0, 0),
            Little(0x2, SymbolTableCommand, symbols ?? (uint)table, (uint)entries.Length, strings ?? (uint)at,
                stringsSize ?? (uint)names.Count),
            segmentCommand,
            Little(0x1D, SignatureCommand, (uint)signature, (uint)superBlob.Length),
            nlist,
            names.ToArray(),
            superBlob,
        ]);
    }

    // Where the table of function starts lies among the data after the load commands.
    private enum FunctionStartsOrder
    {
        // The table, the strings of the symbol table, then the code signature.
        Default,

        // The strings, the code signature, then the table, at the end of the file.
        Last,

        // The table, the code signature, then the strings.
        BeforeSignature,
    }

    // A thin 64-bit Mach-O file signed ad hoc, with load commands for a __LINKEDIT segment, a symbol
    // table, an LC_FUNCTION_STARTS command of the given size and an LC_CODE_SIGNATURE. The symbol table
    // has no entries and its strings hold the given bytes after their empty name; with symbolsInTable it
    // has one entry, in the last 16 bytes of the table, which must hold zeros there. The command names
    // the given table, with extra more bytes than it holds, in the given order; __LINKEDIT starts
    // linkEditSkip bytes after the first data, or ends linkEditShort bytes before its end, or past it
    // by extra. With otherCommand, a command of that number names the table as its data: a 16-byte one in
    // its only table, the dyld info and the dynamic symbol table in the table of the given index, which
    // starts three entries before the table and ends with the entry that holds its last byte.
    private static byte[] WithFunctionStarts(
        byte[] table,
        byte[]? names = null,
        uint extra = 0,
        uint linkEditSkip = 0,
        uint linkEditShort = 0,
        uint commandSize = 16,
        uint otherCommand = 0,
        int otherTable = 0,
        bool wrapSegment = false,
        bool symbolsInTable = false,
        FunctionStartsOrder order = FunctionStartsOrder.Default)
    {
        const int Header = 32;
        const int SegmentCommand = 72;
        const int SymbolTableCommand = 24;
        const int SignatureCommand = 16;
        var superBlob = SuperBlob(AdHoc(Entitlements(string.Empty)));
        var strings = new List<byte> { 0 };
        strings.AddRange(names ?? []);
        while (strings.Count % 4 != 0)
        {
            strings.Add(0);
        }

        // The dyld info and the dynamic symbol table are longer commands, whose tables are at other bytes.
        var otherSize = otherCommand switch { 0 => 0, 0x22 or 0x80000022 => 48, 0xB => 80, _ => SignatureCommand };
        var commands = SegmentCommand + SymbolTableCommand + (int)commandSize + SignatureCommand + otherSize;
        var data = Header + commands;
        var (tableAt, stringsAt, signatureAt) = order switch
        {
            FunctionStartsOrder.Last =>
                (data + strings.Count + superBlob.Length, data, data + strings.Count),
            FunctionStartsOrder.BeforeSignature =>
                (data, data + table.Length + superBlob.Length, data + table.Length),
            _ => (data, data + table.Length, data + table.Length + strings.Count),
        };
        var end = Math.Max(tableAt + table.Length, signatureAt + superBlob.Length);
        end = Math.Max(end, stringsAt + strings.Count);
        var segment = new byte[SegmentCommand];
        Little(0x19, SegmentCommand).CopyTo(segment, 0);
        Encoding.ASCII.GetBytes("__LINKEDIT").CopyTo(segment, 8);
        BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(40), (ulong)(data + linkEditSkip));
        var linkEditSize = end - data - linkEditSkip + extra - linkEditShort;
        BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(48), (ulong)linkEditSize);
        if (wrapSegment)
        {
            // Offset and size whose sum wraps to a range around zero when read as signed numbers.
            BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(40), 0xC000000000000000);
            BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(48), 0x8000000000000001);
        }

        return Concat(
        [
            Little(0xFEEDFACF, 0x0100000C, 0, 2, otherCommand == 0 ? 4u : 5u, (uint)commands, 0, 0),
            segment,
            Little(0x2, SymbolTableCommand, symbolsInTable ? (uint)(tableAt + table.Length - 16) : 0,
                symbolsInTable ? 1u : 0u, (uint)stringsAt, (uint)strings.Count),
            Little(0x26, commandSize, (uint)tableAt, (uint)(table.Length + extra)),
            new byte[commandSize - 16],
            .. otherCommand == 0
                ? Array.Empty<byte[]>()
                : [OtherCommand(otherCommand, otherSize, tableAt, table.Length, otherTable)],
            Little(0x1D, SignatureCommand, (uint)signatureAt, (uint)superBlob.Length),
            .. order switch
            {
                FunctionStartsOrder.Last => new[] { strings.ToArray(), superBlob, table },
                FunctionStartsOrder.BeforeSignature => new[] { table, superBlob, strings.ToArray() },
                _ => new[] { table, strings.ToArray(), superBlob },
            },
        ]);
    }

    // The mark of a section that holds instructions alone, with the one of some instructions that the linker
    // sets beside it, and the bytes of a section's header in a Mach-O file.
    private const uint PureInstructions = 0x80000400;
    private const int SectionHeader = 80;

    // Where the headers of a test file of Windows start after the DOS header, and where its sections do.
    private const int WindowsHeader = 0x40;
    private const int WindowsHeaders = 0x200;

    // A section of a test file: its name, its bytes, its flags, and with a size one that has no bytes in the
    // file, whose offset is 0.
    private readonly record struct TestSection(string Name, byte[] Bytes, uint Flags = 0, ulong? Size = null);

    // A thin 64-bit Mach-O file signed ad hoc, with a __TEXT segment that starts with the file and holds the
    // given sections one after another behind the load commands. The first section's header claims skip bytes
    // before its own and extra bytes behind them, the segment starts at the given byte and ends segmentShort
    // bytes early, and with a count the command claims that many sections. With linkEdit, a __LINKEDIT
    // segment holds all sections, and with functionStarts, LC_FUNCTION_STARTS names all of them.
    private static byte[] WithSections(
        TestSection[] sections, uint skip = 0, uint extra = 0, uint segmentShort = 0, uint? count = null,
        uint segmentStart = 0, bool linkEdit = false, bool functionStarts = false)
    {
        const int Header = 32;
        const int SignatureCommand = 16;
        var superBlob = SuperBlob(AdHoc(Entitlements(string.Empty)));
        var segment = new byte[72 + (sections.Length * SectionHeader)];
        var other = new byte[linkEdit ? 72 : functionStarts ? 16 : 0];
        var first = Header + segment.Length + SignatureCommand + other.Length;
        var at = first;
        Little(0x19, (uint)segment.Length).CopyTo(segment, 0);
        Encoding.ASCII.GetBytes("__TEXT").CopyTo(segment, 8);
        for (var index = 0; index < sections.Length; index++)
        {
            var header = segment.AsSpan(72 + (index * SectionHeader), SectionHeader);
            var (before, behind) = index == 0 ? (skip, extra) : (0U, 0U);
            Encoding.ASCII.GetBytes(sections[index].Name).CopyTo(header);
            Encoding.ASCII.GetBytes("__TEXT").CopyTo(header[16..]);
            BinaryPrimitives.WriteUInt64LittleEndian(
                header[40..], sections[index].Size ?? (ulong)sections[index].Bytes.Length + before + behind);
            BinaryPrimitives.WriteUInt32LittleEndian(header[48..], sections[index].Size is null ? (uint)at - before : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(header[64..], sections[index].Flags);
            at += sections[index].Bytes.Length;
        }

        // The segment also covers what the first section claims behind the sections, so that one case tests
        // one claim.
        BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(40), segmentStart);
        BinaryPrimitives.WriteUInt64LittleEndian(segment.AsSpan(48), (ulong)at + extra - segmentShort - segmentStart);
        BinaryPrimitives.WriteUInt32LittleEndian(segment.AsSpan(64), count ?? (uint)sections.Length);
        if (linkEdit)
        {
            Little(0x19, 72).CopyTo(other, 0);
            Encoding.ASCII.GetBytes("__LINKEDIT").CopyTo(other, 8);
            BinaryPrimitives.WriteUInt64LittleEndian(other.AsSpan(40), (ulong)first);
            BinaryPrimitives.WriteUInt64LittleEndian(other.AsSpan(48), (ulong)(at - first));
        }
        else if (functionStarts)
        {
            Little(0x26, 16, (uint)first, (uint)(at - first)).CopyTo(other, 0);
        }

        var commands = segment.Length + SignatureCommand + other.Length;
        return Concat(
        [
            Little(0xFEEDFACF, 0x0100000C, 0, 2, other.Length == 0 ? 2U : 3U, (uint)commands, 0, 0),
            segment,
            Little(0x1D, SignatureCommand, (uint)at, (uint)superBlob.Length),
            other,
            .. sections.Select(section => section.Bytes),
            superBlob,
        ]);
    }

    // A fat file of one slice, which its header says to have the given size.
    private static byte[] FatOfSize(byte[] slice, uint size)
    {
        var file = Fat(slice);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8 + 12), size);
        return file;
    }

    // A fat file of two slices, of which the second is the part of the first at the given offset.
    private static byte[] Nested(byte[] slice, int offset, int size)
    {
        var file = Fat(slice, []);
        var start = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(8 + 8));
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8 + 20 + 8), start + (uint)offset);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8 + 20 + 12), (uint)size);
        return file;
    }

    // A PE32+ file for arm64 with the given sections one after another behind its headers. The first section
    // claims overlap bytes more than it has, and with a memorySize that size in memory. With cor, the header
    // names a CLI header at that address, which makes the file an assembly.
    private static byte[] WindowsFile(
        TestSection[] sections, int overlap = 0, uint cor = 0, uint headersSize = WindowsHeaders, uint? memorySize = null)
    {
        const int OptionalHeader = 240;
        const int Header = 40;
        var headers = new byte[WindowsHeaders];
        "MZ"u8.CopyTo(headers);
        BinaryPrimitives.WriteUInt32LittleEndian(headers.AsSpan(0x3C), WindowsHeader);
        "PE\0\0"u8.CopyTo(headers.AsSpan(WindowsHeader));
        var file = headers.AsSpan(WindowsHeader + 4);
        BinaryPrimitives.WriteUInt16LittleEndian(file, 0xAA64);
        BinaryPrimitives.WriteUInt16LittleEndian(file[2..], (ushort)sections.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(file[16..], OptionalHeader);
        BinaryPrimitives.WriteUInt16LittleEndian(file[18..], 0x2022);
        var optional = file[20..];
        BinaryPrimitives.WriteUInt16LittleEndian(optional, 0x20B);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[32..], 0x1000);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[36..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[56..], 0x1000 * (uint)(sections.Length + 1));
        BinaryPrimitives.WriteUInt32LittleEndian(optional[60..], headersSize);
        BinaryPrimitives.WriteUInt16LittleEndian(optional[68..], 3);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[108..], 16);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[(112 + (14 * 8))..], cor);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[(116 + (14 * 8))..], cor == 0 ? 0U : 72U);
        var at = WindowsHeaders;
        for (var index = 0; index < sections.Length; index++)
        {
            var header = optional[(OptionalHeader + (index * Header))..];
            var size = (uint)(sections[index].Bytes.Length + (index == 0 ? overlap : 0));
            Encoding.ASCII.GetBytes(sections[index].Name).CopyTo(header);
            BinaryPrimitives.WriteUInt32LittleEndian(header[8..], index == 0 ? memorySize ?? size : size);
            BinaryPrimitives.WriteUInt32LittleEndian(header[12..], 0x1000 * (uint)(index + 1));
            BinaryPrimitives.WriteUInt32LittleEndian(header[16..], size);
            BinaryPrimitives.WriteUInt32LittleEndian(header[20..], (uint)at);
            BinaryPrimitives.WriteUInt32LittleEndian(header[36..], sections[index].Flags);
            at += sections[index].Bytes.Length;
        }

        return Concat([headers, .. sections.Select(section => section.Bytes)]);
    }

    // An entry of a symbol table as nlist_64 holds it: its type, the name that the strings hold for
    // it, its section, its description and its value.
    private readonly record struct Symbol(
        byte Type, string Name = "", byte Section = 0, ushort Description = 0, ulong Value = 0);

    // A package of a real app: an Info.plist that names Probe as the executable, the executable and
    // the given other files.
    private static byte[] Real(byte[] executable, params (string Name, byte[] Bytes)[] others) =>
        Package(
        [
            ($"{RealApp}Info.plist", Xml("<dict><key>CFBundleExecutable</key><string>Probe</string></dict>")),
            ($"{RealApp}Probe", executable),
            .. others.Select(other => ($"{RealApp}{other.Name}", other.Bytes)),
        ]);

    // A thin 64-bit Mach-O file signed ad hoc with the given entitlements, as eng/mac/sign-adhoc.sh
    // signs the app, or with null an unsigned one. With a team, its first code directory names it,
    // as an Apple identity's signature does.
    private static byte[] MachO(string? entitlementsBody, string? team = null) =>
        entitlementsBody is null ? Thin() : Signed(AdHoc(entitlementsBody, team));

    // The blobs of an ad-hoc signature as codesign writes it: a code directory in slot 0 and one in
    // slot 0x1000, an empty set of requirements, the entitlements in XML and in DER, and a CMS blob
    // that is its header alone.
    private static (uint Slot, byte[] Blob)[] AdHoc(string entitlementsBody, string? team = null) =>
    [
        (0, CodeDirectory(team)),
        (2, Requirements()),
        (5, Blob(0xFADE7171, Xml(entitlementsBody))),
        (7, DerEntitlements(("com.apple.developer.kernel.increased-memory-limit", true))),
        (0x1000, CodeDirectory()),
        (0x10000, Blob(0xFADE0B01, [])),
    ];

    // A thin 64-bit Mach-O file signed with one super blob of the given blobs.
    private static byte[] Signed(params (uint Slot, byte[] Blob)[] blobs) => Thin(SuperBlob(blobs));

    // A thin 64-bit Mach-O header with an LC_CODE_SIGNATURE command for each given super blob, which
    // follow the load commands; with none, an unsigned binary.
    private static byte[] Thin(params byte[][] superBlobs)
    {
        const int Header = 32;
        const int Command = 16;
        var commands = new List<uint>();
        var offset = Header + (superBlobs.Length * Command);
        foreach (var superBlob in superBlobs)
        {
            commands.AddRange([0x1D, Command, (uint)offset, (uint)superBlob.Length]);
            offset += superBlob.Length;
        }

        return Concat(
        [
            Little(0xFEEDFACF, 0x0100000C, 0, 2, (uint)superBlobs.Length, (uint)(superBlobs.Length * Command), 0, 0),
            Little([.. commands]),
            .. superBlobs,
        ]);
    }

    // The given parts end to end, each copied once, so that the large texts of the self-test
    // take little memory to build.
    private static byte[] Concat(IReadOnlyList<byte[]> parts)
    {
        var bytes = new byte[parts.Sum(part => part.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(bytes, offset);
            offset += part.Length;
        }

        return bytes;
    }

    // A super blob whose index names each blob under its slot, in the given order.
    private static byte[] SuperBlob(params (uint Slot, byte[] Blob)[] blobs)
    {
        var index = new List<uint>();
        var offset = 12 + (blobs.Length * 8);
        foreach (var (slot, blob) in blobs)
        {
            index.AddRange([slot, (uint)offset]);
            offset += blob.Length;
        }

        return Concat([Big(0xFADE0CC0, (uint)offset, (uint)blobs.Length), Big([.. index]), .. blobs.Select(blob => blob.Blob)]);
    }

    // A code directory of the given version and flags: without a team, or naming the team after its
    // fields, at byte 88, with that offset at byte 48. The flags are the ad-hoc flag alone unless
    // given, also with a team, so that each rule shows by itself.
    private static byte[] CodeDirectory(
        string? team = null, uint version = 0x20400, uint flags = global::MachO.AdHocFlag)
    {
        const int Fields = 88;
        byte[] teamBytes = team is null ? [] : [.. Encoding.ASCII.GetBytes(team), 0];
        var directory = new byte[Fields + teamBytes.Length];
        Big(0xFADE0C02, (uint)directory.Length, version, flags).CopyTo(directory, 0);
        if (team is not null)
        {
            BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(48), Fields);
        }

        teamBytes.CopyTo(directory, Fields);
        return directory;
    }

    // An ad-hoc code directory of version 0x20400 as codesign lays one out: its fields, the
    // identifier, the team identifier if given, and the hash slots, the special ones before
    // hashOffset.
    private static byte[] HashedDirectory(string identifier, byte hashSize, byte[] special, byte[] code, string? team = null)
    {
        const int Fields = 88;
        byte[] identifierBytes = [.. Encoding.ASCII.GetBytes(identifier), 0];
        byte[] teamBytes = team is null ? [] : [.. Encoding.ASCII.GetBytes(team), 0];
        var teamOffset = Fields + identifierBytes.Length;
        var hashOffset = teamOffset + teamBytes.Length + special.Length;
        byte[] directory =
            [.. new byte[Fields], .. identifierBytes, .. teamBytes, .. special, .. code];
        Big(0xFADE0C02, (uint)directory.Length, 0x20400, global::MachO.AdHocFlag, (uint)hashOffset, Fields,
            (uint)(special.Length / hashSize), (uint)(code.Length / hashSize)).CopyTo(directory, 0);
        directory[36] = hashSize;
        if (team is not null)
        {
            BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(48), (uint)teamOffset);
        }

        return directory;
    }

    // A hash of the given size that holds the given bytes among bytes that end every string.
    private static byte[] HashSlot(int size, byte[] holds)
    {
        var slot = Enumerable.Repeat((byte)0x9C, size).ToArray();
        holds.CopyTo(slot, 2);
        return slot;
    }

    // An empty set of requirements, as an ad-hoc signature holds.
    private static byte[] Requirements() => Blob(0xFADE0C01, Big(0));

    // The XML entitlements blob of the clean app, with the given keys added.
    private static byte[] XmlEntitlements(string extra) => Blob(0xFADE7171, Xml(Entitlements(extra)));

    // Entitlements in the DER form that codesign writes beside the XML form.
    private static byte[] DerEntitlements(params (string Key, object Value)[] entries) => Blob(0xFADE7172, DerOf(entries));

    // Launch constraints, which are DER too.
    private static byte[] LaunchConstraint(params (string Key, object Value)[] entries) => Blob(0xFADE8181, DerOf(entries));

    // The DER that codesign writes for a dictionary: a version and the dictionary, whose values are
    // Booleans, integers, texts, arrays and dictionaries.
    private static byte[] DerOf((string Key, object Value)[] entries) => Tlv(0x70, Tlv(0x02, [1]), DerDictionary(entries));

    private static byte[] DerDictionary((string Key, object Value)[] entries) =>
        Tlv(0xB0, [.. entries.Select(entry => Tlv(0x30, Tlv(0x0C, Encoding.UTF8.GetBytes(entry.Key)), DerValue(entry.Value)))]);

    private static byte[] DerValue(object value) => value switch
    {
        bool flag => Tlv(0x01, [flag ? (byte)0xFF : (byte)0]),
        int number => Tlv(0x02, [(byte)number]),
        string text => Tlv(0x0C, Encoding.UTF8.GetBytes(text)),
        ValueTuple<string, object>[] entries => DerDictionary(entries),
        object[] items => Tlv(0x30, [.. items.Select(DerValue)]),
        _ => throw new ArgumentException("The self-test writes no such value.", nameof(value)),
    };

    // An element of DER: its tag, its length and its content, the given parts in turn.
    private static byte[] Tlv(byte tag, params byte[][] parts)
    {
        var size = parts.Sum(part => part.Length);
        byte[] length = size switch
        {
            < 0x80 => [(byte)size],
            < 0x100 => [0x81, (byte)size],
            < 0x10000 => [0x82, (byte)(size >> 8), (byte)size],
            _ => [0x84, .. Big((uint)size)],
        };
        return Concat([[tag], length, .. parts]);
    }

    // An array nested the given number of levels, with a Boolean at its bottom.
    private static object Nested(int depth) => depth == 0 ? true : new object[] { Nested(depth - 1) };

    // A package whose one entry holds 256 MiB and one byte of zeros, which compress to little.
    private static byte[] Huge()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry($"{App}Huge.bin", CompressionLevel.Fastest).Open();
            var zeros = new byte[1 << 20];
            for (var left = Scanner.MaxEntryBytes + 1; left > 0; left -= zeros.Length)
            {
                entry.Write(zeros, 0, (int)Math.Min(left, zeros.Length));
            }
        }

        return stream.ToArray();
    }

    // A thin 64-bit Mach-O file whose two LC_CODE_SIGNATURE commands name one super blob.
    private static byte[] TwiceNamed(byte[] superBlob)
    {
        const uint Start = 32 + (2 * 16);
        return
        [
            .. Little(0xFEEDFACF, 0x0100000C, 0, 2, 2, 2 * 16, 0, 0),
            .. Little(0x1D, 16, Start, (uint)superBlob.Length),
            .. Little(0x1D, 16, Start, (uint)superBlob.Length),
            .. superBlob,
        ];
    }

    // A super blob whose given number of index entries all name one blob, under one slot.
    private static byte[] OneBlobNamed(uint slot, byte[] blob, int entries)
    {
        var header = (uint)(12 + (entries * 8));
        return
        [
            .. Big(0xFADE0CC0, header + (uint)blob.Length, (uint)entries),
            .. Enumerable.Range(0, entries).SelectMany(_ => Big(slot, header)),
            .. blob,
        ];
    }

    // A blob of a code signature: its magic, its length, which a given value replaces, and its
    // content.
    private static byte[] Blob(uint magic, byte[] content, uint? length = null) =>
        Concat([Big(magic, length ?? (uint)(8 + content.Length)), content]);

    // A fat file of the given arm64 slices, each at a 16-byte boundary after the header.
    private static byte[] Fat(params byte[][] slices)
    {
        static int align(int offset) => (offset + 15) & ~15;
        var header = new List<uint> { 0xCAFEBABE, (uint)slices.Length };
        var starts = new List<int>();
        var end = align(8 + (slices.Length * 20));
        foreach (var slice in slices)
        {
            header.AddRange([0x0100000C, 0, (uint)end, (uint)slice.Length, 4]);
            starts.Add(end);
            end = align(end + slice.Length);
        }

        var file = new byte[end];
        Big([.. header]).CopyTo(file, 0);
        for (var index = 0; index < slices.Length; index++)
        {
            slices[index].CopyTo(file, starts[index]);
        }

        return file;
    }

    // A load command with the given number and size that names the bytes at the given offset and of the
    // given length: for the dyld info and the dynamic symbol table in the table of the given index, from
    // three entries before them to the entry that holds their last byte, so that a count or an entry size
    // that is too small leaves them out, and for any other in its only table. Every other table of it is
    // empty, and with a negative index, so is the whole command.
    private static byte[] OtherCommand(uint id, int size, int offset, int length, int table)
    {
        const int Before = 3;
        var command = new byte[size];
        BinaryPrimitives.WriteUInt32LittleEndian(command, id);
        BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(4), (uint)size);
        // The offsets in the command and the bytes of an entry, written out here, so that a wrong size in the
        // scan is not repeated by the file that checks it.
        (int At, int Entry)[] tables = id switch
        {
            0x22 or 0x80000022 => [(8, 1), (16, 1), (24, 1), (32, 1), (40, 1)],
            0xB => [(32, 8), (40, 56), (48, 4), (56, 4), (64, 8), (72, 8)],
            _ => [],
        };
        if (tables.Length == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(8), (uint)offset);
            BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(12), (uint)length);
            return command;
        }

        if (table < 0)
        {
            return command;
        }

        var (at, entry) = tables[table];
        BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(at), (uint)(offset - (Before * entry)));
        var count = Before + ((length + entry - 1) / entry);
        BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(at + 4), (uint)count);
        return command;
    }

    // A fat file of the given slices whose last slice has a size that runs 64 bytes past the end of
    // the file.
    private static byte[] FatPastEnd(params byte[][] slices)
    {
        var file = Fat(slices);
        var size = 8 + ((slices.Length - 1) * 20) + 12;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(size), (uint)slices[^1].Length + 64);
        return file;
    }

    // A signed binary whose index puts its code directory at 0x7FFFFFFE. The super blob of Signed
    // follows the header and its one load command, at byte 48, so the offset of its first blob is
    // at byte 64.
    private static byte[] FarCodeDirectory()
    {
        var bytes = Signed((0, CodeDirectory()), (5, XmlEntitlements(string.Empty)));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(64), 0x7FFFFFFE - 48);
        return bytes;
    }

    private static byte[] Big(params uint[] words)
    {
        var bytes = new byte[words.Length * 4];
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(index * 4), words[index]);
        }

        return bytes;
    }

    private static byte[] Little(params uint[] words)
    {
        var bytes = new byte[words.Length * 4];
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * 4), words[index]);
        }

        return bytes;
    }

    // A bplist00 file of the given object bytes at offset 8, with offsets of four bytes, one-byte
    // references and a trailer that claims the given number of objects.
    private static byte[] RawBinaryPlist(byte[] objectBytes, ulong count)
    {
        var file = new List<byte>("bplist00"u8.ToArray());
        file.AddRange(objectBytes);
        var table = file.Count;
        file.AddRange([0, 0, 0, 8]);
        var trailer = new byte[32];
        trailer[6] = 4;
        trailer[7] = 1;
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(8), count);
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(24), (ulong)table);
        file.AddRange(trailer);
        return [.. file];
    }

    // A well-formed bplist00 file of the given number of arrays, each holding two references to
    // the next, and a Boolean last, after the given number of zero bytes. Read without sharing, it
    // would be 2^depth objects.
    private static byte[] SharedReferencePlist(int depth, int padding = 0) =>
        RawPlist(padding, [.. Enumerable.Range(1, depth).Select(next => new byte[] { 0xA2, (byte)next, (byte)next }), [0x09]]);

    // A bplist00 file of the given objects, the first of them the top, after the given number of
    // zero bytes, with offsets of four bytes and one-byte references.
    private static byte[] RawPlist(int padding, params byte[][] objects)
    {
        var file = new List<byte>(40 + padding + objects.Sum(item => item.Length) + (objects.Length * 4));
        file.AddRange("bplist00"u8.ToArray());
        file.AddRange(new byte[padding]);
        var offsets = new List<uint>();
        foreach (var item in objects)
        {
            offsets.Add((uint)file.Count);
            file.AddRange(item);
        }

        var table = file.Count;
        file.AddRange(Big([.. offsets]));
        var trailer = new byte[32];
        trailer[6] = 4;
        trailer[7] = 1;
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(8), (ulong)objects.Length);
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(24), (ulong)table);
        file.AddRange(trailer);
        return [.. file];
    }

    // An array object of the given number of one-byte references, all to one object.
    private static byte[] ArrayOf(int count, byte reference) => [.. Marker(0xA0, count), .. Enumerable.Repeat(reference, count)];

    // An ASCII text object.
    private static byte[] Ascii(string text) => Concat([Marker(0x50, text.Length), Encoding.ASCII.GetBytes(text)]);

    // A bplist00 file with one-byte references and offsets of four bytes, for dictionaries,
    // lists, ASCII texts, Booleans and integers of eight bytes.
    private static byte[] BinaryPlist(Dictionary<string, object> top)
    {
        var objects = new List<byte[]>();
        int add(object value)
        {
            switch (value)
            {
                case bool flag:
                    objects.Add([(byte)(flag ? 0x09 : 0x08)]);
                    return objects.Count - 1;
                case long number:
                    var integer = new byte[9];
                    integer[0] = 0x13;
                    BinaryPrimitives.WriteInt64BigEndian(integer.AsSpan(1), number);
                    objects.Add(integer);
                    return objects.Count - 1;
                case string text:
                    var ascii = Encoding.ASCII.GetBytes(text);
                    objects.Add([.. Marker(0x50, ascii.Length), .. ascii]);
                    return objects.Count - 1;
                case List<object> list:
                    var items = list.Select(add).ToList();
                    objects.Add([.. Marker(0xA0, items.Count), .. items.Select(item => (byte)item)]);
                    return objects.Count - 1;
                case Dictionary<string, object> dictionary:
                    var keys = dictionary.Keys.Select(key => add(key)).ToList();
                    var values = dictionary.Values.Select(add).ToList();
                    objects.Add([.. Marker(0xD0, keys.Count), .. keys.Select(key => (byte)key), .. values.Select(item => (byte)item)]);
                    return objects.Count - 1;
                default:
                    throw new ArgumentException("The self-test writes no such value.", nameof(value));
            }
        }

        var root = add(top);
        var file = new List<byte>("bplist00"u8.ToArray());
        var offsets = new List<int>();
        foreach (var item in objects)
        {
            offsets.Add(file.Count);
            file.AddRange(item);
        }

        var table = file.Count;
        foreach (var offset in offsets)
        {
            var buffer = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(buffer, offset);
            file.AddRange(buffer);
        }

        var trailer = new byte[32];
        trailer[6] = 4;
        trailer[7] = 1;
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(8), (ulong)objects.Count);
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(16), (ulong)root);
        BinaryPrimitives.WriteUInt64BigEndian(trailer.AsSpan(24), (ulong)table);
        file.AddRange(trailer);
        return [.. file];
    }

    // Made-up hex digits, the same for a seed in every run.
    private static string Hex(int length, int seed)
    {
        var digits = new StringBuilder(length);
        var state = (uint)seed;
        for (var index = 0; index < length; index++)
        {
            state = (state * 1664525) + 1013904223;
            digits.Append("0123456789abcdef"[(int)(state >> 24) % 16]);
        }

        return digits.ToString();
    }

    // An object's marker: its type with a length below 15, or with 15 and the length as an integer
    // object of one, two or four bytes.
    private static byte[] Marker(int type, int length) => length switch
    {
        < 15 => [(byte)(type | length)],
        < 0x100 => [(byte)(type | 0xF), 0x10, (byte)length],
        < 0x10000 => [(byte)(type | 0xF), 0x11, (byte)(length >> 8), (byte)length],
        _ => [(byte)(type | 0xF), 0x12, .. Big((uint)length)],
    };

    // The package with one 32-bit field of the central directory header of the app's Info.plist
    // replaced. A header of the central directory is the signature PK\1\2, ..., the method at byte 10,
    // the compressed size at byte 20, the uncompressed size at byte 24, the name's length at byte 28
    // and the name at byte 46.
    private static byte[] HeaderField(byte[] package, int field, uint value)
    {
        var name = Encoding.ASCII.GetBytes($"{App}Info.plist");
        for (var offset = 0; offset + 46 + name.Length <= package.Length; offset++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(offset)) == 0x02014B50
                && BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(offset + 28)) == name.Length
                && package.AsSpan(offset + 46).StartsWith(name))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan(offset + field), value);
                return package;
            }
        }

        throw new InvalidOperationException("The package holds no such entry.");
    }

    // The package with the uncompressed size that its central directory gives the app's Info.plist
    // replaced.
    private static byte[] DeclaredSize(byte[] package, uint size) => HeaderField(package, 24, size);

    // The package with the compressed size that its central directory gives the app's Info.plist
    // replaced.
    private static byte[] CompressedSize(byte[] package, uint size) => HeaderField(package, 20, size);

    // The package with a comment on its end record, which follows the record and may hold anything.
    // The end record is the signature PK\5\6, ..., its comment's length at byte 20 and the comment.
    private static byte[] WithComment(byte[] package, byte[] comment)
    {
        var end = package.Length - 22;
        if (BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(end)) != 0x06054B50)
        {
            throw new InvalidOperationException("The package's end record has a comment already.");
        }

        var result = new byte[package.Length + comment.Length];
        package.CopyTo(result, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(end + 20), (ushort)comment.Length);
        comment.CopyTo(result, package.Length);
        return result;
    }

    // The package whose end record has its numbers in the Zip64 form: the end record holds the
    // largest values, and the Zip64 end record and its locator, which come before it, hold the
    // numbers. Zip64 end record: PK\6\6, its size, ..., the entries on this disk at byte 24, all
    // entries at 32, the directory's size at 40 and its offset at 48. Locator: PK\6\7, ..., the
    // place of the Zip64 end record at byte 8.
    private static byte[] Zip64End(byte[] package)
    {
        var end = package.Length - 22;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(end + 10));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(end + 12));
        var start = BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(end + 16));
        var result = new byte[package.Length + 56 + 20];
        package.AsSpan(0, end).CopyTo(result);
        var record = result.AsSpan(end, 56);
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06064B50);
        BinaryPrimitives.WriteUInt64LittleEndian(record[4..], 44);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record[14..], 45);
        BinaryPrimitives.WriteUInt64LittleEndian(record[24..], count);
        BinaryPrimitives.WriteUInt64LittleEndian(record[32..], count);
        BinaryPrimitives.WriteUInt64LittleEndian(record[40..], size);
        BinaryPrimitives.WriteUInt64LittleEndian(record[48..], start);
        var locator = result.AsSpan(end + 56, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x07064B50);
        BinaryPrimitives.WriteUInt64LittleEndian(locator[8..], (ulong)end);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1);
        var last = result.AsSpan(end + 76, 22);
        package.AsSpan(end).CopyTo(last);
        BinaryPrimitives.WriteUInt16LittleEndian(last[8..], 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(last[10..], 0xFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(last[12..], 0xFFFFFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(last[16..], 0xFFFFFFFF);
        return result;
    }
}
