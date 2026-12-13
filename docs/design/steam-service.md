# Steam Service

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-11-21T17:45Z |

Back to the [design index](README.md).

This document describes the Steam service of C-0007 sections 2 to 4 as stage M2.3 built it (see the [L2 brief](stages/L2-phase-0-gates.md)): its components and the ports that keep SteamKit2 at the edge, the session with its reconnect policy, sign-in with the platform type, the device name and the machine identity, the saved sign-in, the steps of the SteamKit2 gate, chunk verification, the log filter, the tests, packages, AOT, trimming and the interpreter, iOS networking, threading, the gate page, and what later stages extend. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Scope

M2.3 builds what the SteamKit2 gate of C-0012 section 3 needs: sign-in by approval in the Steam mobile app, by a Steam Guard code and by QR code; the refresh token in the keychain; the license list and app information; depot keys and manifest request codes; a manifest and verified chunks. The Steam gate page in the device test flavor runs it on the iPhone (L2 steps 16 to 28), and a developer entry of the desktop head runs it on Windows.

Out of scope, as the brief says: the library manager, downloads, resume and background work (M7.1); classification and launch (M7.2); the token hand-off to the Dock host (M8.2); the sign-in pages for users (M7.1).

**How the code was written.** Against SteamKit2's public API, its documentation and the source of the library itself, which Paneport integrates (C-0001 section 6 item 1), and this design. DepotDownloader's source was not opened (C-0007 section 2). Where [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) section 2.3 summarizes DepotDownloader, only its observable behavior was used, never as an outline.

## 2. Components

| Where | What | Depends on |
|---|---|---|
| `Paneport.Core/Steam` | `ISteamService`: the session's status, resume, the three sign-ins and sign-out. `ISignInAttempt` with `SignInProgress` and `SignInResult`. `ISteamGateSteps`: the gate's steps after sign-in. `SignedOutSteamService`, the stub of a build without a Steam service. | Nothing new |
| `Paneport.Core/ViewModels` | `SteamGateViewModel`, the gate page (section 13) | The interfaces above |
| `Paneport.UI` | `Views/SteamGatePage.axaml`, and `Controls/QrCodeView`, which draws the QR code (D13) | Net.Codecrete.QrCodeGenerator |
| `Paneport.Steam` | `SteamService` over the state machines of sections 4 to 8, the ports of section 3, the SteamKit2 adapters, and `SteamServices`, which wires them for a head, and gives the app heads `SteamLibrarySource` and `DepotContentSource` as `ISteamLibrarySource` and `IDepotContentSource` (section 6) | SteamKit2 and the packages it brings in |
| `Paneport.Desktop` | The Steam service over the in-memory token store, and a Developer section that opens the gate page | |
| `Paneport.iOS`, `tests/device` | `AppLifecycle`, which carries the scene's returns to the foreground; the device test flavor's Steam gate entry, which creates the service at the page's first opening | |

The main app's launch creates no Steam service until M7.1 brings its sign-in pages; its Settings page keeps `SignedOutSteamService`. The test flavor creates the service lazily, so a fault in SteamKit2's setup on the device cannot stop the app from starting.

## 3. Ports and adapters

The state machines talk to SteamKit2 only through four small internal interfaces, so that their tests run against fakes with synthetic data (C-0011 section 1), and SteamKit2's types never leave the adapters:

| Port | Adapter over SteamKit2 | What it does |
|---|---|---|
| `ISteamConnection` with `IConnectionListener` | `SteamKitConnection` | Connect, disconnect, avoid the current server, log on with an account name and a refresh token, log off; says whether the client is connected now (`IsConnected`); reports connected, disconnected, logged on, logged off and the license list. |
| `ISteamAuthenticator`, `IAuthSession`, `IQrAuthSession`, `ICodeSource` | `SteamKitAuthenticator` | Starts a sign-in with credentials or with a QR code and waits for its tokens; asks the flow whether to wait for an approval and which code to send. |
| `ISteamApps` | `SteamKitApps` | PICS access tokens, app information as a key-value tree, depot keys; and, in batches of at most 100 (S7.1.1), the apps and depots of packages, the access tokens of apps and the information of apps, from every callback that PICS sends for one request. |
| `ISteamContent` | `SteamKitContent` | Manifest request codes, content servers and their tokens, the manifest, and a processed chunk. |

