// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text;

namespace Paneport.DeviceTest;

// An exception as a developer page and the log may show it: the type and the method names of its
// frames, and the same for its inner exceptions. A message can hold a path or an account name, so it
// shows only for the exact types with which the runtime refuses code, whose messages name types and
// methods: a method that was not compiled ahead of time, a type or member that is missing, and an
// API that the platform lacks.
internal static class ExceptionReport
{
    private static readonly HashSet<string> s_withMessage =
    [
        "System.ExecutionEngineException",
        "System.InvalidProgramException",
        "System.MissingFieldException",
        "System.MissingMethodException",
        "System.PlatformNotSupportedException",
        "System.TypeLoadException",
    ];

    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var text = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            var type = current.GetType().FullName ?? current.GetType().Name;
            text.Append(text.Length == 0 ? string.Empty : "\nCaused by ").Append(type);
            if (s_withMessage.Contains(type))
            {
                text.Append(": ").Append(current.Message);
            }

            foreach (var frame in new StackTrace(current, fNeedFileInfo: false).GetFrames())
            {
                var method = DiagnosticMethodInfo.Create(frame);
                text.Append("\n  at ").Append(method is null ? "an unknown method" : $"{method.DeclaringTypeName}.{method.Name}");
            }
        }

        return text.ToString();
    }
}
