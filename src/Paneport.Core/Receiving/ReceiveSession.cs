// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Paneport.Core.Receiving;

/// <summary>
/// Who may send: the code that the phone shows, the tries that are left for it, and the secret that the one browser
/// which typed it sends from then on. Not thread-safe: the server's lock guards it.
/// </summary>
internal sealed class ReceiveSession
{
    internal const int Tries = 10;
    private const int SecretDigits = 64;

    private string? _secret;

    internal ReceiveSession() => Renew();

    /// <summary>Gets the six digits that a computer has to type, once.</summary>
    internal string Code { get; private set; } = string.Empty;

    /// <summary>Gets whether a browser has typed the code.</summary>
    internal bool IsConnected => _secret is not null;

    internal int TriesLeft { get; private set; }

    /// <summary>
    /// Takes a code that a browser typed. Gives the secret of its session, or null: a wrong code costs a try, and one
    /// that is used up or has no try left gives nothing.
    /// </summary>
    internal string? Use(string code)
    {
        if (_secret is not null || TriesLeft == 0)
        {
            return null;
        }

        if (!AreSame(code, Code))
        {
            TriesLeft--;
            return null;
        }

        _secret = RandomNumberGenerator.GetHexString(SecretDigits, lowercase: true);
        return _secret;
    }

    /// <summary>Says whether this is the secret of the session.</summary>
    internal bool Is(string? secret) => _secret is not null && secret is not null && AreSame(secret, _secret);

    /// <summary>Ends the session and makes another code, with all its tries.</summary>
    internal void Renew()
    {
        string code;
        do
        {
            code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        }
        while (code == Code);

        Code = code;
        TriesLeft = Tries;
        _secret = null;
    }

    // In a time that does not tell how much of a guess was right.
    private static bool AreSame(string one, string other) => CryptographicOperations.FixedTimeEquals(
        MemoryMarshal.AsBytes(one.AsSpan()), MemoryMarshal.AsBytes(other.AsSpan()));
}