- **Results.** `SteamResult` repeats the numbers of SteamKit2's `EResult` that the state machines act on, so an adapter converts with a cast. `SteamResults` says which results mean a refused token (section 5) and which ask for another server (section 4).
- **Failures.** Authentication refusals arrive as `SteamAuthException` with Steam's result. A content download that fails at the server or on the way arrives as `ContentDownloadException`, with the HTTP status when there is one; a chunk that fails SteamKit2's processing arrives as `ChunkRejectedException`. Neither carries SteamKit2's message, which can hold a URL with a server token.
- **Jobs.** SteamKit2's jobs and CDN downloads take no cancellation token, so the adapters wait for them through `SteamKitJobs.WaitAsync`: the caller's cancel ends the wait at once, and the task that the wait leaves behind is observed, without logging it. A chunk download writes into a buffer of its own, never a pooled one, since SteamKit2 may still write into it after a cancel. A gate step's job that SteamKit2 ends without the caller says so in plain words: that the connection ended, that Steam could not complete the request, or that Steam did not answer in time.
- **Data.** The adapters copy SteamKit2's `KeyValue` into `KeyValueNode` and its `DepotManifest` into `DepotManifestData`, `ManifestFile` and `ManifestChunk`.
- **Servers.** SteamKit2 marks a server bad only through an internal method, so `SteamKitConnection` picks each server itself, from `SmartCMServerList.GetNextServerCandidateAsync`, and keeps the servers that Steam asked it to leave out of its next picks, from `GetAllEndPoints`. Picking the server also tells it the transport (section 11).

## 4. The session

`SteamSession` keeps the connection and the logon. Every change of its state runs on a serial queue (section 12), and its status is published for any thread.

