// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Paneport.Steam.Tests.Fakes;
using SteamKit2;
using Xunit;

namespace Paneport.Steam.Tests;

// SteamKit2's client read Process.StartTime in its constructor, which .NET does not support on iOS,
// so the Steam gate page ended the app on the device (2026-12-03). The iOS heads' trimmer stubs it.
public sealed class IosUnsupportedCallsTests
{
    private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    // Every call of Paneport.Steam and the packages that ship with it into an API that .NET marks as
    // unsupported on iOS has a stub, and every stub has such a call. An API counts by its type and
    // name, so any overload with the mark counts.
    [Fact]
    public void EveryCallThatIosDoesNotSupportIsStubbed()
    {
        var called = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var path in ShippedAssemblies())
        {
            AddUnsupportedCalls(path, called);
        }

        var stubs = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ios-unsupported.xml")).Descendants("method")
            .Select(method => $"{method.Parent!.Attribute("fullname")!.Value}.{method.Attribute("signature")!.Value.Split(' ')[1].Split('(')[0]}");
        Assert.Equal(stubs.Order(StringComparer.Ordinal), called);
    }

    // The stub gives the default time, which SteamKit2 puts into its job IDs: they stay valid and
    // apart, by their sequence numbers.
    [Fact]
    public void JobIdsStayApartWithTheStubsStartTime()
    {
        var client = new SteamClient(SteamConfiguration.Create(builder => builder.WithDirectoryFetch(false)), "Paneport tests");
        typeof(SteamClient).GetField("processStartTime", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(client, default(DateTime));

        var first = client.GetNextJobID();
        var second = client.GetNextJobID();

        Assert.NotEqual((ulong)first, (ulong)second);
        Assert.NotEqual((ulong)JobID.Invalid, (ulong)first);
        Assert.Equal(first.SequentialCount + 1, second.SequentialCount);
    }

    // Paneport.Steam and what it references beside it, which leaves out the framework and the tests.
    private static List<string> ShippedAssemblies()
    {
        var found = new List<string> { typeof(SteamServices).Assembly.Location };
        for (var i = 0; i < found.Count; i++)
        {
            using var file = new PEReader(File.OpenRead(found[i]));
            var metadata = file.GetMetadataReader();
            foreach (var handle in metadata.AssemblyReferences)
            {
                var path = Path.Combine(AppContext.BaseDirectory, metadata.GetString(metadata.GetAssemblyReference(handle).Name) + ".dll");
                if (File.Exists(path) && !found.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    found.Add(path);
                }
            }
        }

        Assert.Contains(found, path => Path.GetFileName(path) == "SteamKit2.dll");
        return found;
    }

    private static void AddUnsupportedCalls(string path, SortedSet<string> called)
    {
        using var file = new PEReader(File.OpenRead(path));
        var metadata = file.GetMetadataReader();
        foreach (var method in metadata.MethodDefinitions.Select(metadata.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0))
        {
            var il = file.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
            while (il.RemainingBytes > 0)
            {
                var first = il.ReadByte();
                var code = s_opCodes[first == 0xFE ? unchecked((short)(0xFE00 | il.ReadByte())) : first];
                if (code.OperandType is OperandType.InlineMethod or OperandType.InlineTok)
                {
                    if (Unsupported(metadata, System.Reflection.Metadata.Ecma335.MetadataTokens.EntityHandle(il.ReadInt32())) is { } name)
                    {
                        called.Add(name);
                    }

                    continue;
                }

                var operand = code.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => il.ReadInt32() * 4,
                    _ => 4,
                };
                il.Offset += operand;
            }
        }
    }

    // The type and name of a framework method that .NET marks as unsupported on iOS, or null.
    private static string? Unsupported(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        }

        if (handle.Kind != HandleKind.MemberReference)
        {
            return null;
        }

        var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
        if (member.Parent.Kind != HandleKind.TypeReference)
        {
            return null;
        }

        var reference = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
        if (reference.ResolutionScope.Kind != HandleKind.AssemblyReference)
        {
            return null;
        }

        var typeName = $"{metadata.GetString(reference.Namespace)}.{metadata.GetString(reference.Name)}";
        var assembly = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
        var type = Type.GetType($"{typeName}, {assembly}", throwOnError: false);
        var name = metadata.GetString(member.Name);
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var property = name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal) ? name[4..] : name;
        return type is not null && (Marked(type) || type.GetMembers(All).Any(m => (m.Name == name || m.Name == property) && Marked(m)))
            ? $"{typeName}.{name}"
            : null;
    }

    private static bool Marked(MemberInfo member) =>
        member.GetCustomAttributes<UnsupportedOSPlatformAttribute>(inherit: false).Any(mark => mark.PlatformName.StartsWith("ios", StringComparison.OrdinalIgnoreCase));
}
