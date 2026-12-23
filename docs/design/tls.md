# TLS and certificates

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-22T22:20Z |

How a Windows program in a session speaks HTTPS and how the certificate of a server is judged: the options, the one that is built, what a program sees of it, and what proves it. It belongs to stage L8 ([brief](stages/L8-dock-alpha.md)), because launchers and games with online parts use HTTPS, and Valve's client library may.

## 1. What was missing

- **No TLS.** Schannel, the TLS of Windows, lives in `secur32.dll`, and `winhttp` and `wininet` use it for HTTPS. Its Unix side in Wine is written for GnuTLS only (`dlls/secur32/schannel_gnutls.c`), and both builds of the fork are `--without-gnutls`. The module loaded and offered no Schannel, so every HTTPS request through these three failed. A program that brings its own TLS library was not affected.
- **No roots.** iOS gives an app no list of the certificates that it trusts. The store `ROOT` held the five of Microsoft's that `crypt32.dll` brings itself, so the chain of nearly every web server ended in an unknown root ([runtime-ios.md](runtime-ios.md) section 2).

## 2. Recommendation

**Use the TLS of iOS, Secure Transport, for Schannel, and ask iOS about a chain when one is judged.** Neither needs a new dependency or a new row in C-0003, both work on the Mac too, where CI can test them, and the roots are those of the player's system, which Apple keeps up to date. The price is TLS 1.2 as the newest version. This is built. It was decided under the delegation of 2026-12-22, not approved by recelilious.

**When to look again.** If a title or Valve's client needs a server that speaks TLS 1.3 only, or if Apple removes Secure Transport, Mbed TLS takes the place of Secure Transport behind the same interface (section 5). If a program lists the root store and expects to find a root in it, a list has to ship.

## 3. Schannel over Secure Transport

`dlls/secur32/schannel_macosx.c` in the Wine fork is Wine's own former back end for macOS, under the LGPL-2.1-or-later like the rest of Wine. Upstream removed it in `441ef40813cc` (2021-09-29), because GnuTLS had become the default. The fork takes the file from that commit's parent and gives it today's interface between the PE side and the Unix side. `schannel_gnutls.c` is unchanged, and a build with GnuTLS uses that one.

What differs from the old file:

- It uses only calls that iOS has. `SSLNewContext`, `SSLSetEnableCertVerify` and `SSLCopyPeerCertificates` exist on macOS only; `SSLCreateContext`, the option to stop at the server's certificate, and the certificates of the trust object take their place.
- A program can bring a certificate with its RSA key, as a server or as a client. The key goes from the program's key container through `SecKeyCreateWithData` and `SecIdentityCreate` and touches no keychain.
- Application protocols (ALPN) for a client. Secure Transport does not read a client's list on the server's side, so a server here never answers one.
- What Secure Transport writes while the program gave no room for it is kept for the program's next call.
- It has no writable state at file scope, so pseudo-processes can share the library ([pseudo-processes.md](pseudo-processes.md) section 3).

**What a program sees.**

| | |
|---|---|
| Versions | TLS 1.0, 1.1 and 1.2, for clients and servers. TLS 1.3, DTLS and SSL are not offered. |
| Ciphers | What Secure Transport negotiates: AES-GCM first, and also AES-CBC, ChaCha20-Poly1305 and 3DES, with ECDHE, DHE or RSA. |
| Server's certificate | Never judged by Schannel. The caller judges it with `CertGetCertificateChain`, as `winhttp` and `wininet` do. |
| Not supported | The unique channel binding (`SECPKG_ATTR_UNIQUE_BINDINGS`), alerts other than the close notification, an empty message to `EncryptMessage`, application protocols of a server, a client certificate asked for by a server, keys that are not RSA. |

A program that asks for TLS 1.3 together with 1.2 gets 1.2. One that asks for 1.3 alone gets no credentials.

**Deprecated.** Apple marks Secure Transport as deprecated since iOS 13 in favor of Network.framework. That one owns its connection. Schannel's caller moves the bytes itself, so Network.framework cannot stand in.

## 4. Certificates through SecTrust

`crypt32` judges a chain itself, as before. New is one question to the host, in `CertGetCertificateChain`:

1. The best chain that `crypt32` can build ends in an unknown root, or lacks an issuer.
2. The Unix side gives the chain's certificates to `SecTrustEvaluateWithError`, with the basic X.509 policy, for the time that the program asked about and with the network off.
3. If the host trusts the chain, `crypt32` builds and judges the chain again with the root that the host's chain ends in. It keeps nothing of the answer.

So the host only names a root. The signature, the dates, the usage, and in `winhttp` and `wininet` the name of the server, are still checked by Wine. Windows works in the same way: it knows more roots than its store shows and fetches one when a chain first needs it. The flag that turns this off there, `CERT_CHAIN_DISABLE_AUTH_ROOT_AUTO_UPDATE`, turns it off here. An engine that a program gives its own roots never asks.

