// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;
using Xunit;

namespace Paneport.UI.Tests;

// The managed exception record only records: no entry point marks an exception handled, changes
// the runtime's mode or keeps a task's exception from the finalizer, because after a handled
// layout or render exception Avalonia leaves the screen frozen, and the app must end
// (managed-exception-record.md sections 3 and 4, C-0010 section 2, C-0009 section 3). The iOS
// head and the device test flavor cannot be built on Windows, so this test reads their sources
// and those of the rest of the app, and rejects each way to do what the record must not.
public sealed partial class ExceptionRulesSourceTests
{
    // The ways a source can change what an unhandled exception does.
    public enum ExceptionRule
    {
        // An assignment to ExceptionMode, which would change what the runtime does with a managed
        // exception at the native boundary.
        AssignsExceptionMode,

        // An assignment to RequestCatch, which would make the dispatcher catch an exception that
        // reaches its filter.
        AssignsRequestCatch,

        // A call to SetObserved, or its name used as a method group, which would hide a faulted
        // task from the finalizer.
        CallsSetObserved,

        // A subscription to the UnhandledException event of Avalonia's dispatcher, which the
        // dispatcher raises only when it has caught the exception. AppDomain's event is the one
        // allowed; it only notifies.
        SubscribesDispatcherUnhandledException,
    }

