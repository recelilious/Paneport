#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Writes a folder of synthetic program files for manual and device checks of the PE classifier
// (C-0011 section 1, docs/design/pe-classifier.md section 5). The files are our own and are not
// programs that run; never commit them.
//
//   dotnet run tools/SyntheticPe.cs -- <kind> <output-folder>
//
// The kinds are clean, steam-api-file, steam-api-import, steam-api-delay, wrapper, app-id,
// malformed, steam-api-nested, steam-api-delay-upper, odd-program-name and
// unparseable-program. The output folder must be empty or missing. It prints the main program's
// name and never the folder. Exit codes: 0 written, 1 the folder could not be written, 2 usage.

#:include Shared/SyntheticImage.cs
#:property PublishAot=false

if (args is not [var kind, var folder] || !SyntheticFolder.Kinds.Contains(kind))
{
    Console.Error.WriteLine($"usage: dotnet run tools/SyntheticPe.cs -- <{string.Join('|', SyntheticFolder.Kinds)}> <output-folder>");
    return 2;
}

try
{
    SyntheticFolder.Write(folder, kind);
}
catch (InvalidOperationException)
{
    Console.Error.WriteLine("error: the output folder is not empty");
    return 1;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
{
    // The message of these exceptions names the folder, which the tool never prints.
    Console.Error.WriteLine("error: the folder cannot be written");
    return 1;
}

Console.WriteLine($"Written: a {kind} folder whose main program is {SyntheticFolder.MainProgram}.");
return 0;