- **Goal.** The session works towards nothing, a connection for a running sign-in, or a logon with a saved sign-in, which it keeps up until sign-off.
- **Live connection.** SteamKit2 marks its client as not connected before the drop reaches the session's queue, so a connection counts only while the client still has it (`ISteamConnection.IsConnected`): a request for a connection completes at once only then, a logon goes out only on a live connection, and a `NoConnection` answer on a connection that has ended is the drop, not the logon's result. A sign-in that asks for a connection during a sign-off, once the client has been dropped, gets one when the sign-off has ended.
- **Reconnect.** After a connection ends on its own, or an attempt fails, it waits and connects again: 1, 2, 4, 8 and 16 seconds before attempts 1 to 5 (`ReconnectPolicy.Default`, doubling from 1 s, capped at 30 s). After five failed attempts in a row it gives up: the state is Offline, the saved sign-in stays, and a resume or a return to the foreground tries again with a fresh count. Only a logon that Steam accepts resets the count, not a connection, so a server that drops each connection before the logon's answer also ends at the limit. A sign-off while the adapter still picks a server, when no disconnect can reach a connection yet, ends the connection that opens afterwards.
- **Another server.** A logon result of `TryAnotherCM` or `ServiceUnavailable` makes the session leave the current server out and connect to another one at once, at most three times per logon.
- **Foreground.** iOS suspends a backgrounded app and may close its sockets (`avalonia_ui_layer.md` section 2.3). When the scene returns to the foreground, `AppLifecycle` tells the service, and a session that should be logged on ends its connection, connects again and logs on with the saved token. A session without that goal does nothing.
- **Sign-off.** On request the session logs off, waits up to 2 seconds for Steam to confirm, disconnects, and does not connect again. The service's sign-out also deletes the saved sign-in first (section 5); signing off for a Dock session (M8.2) keeps it.
- **Logged off elsewhere.** A logoff with `LoggedInElsewhere` means that another client took the account's session, as Valve's client in a Dock session will, and `LogonSessionReplaced` that another session with the same login ID did. The session does not take it back (C-0007 section 4), which would only replace the other one in turn. Any other logoff that Steam sends logs on again after the policy's wait, and counts: after five such logoffs the session gives up as above, until a new sign-in, a resume or a return to the foreground.
- **Another sign-in.** A logon with another sign-in, while one is logged on or still on its way, ends the connection and connects again, and an answer that comes on the ending connection is ignored, so it cannot answer the new logon. A sign-in cancelled after it asked for its logon gives that logon up, and the session logs off if Steam accepts it after all.
- **Licenses.** Steam sends the license list after each logon and when it changes. The session keeps the last list as small records (package ID, access token, owner account ID and two flags of its own that the adapter derives from SteamKit2's `ELicenseFlags`, kept in a pure function), completes its waiters as before, forgets the list at logoff and sign-off, and raises `LicensesChanged` for each list. A license counts when its owner is none or the account itself and no flag says unusable or borrowed (section 6). The gate counts the list.

## 5. Sign-in and the saved sign-in

**Flows** (C-0007 section 3). `SignInFlow` runs one sign-in; starting another cancels the running one.

| Flow | How | Falls back |
|---|---|---|
| Approval, the default | Account name and password; Steam asks whether to wait for an approval in the Steam mobile app, which works on the same phone, and the flow says yes. | A wait that ends without an approval, such as a denial, and the user's own choice while waiting ("Enter a code instead") start a new sign-in that asks for a code. |
| Code | Account name and password; the flow tells Steam not to wait for an approval, and Steam asks for a code from the authenticator, or by email for an account without one. | A code that Steam refuses is asked for again. |
| QR code | Steam gives a challenge that the Steam mobile app on another device scans; the page draws it and draws it again when Steam replaces it. | |

After the tokens arrive, the flow logs the session on with them and saves the sign-in only when the logon succeeds. It measures the total time and the time spent waiting for the user: for the approval, the code or the scan. Errors read in plain words, such as "The account name or the password is wrong.", and name no secret. SteamKit2's hint about the email address that the code went to is not passed on.

**The password** goes only to Valve's servers (C-0007 section 1). The page empties its box when the sign-in starts. The flow keeps its reference for the sign-in's length, because a fallback to a code starts a new sign-in with it, and drops it when the attempt ends, whatever the end. It is never logged or stored.

**Platform type.** Every sign-in asks for a refresh token of the platform type `k_EAuthTokenPlatformType_SteamClient`, the type that Valve's client uses, so that the Dock host can use the same token (C-0007 section 3). That Valve's client accepts such a token from Paneport is confirmed in use by M8.2. A password sign-in also asks for a persistent session; SteamKit2's QR request has no such field, so how long a QR sign-in's token lasts is Steam's choice, which the device run shows.

**Device name and machine identity.** SteamKit2 fills the sign-in's device name and the logon's machine name with the machine's own name by default, which on a phone can be the owner's name for it. The service sets both to fixed text instead: "Paneport (iPhone)" in the device test flavor, "Paneport (desktop head)" on Windows. SteamKit2 also sends a machine identity with each logon, hashed from values that its provider reads; on iOS its provider would hash the device's name. The device test flavor gives SteamKit2 a provider of its own that derives the three values from a random identity of the installation (`MachineIdentity`, 32 bytes), kept in the keychain under its own key, `steam-machine-identity`, beside the sign-in but not part of it. Signing out keeps it, so the next sign-in from this installation looks like the same machine to Steam. recelilious decided on 2026-11-23 to keep it across sign-outs ("Keep it"). C-0007 section 3 names this item since version 1.2, which recelilious accepted on 2026-11-26: it is no sign-in value and holds no personal data, and deleting the app does not necessarily remove it, since iOS may keep an app's keychain items after the app is deleted. The desktop head leaves the machine identity to SteamKit2's provider for Windows.

**Login ID.** Without a login ID, SteamKit2 sends the device's private IP address with each TCP logon, merely XORed with a fixed mask, and the same value from every WebSocket client. Each logon therefore sends a login ID: on the device a 32-bit value that HMAC-SHA256 derives from the installation's identity with the purpose "login-id", the same for every logon of the installation and never 0; on the desktop head a random value for each run. Two installations on one account then have different login IDs, which M8.2 needs for the Dock host (section 14). The operating system type stays SteamKit2's default: on iOS that is `Unknown`, which the device check records (section 6).

**The saved sign-in** (C-0007 section 3, S2.3.3). `TokenKeeper` is the service's only way to the token store, M1.3's `ITokenStore`: the keychain item `steam-sign-in` on the device, memory for one run on the desktop.

- After a sign-in's logon succeeds, it saves the account name and the refresh token as a `SavedSignIn`, and nothing else: no access token, Steam Guard data, Steam ID or password.
- A resume reads it and logs on with it, without asking for a password (L2 step 21).
- A logon result that says the token itself is no good drops it: `InvalidPassword`, `InvalidSignature`, `AccessDenied`, `Expired` or `Revoked`, also when it comes on an automatic reconnect. Any other refusal, such as a rate limit, keeps it.
- Sign-out deletes it before it disconnects.
- Its operations run one at a time in the order of the calls, so a drop that comes before a new sign-in's save can never delete the new token.

**The token in managed memory.** [app-shell.md](app-shell.md) section 10 asked whether the managed side keeps the refresh token as bytes that it can clear. It does not: SteamKit2 takes the token as a string in its logon details and returns it as a string from the authentication, so a byte copy of ours would not keep it out of the managed heap. The token stays a `Secret`, whose text form is redacted.

## 6. The gate's steps

`GateSteps` runs the steps of L2 steps 22 to 28. It keeps the depot key, the manifest request code and the manifest to itself and tells the page only whether it got them; each needs a logon, and the later steps need the earlier ones.

| Step | How |
|---|---|
| Licenses | The count of the license list that Steam sent after the logon. |
| App information | A PICS access token for the app, then its product information. `AppInfoReader` reads the name from `common/name` and the Windows depots from `depots`: an entry with a numeric name whose `config/oslist` names `windows`, or has no list, which means every platform. For each it reads the name, `config/osarch`, the public manifest from `manifests/public`, either the manifest ID itself or a section with `gid`, `size` and `download`, and the size from that section or from `maxsize`. A missing section or an unreadable value becomes a problem in the result, never an exception (S2.3.4). The page picks the smallest Windows depot with a public manifest first (L2 step 24). |
| Depot key | Steam's answer; a result other than OK, or an empty key, is "not granted". The key's bytes are wiped when the steps forget it. |
| Manifest request code | For the depot's public manifest; a code of 0 is "not granted" (S2.3.5). |
| Manifest | From the first of at most four content servers that gives it, with the key and the code, timed from the request to the parsed manifest. The summary counts files without folders, distinct chunks, since files can share one, and the files' sizes. |
| Chunks | Ten distinct chunks of the manifest: the seven smallest, which keep the step quick, and the three largest, which have the full size, so that full-size chunks are decrypted and decompressed too; the same manifest gives the same ten. Each comes from the first server that gives it and is checked (section 7); only a chunk that passes is written. |
| Delete test data | Deletes the test folder and forgets the app, the key, the code and the manifest. |

- **Content servers.** `GetServersForSteamPipe` gives the servers; the service keeps those of type `CDN` or `SteamCache` that serve every app, the least loaded first.
- **Server tokens.** A server that refuses a request with HTTP 403 gets a token from Steam for it, once, and the request is made again. The token is never logged.
- **Test folder.** `steam-gate-test` below the downloads folder of C-0004 section 4, which iOS does not back up; on the desktop, below the head's own local folder. Each verified chunk is written as one file named by its chunk ID.

**The library and content sources (S7.1.1 and S7.1.3).** Two classes on the same ports give the library manager of [library-and-downloads.md](library-and-downloads.md) its two Core interfaces; `SteamServices` hands them to the app heads as `LibrarySource` and `ContentSource` over the one session.

- **`SteamLibrarySource`** waits for the license list as the gate does, takes the licenses that count, reads their packages and then their apps in batches of at most 100 with their access tokens, and drops each batch's trees before the next. A license counts when its owner account is 0 or the session's own, and the adapter's flags are neither unusable nor borrowed. An app is listed when one of its depots holds Windows content, by the one rule of `AppInfoReader` (the depot's `oslist`, else the app's, else every platform), and a package of a counting license holds that depot. Each depot is given with `osarch` (32 or 64), `language`, `dlcappid`, `lowviolence`, `sharedinstall`, `depotfromapp` and the public manifest in either form (a section with `gid` and `size`, or the older text value, with `maxsize` as the fallback size). A depot with `depotfromapp` and no `sharedinstall` gets its manifest from that other app's information, read in a follow-up batch, and names that app as its content app. An app that Steam leaves out, or gives only as an address, is counted as unreadable; odd input never throws. `GetAppAsync` rereads one app and keeps the owned sets of the license list it last read, so that it reads the packages again only after the list changed. Failures arrive as `SteamStepException` with plain messages; the log holds counts only.
- **`DepotContentSource`** keeps one depot key per depot in memory, asked for once however many chunks ask at once, copies it for each download and wipes the copy afterwards; it wipes all kept keys, and takes them out of the log filter, when the session signs out and when it is disposed. A manifest needs a request code, asked for again once for the request when a server answers 401 or 403. A server that answers 403 without a token gets one token request, kept per server and depot, and a token that is refused is asked for again once. A request tries at most four different servers; a server that fails moves to the end of the list for every request; the list is fetched again after 10 minutes and when a request has used it up. Without a session, or when Steam cannot be reached, a request that needs Steam fails as `Offline`; no key or code is `NotGranted`; four failed servers are `ServersFailed`; a chunk that SteamKit2 rejects, or a manifest that it reads but that is damaged, is `Rejected`. Chunks go on without a session while the key and the servers are known. It never waits or retries after a delay; the download run does. `SteamKitContent` marks links (`Symlink`) and user configuration (`UserConfig`, `VersionedUserConfig`) in the manifest's entries; SteamKit2 gives file names with the separator of the platform that read the manifest, so consumers accept both.

## 7. Chunk verification

Every chunk is checked against its manifest entry before anything uses it (C-0007 section 4):

1. SteamKit2's `DepotChunk.Process`, which its CDN client runs, decrypts the chunk with the depot key, decompresses it from VZip, Zstandard or PKZip, and checks its length and Adler-32 checksum. A chunk that fails is rejected.
2. `ChunkVerifier` then checks the processed content's length against the entry's uncompressed length, and its SHA-1 hash against the entry's chunk ID. SteamKit2's own tests show that a chunk's ID is the SHA-1 hash of its processed content (`DepotChunkFacts.cs`).
3. Only a chunk that passes both is written. A rejected chunk is counted and never written (S2.3.6).

The SHA-1 check adds a cryptographic match to the Adler-32 one. Its suppression of CA5350 says why: the format chooses SHA-1, and it protects no secret.

The content adapter downloads a chunk as the server sent it, with no depot key, and then runs SteamKit2's processing, `DepotChunk.Process`, apart. Every failure of the processing rejects the chunk, and no other server is asked for it: a failed length or Adler-32 check, bad compressed data or a stream that ends early, a padding that does not decrypt, as with a wrong key, or a zip entry that claims more than the entry's length. A failure that a server, a cache or the network can cause in the download is a download failure, and the next server is tried: an HTTP error with its status, SteamKit2's timeout, an I/O error, SteamKit2's own checks of the response's length (`InvalidDataException`) and the overrun of its fixed buffer (`NotSupportedException`). Anything else, such as a programming error, fails the step with its type. A manifest with a chunk entry that has no valid ID is refused, since such a chunk could be neither downloaded nor checked. Each step works on a copy of the depot key, so fetching the key again while chunks download does not change their key.

**How the tests build a chunk** (the brief left it to this stage). The tests make a chunk the way the depot format has it: content of their own, compressed into a zip with one entry, then encrypted with a random AES-256 key, CBC with PKCS7 behind a random IV that is itself encrypted with ECB, with the entry's ID as the content's SHA-1 hash and its checksum from SteamKit2's public `DepotChunk.AdlerHash`. SteamKit2's `DepotChunk.Process` accepts it and the service's check matches it; a changed byte or a wrong key fails the processing in a way that the adapter counts as a rejection; and an entry with another ID but the same checksum fails the SHA-1 check.

## 8. Logging and secrets

No log line may hold a password, token, depot key, manifest request code, Steam ID or account name (C-0004 section 4, C-0010 section 2, S2.3.11). Every line of the service passes `RedactingLog` on its way to the app's log. It removes:

- each value that the service registered as it learned it, in any case: the account name and the password when a sign-in starts, the refresh token when it arrives or is read from the store, the Steam ID after the logon, as a 64-bit number, in its `[U:1:Z]` form and as its account number, the depot key in hexadecimal and base64, the manifest request code, and each server token. The filter counts each value's registrations, ignoring case, and each place that registers a value takes it out once when it drops it: the attempt its account name and password, and its tokens, when it ends; the token store the sign-in that it was given, which it registers before the write, also when the write then fails, and takes out when it deletes it or holds another; and the gate's steps a key or code that another replaces, and all of theirs with the test data. A value leaves the filter with its last registration, so an attempt that ends never takes out what another still uses;
- whatever has the shape of a secret, whoever wrote it: a JSON web token, a Steam ID as `STEAM_X:Y:Z` or `[U:1:Z]`, a run of 32 or more hexadecimal characters, a run of 40 or more base64 characters, and a number of 15 or more digits. IDs of apps and depots have at most 10 digits and stay.

Exceptions are logged by type only, never by message. SteamKit2's own debug output stays off; a head can turn it on for a developer, and it then passes the same filter. A line that SteamKit2 wrote about a value before the service registered it would rely on the shape rules alone, which is why its output is off by default.

## 9. Tests

| Project | What it covers |
|---|---|
| Paneport.Steam.Tests | S7.1.1 and S7.1.3: the licenses that count, the flag mapping, the library source over fake product information (batches of 100 with tokens, depot fields, `depotfromapp`, apps that Steam leaves out) and the content source over fake content (a key asked once, wiped at sign-out, codes and tokens renewed once, the rotation of servers, each failure kind, cancellation, nothing secret in the log). S2.3.1: the session over a fake connection and manual waits: logon, reconnect with the backoff of section 4 and its limit, moving servers, the foreground return, sign-off with and without the logoff's confirmation, the logoff of another logon, licenses. S2.3.2: every flow, a wrong code, a declined approval and the user's switch to a code, a changed QR challenge, the password dropped on success, cancellation and failure, a new sign-in that cancels the running one. S2.3.3: the store's calls for save, resume, each refused result and sign-out. S2.3.4: the reader on synthetic app information. S2.3.5 and S2.3.6: the steps over fake content, with synthetic chunks whose IDs are their SHA-1 hashes, a changed byte, a wrong length, a chunk that SteamKit2 rejects and a server token after HTTP 403; and real encrypted chunks of the tests' own through SteamKit2's processing (section 7). S2.3.11: the filter's rules, and a full fake run through a capturing log that shows none of the values. The factory and the machine identity. `SteamKitAdapterTests` reaches the adapters over SteamKit2 itself without a connection: the details that the sign-in and the logon send, the login ID, the Steam ID's registration with the filter, the server pick after a move, and how a sign-in ends when its connection ends, over SteamKit2's own sessions on a client that never connects. |
| Paneport.Core.Tests | S2.3.9: the gate page's view model over a fake service and fake steps, through the UI dispatcher; the stub. |
| Paneport.UI.Tests | S2.3.9 and S2.3.10: the page, opened on the shell over the fakes, through the expected state of each of L2 steps 16 to 28, with no password, code or challenge in its text; the states that only a step's fallback reaches, such as a code after an approval wait, a failed resume or missing app information, are not shown; the sign-in boxes ask for a keyboard without suggestions, the password box for a secure one, and the password box masks what it shows; what the QR code draws has the modules of its latest text, also after the challenge changes. That a frame is drawn again after a change (`AffectsRender`) is not checked headless; L2 step 20 shows it on the device when Steam changes the challenge while the code is shown. |

- **Fakes, not mocks**, written for the ports (C-0011 section 1). Waits end only when a test releases them, so the reconnect tests need no clock.
- **Synthetic values.** Account names, passwords, tokens shaped like Steam's, depot keys, manifest codes, server tokens and Steam IDs are made at run time; no test source holds one, and the personal-data check finds nothing in `tests/`. App and depot IDs start at 4,100,000,100, far above any that Steam has assigned.
- **No network.** No test connects to Steam; the factory's test only creates the client.

## 10. Packages, AOT, trimming and the interpreter

| Package | Version | Register row (C-0003 1.7) |
|---|---|---|
| SteamKit2 | 4.0.0-Beta.2 | SteamKit2 |
| protobuf-net, protobuf-net.Core | 3.4.40, protobuf-net pinned explicitly | protobuf-net |
| ZstdSharp.Port | 0.8.8 | ZstdSharp (ZstdSharp.Port) |
| System.IO.Hashing | 10.0.13 | .NET runtime |
| Net.Codecrete.QrCodeGenerator | 3.2.1 | QR code generator (Net.Codecrete.QrCodeGenerator) |

- **Why a beta.** SteamKit2 4.0.0-Beta.1 is the first release that serializes Steam's messages through a compile-time protobuf-net model instead of protobuf-net's runtime model, which reflects over types and emits code: the path that fails under full ahead-of-time compilation without the interpreter (SteamKit2 issue 1466, `avalonia_ui_layer.md` section 2.3). Beta.2 fixes WebSocket teardown and encrypted-connection failures. recelilious approved it on 2026-11-21. Later fixes on SteamKit2's main branch move the pin in a reviewed change once they ship.
- **The interpreter** stays off first in Release, as C-0009 section 3 says. The device check (S2.3.8) runs every step; if one fails, the smallest assembly list that makes it pass, such as `-all,protobuf-net`, goes into `eng/toolchain.json` and this section. On 2026-12-03 a Release build of the device test flavor, `9ce045d`, ran with the interpreter off: the page's summary shows the sign-in by approval and everything from the licenses to the verified chunks, over WebSocket, and recelilious reports the code, QR code and saved sign-ins fine. So `eng/toolchain.json` lists no assembly. The ten chunks of that run are the smallest of the manifest, so it does not show a full-size chunk decompressed, nor each compression format; since L2's integration the step also takes three of the largest (section 6), which L2's acceptance run shows.
- **Trimming.** Our own code reports no trimming or AOT warning. protobuf-net and protobuf-net.Core keep their runtime model's code for callers without a model, and the trimmer reports it: 11 warnings in protobuf-net.Core in the trimmed test app, and one IL2104 each for protobuf-net and protobuf-net.Core in the iOS build, which keeps both whole. On 2026-11-21 recelilious approved an allow list under `eng/` for them, 125 entries ("Excuse exactly these"), and on 2026-11-23 the two IL2045 entries that the iOS build added ("Excuse both"). [`eng/trimming/`](../../eng/trimming/README.md) excuses each warning that the two assemblies give when they are kept whole, by code and method, in 127 entries, each with a justification that cites C-0009 section 3. Two entries are IL2045, from protobuf-net's Reflection.Emit code, which only the iOS build reports because it removes the instances of the attributes that code refers to. The trimmed test app and the iOS heads pass the list's files to the trimmer ([repository-checks.md](repository-checks.md) section 7, [ios-app-head.md](ios-app-head.md) section 12). The SDK reads them through `_ILLinkSuppressions`, an internal item of its own, so a rename would bring the warnings back and fail the builds rather than hide them. The list goes once protobuf-net is clean under trimming. SteamKit2's messages also bring a warning inside the runtime: their `[DefaultValue(typeof(ulong), "...")]` on 64-bit fields needs the runtime's switch for `DefaultValueAttribute` off, which the iOS heads set as the SDK does for other trimmed apps. Each such field has a `ShouldSerialize` method, which protobuf-net uses instead of a default, so the messages serialize as before ([ios-app-head.md](ios-app-head.md) section 12). The iOS build trims SteamKit2, which is marked trimmable, and keeps protobuf-net whole. SteamKit2, protobuf-net and protobuf-net.Core are rooted for trimming only if the device needs it (experiment E10).
- **Suppressions.** Paneport.Steam needs none for SteamKit2's API (C-0010 section 2).
- **The native link on iOS.** Every app that creates SteamKit2's client keeps SteamKit2's machine-information provider for macOS, because SteamKit2 picks its provider at run time, and that provider names DiskArbitration, a framework that iOS lacks. `AppHead.props` drops the framework from the native link of the iOS heads. On iOS, SteamKit2's P/Invokes are looked up at run time, and the provider never runs there ([ios-app-head.md](ios-app-head.md) section 12).
- **The process's start time.** `SteamClient`'s constructor reads `Process.StartTime`, which throws `PlatformNotSupportedException` on iOS. The iOS heads' trimmer stubs it with the default time ([eng/trimming](../../eng/trimming/README.md)). SteamKit2 uses the time only for the start-time bits of its job IDs, which their sequence numbers tell apart (`JobIdsStayApartWithTheStubsStartTime`). The stub goes once SteamKit2 no longer makes the call.

## 11. Networking on iOS

- **HTTP.** The default HTTP handler of .NET for iOS, `NSUrlSessionHandler`, cannot upgrade a connection to WebSocket, which SteamKit2's default transport needs (`avalonia_ui_layer.md` sections 2.3 and 3.4, experiment E11). `SteamServices` gives SteamKit2 a `SocketsHttpHandler` client for every purpose it asks for: the WebSocket connection, Web API calls and content downloads, each its own client, with a 10-second connect timeout.
- **Transports.** SteamKit2 may use WebSocket or TCP; a head can choose TCP only. The gate page shows the transport of the server that the connection picked, and the tester ticks whether a system permission prompt, such as Local Network, appeared, because an app cannot see that prompt itself.

## 12. Threading

| Thread | What runs there |
|---|---|
| SteamKit2's callback thread, a managed worker thread of the connection (C-0004 section 1) | SteamKit2's callbacks, which the adapter passes to the session |
| The session's serial queue, run by whichever thread posts to an idle queue | Every change of the session's state, one at a time, never one inside another |
| Thread pool | The sign-in flows and the gate's steps after their first await |
| UI thread | The gate page; the services' events reach it through `IUiDispatcher` |

The session never blocks a caller: a connection request picks its server on the thread pool, because the first pick may fetch Steam's server list. Its tasks run their continuations asynchronously, so no caller's code runs on the queue.

## 13. The gate page

`SteamGateViewModel` shows what L2 steps 16 to 28 name: the build line; the session's state, whether a sign-in is saved and the transport; the three sign-ins with their stage, the code box, the QR code and the times; the steps with their results; and a summary to copy into the evidence record, which Copy summary copies, brought up to date (S2.0.2): the gate, the build and the device; the sign-in times by method, the license count, the app's depot count, whether the key and the code were obtained, the manifest and the chunks, the transport and the permission prompt; and the memory limit, whether it reached the Game Mode level, the peak footprint, the highest thermal state and each change of it, over the time since the page was made, which a line of the summary gives (C-0011 section 1). The summary goes through `PersonalDataRedactor` ([session-flow.md](session-flow.md) section 8), which takes the names that only the head knows and, from the results of the steps, every account name typed on the page. It never shows a token, key, code or Steam ID; the QR challenge is drawn only. One page lives as long as the app, so its results survive a visit to another page; opening it again resumes only while the session is signed out or offline and no sign-in runs, so a visit records no false resume. A relaunch, as in L2 step 21, starts a new page, so step 20 copies the summary with the sign-in times before it: those of steps 17, 19 and 20, or after step 17's fallback to a code those of steps 19 and 20, since the summary keeps one line for each way of signing in and step 17 notes its own. Each head says where it keeps the sign-in, beside "Token stored" and in the summary: "in the keychain" on the device, "in memory only, for this run" on the desktop head (C-0007 section 3). The password box is a secure text field on iOS, and the account name and code boxes offer no suggestions: the keyboard takes its options from the focused box, and `PasswordChar` alone masks only what the box draws. The headless test `TheSignInBoxesAskForASecureKeyboardWithoutSuggestions` and Avalonia.iOS 12.1.4's sources show the secure field. Steps 17 and 19 check the mask and the keyboard without suggestions, and with a third-party keyboard step 17 also checks the secure field.

- **Desktop run** (L2 brief, M2.3 verification): `dotnet run --project src/Paneport.Desktop`, open Developer, sign in by approval, then Licenses, App info with an app ID, Depot key, Manifest code, Manifest and Chunks. The sign-in stays in memory for the run (C-0007 section 3).
- **Device check** (S2.3.8): the device test flavor's developer menu opens it as "Steam gate"; recelilious runs L2 steps 16 to 28.

## 14. What later stages extend

- **M7.1** builds the library and downloads on the session (its Steam half, the two sources of section 6, is done), the sign-in flows, the saved sign-in, the content port and chunk verification; adds the user's sign-in pages with the QR control; moves the main app to the real service; and decides whether leaving a page cancels its steps.
- **M8.2** uses the session's sign-off without deleting the token and its resume around a Dock session, confirms that Valve's client accepts the SteamClient token, and may need a logon ID of its own, since Steam allows one session per logon ID and public address.
- **M10.2** revisits the interpreter list, the trimming list and the WebSocket setup on .NET 11.

## 15. Open questions and risks

- **The trimming warnings** of protobuf-net: decided, the allow list that recelilious approved on 2026-11-21 and 2026-11-23 (section 10).
- **The interpreter setting** on the device: off, as S2.3.8 found on 2026-12-03 (section 10).
- **An approval while Paneport is in the background.** Approving in the Steam mobile app on the same phone puts Paneport in the background for a while, and iOS may close its socket then. SteamKit2 shows such a drop to a wait in one of two ways, and the adapter reports both as `NoConnection`: it cancels a status poll that is out when the connection ends, or, when the drop comes between two polls, the next poll fails at once with `AsyncJobFailedException` because the client is no longer connected. SteamKit2 also cancels a status poll that Steam leaves unanswered for 10 seconds, which the adapter reports the same way. The flow then asks for a code, on a new connection after a drop and on the same one after such a timeout; the approval itself is lost. A code that the user submits after a drop fails at once in the same way, and so does a sign-in that begins on a client that is no longer connected: both end with words that say the connection ended, as a QR sign-in whose connection ends does. Reading the code in the Steam mobile app on the same phone can drop the connection as an approval can (L2 step 19). A job that Steam itself fails while the connection is up is no drop: it ends a QR sign-in or a code round with words that say Steam could not complete the sign-in, and makes a wait for an approval fall back to a code. The device run shows how often a drop happens.
- **The operating system type** that SteamKit2 reports on iOS is `Unknown`. Steam accepted a sign-in and a logon from the iPhone with it on 2026-12-03.
- **App information over HTTP.** Steam can answer a product information request with an address to fetch it from instead; the steps do not fetch it yet and report the app's information as missing.
- **The app information keys** of section 6 follow the layout that `avalonia_ui_layer.md` section 2.3 describes and that SteamKit2's PICS types carry; the desktop run and the device run of 2026-12-03 each read a real app with them, with no problems reported.
- **SteamKit2's source offer: decided.** recelilious decided on 2026-11-22 that releases and the `ios` job's public artifacts carry SteamKit2's exact corresponding source, made in CI from a pinned upstream commit, and accepted C-0003 1.8 and C-0009 1.2 on 2026-11-23. The `ios` job makes the archive with `eng/mac/make-source-archives.sh` from the pin in `eng/release/bundle-components.json`: the release tag 4.0.0-Beta.2, whose commit the package's nuspec also names, with the submodule `Resources/Protobufs`. It uploads the archive beside the apps, and the notices say where it is ([release-engineering.md](release-engineering.md) sections 1, 5 and 6). The `release` workflow of M9.1 attaches it to each release.
- **Repeated sign-ins** may bring Steam Guard checks or new-device notices (E14), so the tests use fakes and only recelilious signs in.

## 16. Sources

Public material consulted (C-0001 section 6):

- .NET's `Process.cs` and `Process.iOS.cs`, whose `StartTime` throws on iOS: <https://github.com/dotnet/runtime/tree/release/10.0/src/libraries/System.Diagnostics.Process/src/System/Diagnostics>; and the trimmer's substitution format: <https://github.com/dotnet/runtime/blob/release/10.0/docs/tools/illink/data-formats.md>
- SteamKit2 releases, 4.0.0-Beta.1 and 4.0.0-Beta.2: <https://github.com/SteamRE/SteamKit/releases>
- SteamKit2 source at 4.0.0-Beta.2, read for its API and behavior: authentication (`AuthSession.cs`, `AuthSessionDetails.cs`, `IAuthenticator.cs`, `QrAuthSession.cs`), `SteamUser.cs` with the logon's machine name, `HardwareUtils.cs` and `SteamConfigurationBuilder.cs` with the machine identity and the choice of its provider, `Utils.cs` with the operating system type, `SmartCMServerList.cs`, the job manager (`AsyncJobManager.cs`, and `JobID.cs` with each job's timeout and how a job ends when the connection ends or the timeout runs out), the CDN client and `DepotChunk.cs`, and `DepotChunkFacts.cs` with chunk IDs as SHA-1 hashes: <https://github.com/SteamRE/SteamKit/tree/4.0.0-Beta.2>
- SteamKit2 issue 1466, ahead-of-time compilation: <https://github.com/SteamRE/SteamKit/issues/1466>
- SteamKit2 on NuGet: <https://www.nuget.org/packages/SteamKit2>
- protobuf-net: <https://github.com/protobuf-net/protobuf-net>
- Net.Codecrete.QrCodeGenerator: <https://github.com/manuelbl/QrCodeGenerator>
- `SocketsHttpHandler`: <https://learn.microsoft.com/en-us/dotnet/api/system.net.http.socketshttphandler>
- Trimming options and warnings: <https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/trimming-options>
- UIKit's `sceneWillEnterForeground(_:)`: <https://developer.apple.com/documentation/uikit/uiscenedelegate/scenewillenterforeground(_:)>
- Avalonia 12.1.4's `TextInputResponder.Properties.cs` and `AvaloniaView.Text.cs` of Avalonia.iOS, and `TextPresenter.cs`, read at the release's tag: <https://github.com/AvaloniaUI/Avalonia>
- Apple's App Extension Programming Guide, "Custom Keyboard", and Apple's "Enabling Password AutoFill on a text input view"
- Research notes: [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) sections 2.3, 3.4 and 4, and [steam_integration.md](../research/steam_integration.md) on confirming sign-ins.
- Contracts C-0003, C-0004, C-0007, C-0009, C-0010, C-0011 and C-0012, and the [L2 brief](stages/L2-phase-0-gates.md).