    [Fact]
    public void NoSourceOfTheAppOrOfTheDeviceTestFlavorChangesWhatAnUnhandledExceptionDoes()
    {
        var root = RepositoryRoot();
        string[] folders = ["src", Path.Combine("tests", "device")];

        var sources = folders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file))
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .ToList();

        var broken = sources
            .SelectMany(file => BrokenRules(File.ReadAllText(Path.Combine(root, file))).Select(rule => $"{file}: {rule}"))
            .ToList();

        Assert.Contains(Path.Combine("tests", "device", "DeveloperViews.cs"), sources);
        Assert.Contains(Path.Combine("src", "Paneport.iOS", "CompositionRoot.cs"), sources);
        Assert.True(broken.Count == 0, string.Join(Environment.NewLine, broken));
    }

    // Each rule, broken by a planted source in each form that it must catch, and the sources that
    // it must let through: AppDomain's event, an assignment to Handled, which the rules leave to
    // review, comparisons, and comments and literals, which the rules do not read.
    [Theory]
    [InlineData("args.ExceptionMode = MarshalManagedExceptionMode.UnwindNativeCode;", ExceptionRule.AssignsExceptionMode)]
    [InlineData("args.ExceptionMode=MarshalManagedExceptionMode.Default;", ExceptionRule.AssignsExceptionMode)]
    [InlineData("args\n    .ExceptionMode\n    = mode;", ExceptionRule.AssignsExceptionMode)]
    [InlineData("var args = new MarshalManagedExceptionEventArgs { ExceptionMode = mode };", ExceptionRule.AssignsExceptionMode)]
    [InlineData("args.ExceptionMode ??= mode;", ExceptionRule.AssignsExceptionMode)]
    [InlineData("e.RequestCatch = true;", ExceptionRule.AssignsRequestCatch)]
    [InlineData("e.RequestCatch=false;", ExceptionRule.AssignsRequestCatch)]
    [InlineData("var e = new DispatcherUnhandledExceptionFilterEventArgs { RequestCatch = true };", ExceptionRule.AssignsRequestCatch)]
    [InlineData("e.RequestCatch |= other;", ExceptionRule.AssignsRequestCatch)]
    [InlineData("e.Exception.SetObserved();", ExceptionRule.CallsSetObserved)]
    [InlineData("e . SetObserved ( );", ExceptionRule.CallsSetObserved)]
    [InlineData("Action observe = e.SetObserved;", ExceptionRule.CallsSetObserved)]
    [InlineData("Dispatcher.UIThread.UnhandledException += OnUnhandled;", ExceptionRule.SubscribesDispatcherUnhandledException)]
    [InlineData("dispatcher.UnhandledException += (_, e) => e.Handled = true;", ExceptionRule.SubscribesDispatcherUnhandledException)]
    [InlineData("dispatcher.UnhandledException+=OnUnhandled;", ExceptionRule.SubscribesDispatcherUnhandledException)]
    [InlineData("dispatcher.UnhandledException\n    +=\n    OnUnhandled;", ExceptionRule.SubscribesDispatcherUnhandledException)]
    [InlineData("Dispatcher.UIThread.UnhandledException += this.Handler;", ExceptionRule.SubscribesDispatcherUnhandledException)]
    [InlineData("AppDomain.CurrentDomain.UnhandledException += OnUnhandled;", null)]
    [InlineData("AppDomain.CurrentDomain.UnhandledException+=OnUnhandled;", null)]
    [InlineData("AppDomain . CurrentDomain\n    .UnhandledException += OnUnhandled;", null)]
    [InlineData("AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;", null)]
    [InlineData("Dispatcher.UIThread.UnhandledException -= OnUnhandled;", null)]
    [InlineData("dispatcher.UnhandledExceptionFilter += OnFilter;", null)]
    [InlineData("e.Handled = true;", null)]
    [InlineData("if (args.ExceptionMode == mode || e.RequestCatch != other) { }", null)]
    [InlineData("var mode = args.ExceptionMode; var catches = e.RequestCatch;", null)]
    [InlineData("public bool Observed => task.IsFaulted && SetObservedCount > 0;", null)]
    [InlineData("/* args.ExceptionMode = mode; e.RequestCatch = true; e.SetObserved(); */", null)]
    [InlineData("// dispatcher.UnhandledException += OnUnhandled;\n/// <c>e.RequestCatch = true</c>", null)]
    [InlineData("var text = \"args.ExceptionMode = mode; e.SetObserved(); dispatcher.UnhandledException += h;\";", null)]
    [InlineData("var text = $\"e.RequestCatch = {1}\"; var raw = @\"e.SetObserved();\";", null)]
    [InlineData("var c = '\"'; var s = \"e.RequestCatch = true\"; var d = '\"';", null)]
    [InlineData("var s = \"a\\\"b\"; e.RequestCatch = true; var t = \"x\";", ExceptionRule.AssignsRequestCatch)]
    [InlineData("var s = \"https://example.com/\"; e.SetObserved();", ExceptionRule.CallsSetObserved)]
    public void EachRuleForExceptionsBreaksOnAPlantedSource(string source, ExceptionRule? rule)
    {
        ExceptionRule[] expected = rule is { } broken ? [broken] : [];

        Assert.Equal(expected, BrokenRules(source));
    }

    // The rules for unhandled exceptions that a source breaks, read from its code without
    // comments or literals.
    private static List<ExceptionRule> BrokenRules(string source)
    {
        var code = CommentsAndLiterals().Replace(source, " ");
        var broken = new List<ExceptionRule>();
        if (ExceptionModeAssignment().IsMatch(code))
        {
            broken.Add(ExceptionRule.AssignsExceptionMode);
        }

        if (RequestCatchAssignment().IsMatch(code))
        {
            broken.Add(ExceptionRule.AssignsRequestCatch);
        }

        if (SetObservedName().IsMatch(code))
        {
            broken.Add(ExceptionRule.CallsSetObserved);
        }

        if (UnhandledExceptionSubscription().IsMatch(code))
        {
            broken.Add(ExceptionRule.SubscribesDispatcherUnhandledException);
        }

        return broken;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Paneport.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No folder above the test assembly holds Paneport.slnx.");
    }

    // Comments, and string and character literals, which can hold a comment's marker.
    [GeneratedRegex("""//[^\n]*|/\*.*?\*/|(?:@\$*|\$+@)"(?:""|[^"])*"|\$*"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'""", RegexOptions.Singleline)]
    private static partial Regex CommentsAndLiterals();

    // A plain or compound assignment, in a statement or an object initializer; a comparison, a
    // lambda arrow and a read are not one.
    [GeneratedRegex(@"\bExceptionMode\s*(?:\?\?|<<|>>|[-+*/%&|^])?=(?![=>])")]
    private static partial Regex ExceptionModeAssignment();

    [GeneratedRegex(@"\bRequestCatch\s*(?:\?\?|<<|>>|[-+*/%&|^])?=(?![=>])")]
    private static partial Regex RequestCatchAssignment();

    [GeneratedRegex(@"\bSetObserved\b")]
    private static partial Regex SetObservedName();

    // A subscription to an event named UnhandledException, unless it is reached through
    // AppDomain.CurrentDomain, whose event only notifies. The event of the dispatcher's filter is
    // another name, UnhandledExceptionFilter.
    [GeneratedRegex(@"(?<!\bCurrentDomain\s*\.\s*)\bUnhandledException\s*\+=")]
    private static partial Regex UnhandledExceptionSubscription();
}
