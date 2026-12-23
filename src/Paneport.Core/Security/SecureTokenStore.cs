// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text.Json;
using Paneport.Core.Logging;

namespace Paneport.Core.Security;

/// <summary>
/// Keeps the Steam sign-in as one item of a secure item store: on the device, one generic-password
/// item of the keychain (C-0004 section 4). The item holds the account name and the refresh token
/// as a small JSON document with a version.
/// </summary>
/// <remarks>
/// An item that cannot be read as a sign-in of a known version is reported and removed, so the
/// user signs in again. No log line holds the account name, the token or the item's bytes; a
/// failure is logged with its exception's type only. The bytes of an item are zeroed as soon as they
/// were read or stored; the token's strings cannot be. So the store remembers whether this run of the app
/// ever had a secret of a sign-in, for the first try of the Dock host, which needs a process without one
/// (C-0007 section 6; <c>docs/design/dock-host.md</c> section 10).
/// </remarks>
public sealed class SecureTokenStore : ITokenStore
{
    /// <summary>The key of the sign-in item. The developer menu's test item uses another key.</summary>
    public const string ItemKey = "steam-sign-in";

    private const string LogSource = nameof(SecureTokenStore);

    private readonly ISecureItemStore _items;
    private readonly ILog _log;
    private readonly Lock _lock = new();
    private bool _hadSecret;
    private bool _heldBack;

    /// <summary>Creates the store.</summary>
    /// <param name="items">The secure item store.</param>
    /// <param name="log">The log.</param>
    public SecureTokenStore(ISecureItemStore items, ILog log)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(log);
        _items = items;
        _log = log;
    }

    /// <inheritdoc />
    public event EventHandler? AllowsSignInsChanged;

    /// <summary>
    /// Gets whether a token or a password of a sign-in may have been in the memory of this run of the app: an
    /// item was read or written, a password was typed, or a sign-in began. It never becomes false again, because the strings stay
    /// in memory after a sign-out.
    /// </summary>
    public bool HadSecret
    {
        get
        {
            lock (_lock)
            {
                return _hadSecret;
            }
        }
    }

    /// <inheritdoc />
    public bool AllowsSignIns
    {
        get
        {
            lock (_lock)
            {
                return !_heldBack;
            }
        }
    }

    /// <summary>Makes <see cref="TryBeginSignIn"/> refuse, until <see cref="AllowSignIns"/>.</summary>
    public void HoldSignInsBack() => SetHeldBack(true);

    /// <summary>Lets sign-ins start again.</summary>
    public void AllowSignIns() => SetHeldBack(false);

    /// <inheritdoc />
    public bool TryBeginSignIn()
    {
        lock (_lock)
        {
            if (_heldBack)
            {
                return false;
            }

            _hadSecret = true;
            return true;
        }
    }

    /// <inheritdoc />
    public async Task<SavedSignIn?> ReadAsync(CancellationToken cancellationToken)
    {
        var bytes = await _items.ReadAsync(ItemKey, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            return null;
        }

        // Also for an item that turns out to be damaged: it may hold a token all the same.
        NoteSecret();
        try
        {
            if (Parse(bytes) is { } signIn)
            {
                return signIn;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }

        _log.Write(LogLevel.Warning, LogSource, "The saved sign-in could not be read, so it was removed.");
        await _items.DeleteAsync(ItemKey, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Reads the saved sign-in's account name alone, for taking it out of a text that a person sends
    /// (<c>docs/design/dock-host.md</c> section 1.8). The item holds the token too, so its bytes pass
    /// through memory and are zeroed here; the token never becomes a string, and
    /// <see cref="HadSecret"/> stays as it is. An item that cannot be read stays where it is.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The name, or why there is none.</returns>
    public async Task<SavedAccountName> ReadAccountNameAsync(CancellationToken cancellationToken)
    {
        byte[]? bytes;
        try
        {
            bytes = await _items.ReadAsync(ItemKey, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the saved account name failed with {exception.GetType().Name}.");
            return SavedAccountName.Unreadable;
        }

        if (bytes is null)
        {
            return SavedAccountName.NothingSaved;
        }

        try
        {
            return AccountNameIn(bytes) is { } name ? SavedAccountName.Of(name) : SavedAccountName.Unreadable;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <inheritdoc />
    public async Task WriteAsync(SavedSignIn signIn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        NoteSecret();
        var item = new SignInItem
        {
            Version = SignInItem.CurrentVersion,
            AccountName = signIn.AccountName,
            RefreshToken = signIn.RefreshToken.Reveal(),
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(item, SecurityJsonContext.Default.SignInItem);
        try
        {
            await _items.WriteAsync(ItemKey, bytes, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <inheritdoc />
    public Task DeleteAsync(CancellationToken cancellationToken) => _items.DeleteAsync(ItemKey, cancellationToken);

    private void SetHeldBack(bool heldBack)
    {
        lock (_lock)
        {
            if (_heldBack == heldBack)
            {
                return;
            }

            _heldBack = heldBack;
        }

        AllowsSignInsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NoteSecret()
    {
        lock (_lock)
        {
            _hadSecret = true;
        }
    }

    // The account name in an item's bytes, or null. The reader steps over the token without making a
    // string of it.
    private static string? AccountNameIn(ReadOnlySpan<byte> bytes)
    {
        try
        {
            string? name = null;
            var isKnownVersion = false;
            var reader = new Utf8JsonReader(bytes);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isName = reader.ValueTextEquals("accountName"u8);
                var isVersion = reader.ValueTextEquals("version"u8);
                _ = reader.Read();
                if (isName && reader.TokenType == JsonTokenType.String)
                {
                    name = reader.GetString();
                }
                else if (isVersion && reader.TokenType == JsonTokenType.Number)
                {
                    isKnownVersion = reader.TryGetInt32(out var version) && version == SignInItem.CurrentVersion;
                }
                else
                {
                    reader.Skip();
                }
            }

            return isKnownVersion && !string.IsNullOrWhiteSpace(name) ? name : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // The sign-in in an item's bytes, or null when they hold no sign-in of a known version.
    private static SavedSignIn? Parse(byte[] bytes)
    {
        SignInItem? item;
        try
        {
            item = JsonSerializer.Deserialize(bytes, SecurityJsonContext.Default.SignInItem);
        }
        catch (JsonException)
        {
            return null;
        }

        if (item is not { Version: SignInItem.CurrentVersion }
            || string.IsNullOrEmpty(item.AccountName)
            || string.IsNullOrEmpty(item.RefreshToken))
        {
            return null;
        }

        return new SavedSignIn(item.AccountName, new Secret(item.RefreshToken));
    }
}