**Why nothing is kept.** The host may trust one chain and refuse another that ends in the same root, for example when it blocks an intermediate certificate. A kept root would let the second one through, and a root in the registry would stay trusted after iOS stopped trusting it. Each new connection therefore asks once, without the network.

A root profile that the player has installed and fully trusts in the iOS settings counts, because iOS counts it.

**Limits.**

- `CertEnumCertificatesInStore` on `ROOT` still shows few certificates on the phone.
- iOS judges the whole chain with rules of its own, such as a minimum key size. A chain that breaks one keeps the error "untrusted root", also where Windows would name another fault. So does a chain with an expired certificate. A program that ignores a wrong date but not an unknown issuer therefore refuses it.
- The question does not say that the chain is for a web server, so the extra rules that Apple has for those are not applied.
- Revocation is not asked about here. A program that asks `crypt32` for it gets Wine's own check, as before.

## 5. The other options

| Option | License | C-0003 | TLS | Verdict |
|---|---|---|---|---|
| Secure Transport | Part of iOS and macOS; the back end is Wine's, LGPL-2.1-or-later | No new row | 1.0 to 1.2 | **Built** |
| Mbed TLS 4.1 LTS | Apache-2.0 or GPL-2.0-or-later, taken under Apache-2.0 | Allowed category, new row and a pin | 1.2 and 1.3 | The next choice. Needs a back end of our own, and Apache-2.0 code inside an LGPL-2.1-or-later library means using that library under LGPL-3.0, or a framework of its own (C-0009 section 2). |
| GnuTLS | LGPL-2.1-or-later | Conditional, with a row each for GnuTLS, nettle and GMP (both LGPL-3.0-or-later or GPL-2.0-or-later) and libtasn1 | 1.0 to 1.3 | Upstream's back end works as it is. LGPL-3.0 also asks for installation information, and four libraries to build and carry is the largest cost of the three. |
| A list of roots in the app | Mozilla's is MPL-2.0 | Conditional, new row | | Shows in the store, and ages with each version of the app. Not needed while iOS answers. |
| TLS of our own on SymCrypt | | No new row | | Refused. A new TLS implementation is a security risk that nothing here needs. |

## 6. The test

`tls.exe` ([tests/win32](../../tests/win32/README.md)) asks no outside host itself. It makes a key and a certificate for `localhost`, serves TLS on the loopback interface and connects to itself, through Schannel and then through `winhttp`. The certificate is one that nobody trusts, so `winhttp` must refuse it before it sends the request, and must accept it once the program says to ignore the unknown issuer. The program prints no address and no port. It passed on Windows 11 for x86-64 and i686, so what it expects is what Windows does.

Its first run on the Mac found two faults of Wine that Windows does not have, both fixed in the fork. An engine with exclusive roots of its own ignored them when the program's structure ended before `dwExclusiveFlags`, as it does in a program built for Windows 7. And `CryptGenKey` kept a new key in memory until its container was closed, so Schannel, which looks for the key in the registry, found none.

`tls.exe host-roots` checks section 4. It takes a root out of the prefix's store, checks that the chain is refused when the host may not be asked, and that it is accepted when it may. It runs only under Wine, because on Windows it would change the user's store.

The cases `tls` and `tls_host_roots` run in single and pool mode from the tree of the app's shape ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5). `x86_tls` and `x86_tls_host_roots` run the i686 build there, for the 32-bit path of the new calls.

**Not covered:** the server's answer to a client's application protocol, the certificate of a client, a renegotiation, and `wininet`.

**Not yet verified on device:** all of it. On the phone, `tls.exe` in the developer menu shows Schannel and `winhttp`. That iOS vouches for a real server's chain needs a program that opens a real site.

## 7. Sources

- Wine's history: `dlls/secur32/schannel_macosx.c` at the parent of `441ef40813cc`, and that commit's message.
- Apple's documentation of Secure Transport, `SecTrustEvaluateWithError`, `SecTrustCopyCertificateChain`, `SecIdentityCreate` and `SecKeyCreateWithData`: <https://developer.apple.com/documentation/security>.
- Microsoft's documentation of Schannel and of `CertGetCertificateChain`: <https://learn.microsoft.com/windows/win32/secauthn/secure-channel>, <https://learn.microsoft.com/windows/win32/api/wincrypt/nf-wincrypt-certgetcertificatechain>.
- TLS: RFC 5246, RFC 6066, RFC 7301, RFC 7568.
- The licenses and versions of Mbed TLS, GnuTLS, nettle and GMP: their own sites and repositories, read on 2026-12-22.
