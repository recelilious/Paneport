// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>The plain reasons for an install refusal, which hold no local path.</summary>
public static class ClientInstallTexts
{
    /// <summary>Describes a refusal.</summary>
    /// <param name="refusal">The refusal.</param>
    /// <returns>A sentence.</returns>
    public static string Describe(ClientInstallRefusal refusal) => refusal switch
    {
        ClientInstallRefusal.NoSupportedBuild => "No supported Steam client build: this app version pins none.",
        ClientInstallRefusal.UnknownBuild => "This Steam client build is not supported: it is not pinned.",
        ClientInstallRefusal.NotAPrefix => "The folder is not one of the app's Windows environments.",
        ClientInstallRefusal.PrefixNotManaged => "The Windows environment does not exist yet, or the app did not make it.",
        ClientInstallRefusal.DriveElsewhere => "Drive C: of the Windows environment leads to another folder.",
        ClientInstallRefusal.AmbiguousFolder => "Two folders on the way to the Steam client differ only in upper and lower case.",
        ClientInstallRefusal.NotUnpacked => "The Steam client build is not unpacked in this Windows environment.",
        ClientInstallRefusal.LinkInTheWay => "A link lies among the Steam client's files or on the way to them.",
        ClientInstallRefusal.PlaceTaken => "Something else lies where a file or folder of the Steam client belongs.",
        ClientInstallRefusal.PackageMissing => "A package of the Steam client build is not downloaded.",
        ClientInstallRefusal.PackageMismatch => "A package of the Steam client build does not match its pin.",
        ClientInstallRefusal.PackageUnreadable => "A package of the Steam client build cannot be read as a zip file.",
        ClientInstallRefusal.UnsafeName => "A package holds a file name that is not allowed.",
        ClientInstallRefusal.NameClash => "Two files of the packages have the same name.",
        ClientInstallRefusal.SpecialFile => "A package holds a link or another special file.",
        ClientInstallRefusal.DamagedEntry => "A file in a package does not match what the package says about it.",
        ClientInstallRefusal.TooLarge => "The packages hold more than the app allows.",
        ClientInstallRefusal.LibraryMissing => "The packages do not hold the Steam client library where it belongs.",
        ClientInstallRefusal.LibraryAmbiguous => "The packages hold more than one file with the name of the Steam client library.",
        ClientInstallRefusal.LibraryMismatch => "The unpacked Steam client library does not match its pin.",
        ClientInstallRefusal.ListMismatch => "The files of the Steam client build do not match their pinned list.",
        ClientInstallRefusal.StorageFailed => "A file could not be read or written.",
        _ => "The Steam client build was refused.",
    };
}
