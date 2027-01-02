# Receiving files from a computer

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2027-01-02T11:28Z |

Back to the [design index](README.md).

This document describes the stages S8.5.28 and S8.5.29 (see the [L8 brief](stages/L8-dock-alpha.md)): while one page of the app is open, a browser on a computer in the same local network sends a game's folder or a zip to the phone. Nothing is installed on the computer. The files go into `Documents/Import/`, and the import goes on as it does for any folder there ([session-flow.md](session-flow.md) section 2). It applies the rules "Receiving from a computer" of C-0004 section 4 and the row for the browser's page of C-0010 section 1. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

**State.** All of it is built. `Paneport.Core` holds the server, the transfer on the disk, the browser's page, the choice of the phone's address and the view models of the app's two pages (S8.5.28, S8.5.29). The iPhone head holds these pages and what iOS has to tell them. It has run in the iOS simulator, against a sender of our own on the same Mac. Nothing here has run on a phone, and section 12 says what that leaves open.

Facts that come from outside this repository are marked **(read)** in the sources of section 13, **(measured)** on the workstation for the design, or **(believed)**.

## 1. When it is the better way

| Way | What it needs | Where it is weak |
|---|---|---|
| This one | A browser on the computer, and one network | No encryption. The app must stay in front. Slower than a cable |
| Files app, "Connect to Server", then a copy into Paneport's Import folder | A shared folder on the computer, with a name and a password | Setting up the share is the hard part for most players. A copy that was cut off starts again (believed) |
| Paneport's folder picker on such a share | The same | See below |
| Cable, with Apple's "Apple Devices" app on Windows | That app and a cable | The app has to be installed. Files are dragged onto Paneport in its list (read) |

**The folder picker on a share.** The import can read such a folder, because it copies every folder that is picked outside the app. Three things speak against it as the usual way:

- iOS 26.1 did not let an app pick a folder that the share gives for reading only. Apple's engineer saw it work for folders that can be written to, and named 26.2 beta 3 as repaired (read, in Apple's forum). Nobody has tried it with Paneport.
- On some network drives the listing comes back empty without an error (read, in Apple's forum). The import would then say that the folder holds no program.
- The import deletes its unfinished copy when it fails, so a copy of 40 GB that breaks off starts from zero. It also opens each small file by itself over the network, which is slow (believed).

For a very large game a cable is steadier, and a player who already has a share needs nothing new. This way is for everybody else: no setup, no account, no program to install, and a transfer that goes on after a cut.

## 2. What the player does

1. Taps "Receive from a computer" in the sheet that adds a program. The page shows an address and a code of six digits.
2. Opens the address in a browser on the computer and types the code.
3. Chooses the game's folder or a zip there, or drops one onto the page. A browser may ask whether to upload the folder (believed).
4. Waits. The app stays on its page with the screen on, and the computer stays awake.
5. When everything has arrived, the sheet goes on by itself. A folder becomes the program to add. A zip gets a page of its own first, with one button: it is unpacked beside itself in `Documents/Import/` and then deleted, and the sheet goes on with the folder.

**After a cut** nothing that has arrived is sent again, but for the last 256 MiB in one case (section 6).

| What happened | What the player does |
|---|---|
| The Wi-Fi was gone for a while, or the player left the app and came back, and the address is the same | Nothing. The browser's page asks until it reaches the phone, and goes on |
| The app was closed, or iOS ended it | Opens the page in the app again and types the new code. The page in the browser still has the folder |
| The page in the browser was loaded again | Chooses the same folder again. Only what is missing is sent. The tab still has its session |
| The page in the browser was closed | Asks for a new code in the app, types it, and chooses the same folder again |
| The phone changed networks, so its address changed | Opens the new address, types the new code and chooses the folder again |

**A folder that changed.** A file counts as the same when its path, size and time of change are the same. When a list would throw away bytes that have arrived, the phone asks first, with their amount. Until the answer nothing is deleted and nothing is received. A file that changes while it is sent, or that the browser cannot read, stops the browser's page, which names the file and asks for the folder or the zip again.

**Another folder** is refused while a transfer is unfinished. The browser's page names the unfinished one. The player finishes it or deletes it in the app. The app never deletes it by itself. While the browser's page has a folder, sending or waiting, a button lets it go so that something else can be chosen.

## 3. The address, and what iOS allows

The app shows `http://` with the phone's address and the port. The `http://` is shown because a browser may otherwise try https first.

- **One address at a time.** The server listens on one IPv4 address. `PhoneAddressSource` chooses it from the list that .NET has of the phone's interfaces, and takes the first of these that is there:
  1. An address of the Wi-Fi.
  2. That of the phone's own hotspot, whose interface is called `bridge100` or the like (believed).
  3. An address that the phone made for its Wi-Fi itself, because nobody else gave it one.
- **Never mobile data or a VPN** (`pdp_ip0`, `utun3`), although both can have a private address. JIT needs a VPN on the phone, so one is often on, and no computer reaches the phone there.
- **Which interface the Wi-Fi is** comes from iOS: `WifiWatch` in the iPhone head holds an `NWPathMonitor` for the Wi-Fi alone, which names it also while a VPN is on. Until it has spoken it is `en0`, as on every iPhone so far (believed).
- **The UI thread never waits for it.** The page asks once a second. The source answers with what it found last and looks again on a worker thread, and it also looks when iOS says that the Wi-Fi changed. So a change shows a second later at most.
- **No other address.** The server listens on that address only, never on all of them, so mobile data and a VPN have no address to call.
- **Which computers.** A computer is heard when its address is in the private ranges of RFC 1918, in the link-local range of RFC 3927, or in the phone's own network. Any other one is closed without a word (`LocalNetwork`).
- **The port** is 8080, and the next free one up to 8089 when it is taken. The last port is tried first, so the address in the computer's browser stays right.
- **No IPv6.** An IPv6 address is long to type, and a browser takes no link-local one. A global one could also be reached from the internet when the router lets it through.
- **The phone's name appears nowhere.** It may hold a person's name. The app never reads it, sends no name in any answer, and uses no Bonjour.
- **No permission and no new key of `Info.plist`.** Apple's TN3179 lists listening for and accepting TCP connections as needing no local network access (read). So the app opens no connection of its own and announces itself by no name (believed to be enough on iOS 26 and 27).
- **The background.** Apple advises to close the listening socket when the app goes to the background and to open it again in front (read). The server has `CloseAsync`, which has closed the listener and every connection before it returns, and `OpenAsync`. When address and port are those of before, code and session still hold.

## 4. The wire

HTTP/1.1 without encryption, read by a small reader of our own over a `Socket`. `HttpListener` was not taken: on Unix systems, and so on iOS, .NET 10 builds it in managed code, where the limits for a slow head and a slow body are not supported (read). Those are the limits that a server in an open network needs. ASP.NET Core has no runtime for iOS (believed), and any package needs a row in C-0003.

### 4.1 Requests

`<own>` is the shown address with its port.

| Request | Body | Limit of the body |
|---|---|---|
| `GET /`, `GET /page.css`, `GET /page.js`, `GET /texts` | none | |
| `POST /code` | `{"code":"482915"}` | 1 KiB |
| `GET /state` | none | |
| `POST /list` | The list (4.2) | 32 MiB |
| `POST /data?list=<number>&at=<number>` | The bytes of one part, raw | 1 byte to 8 MiB |

The server asks for these headers:

- `Host: <own>` on every request.
- `Origin`, where it is there: exactly `http://<own>`. `null` is refused.
- `Paneport-Session: <secret>` on `/code`, `/state`, `/list` and `/data`. Before there is a secret it is sent with an empty value. The header itself must be there, because it is what makes a browser ask first for another page.
- `Content-Length` on every POST. `Content-Type` is ignored.

A head is refused with `badRequest` when it has a `Transfer-Encoding`, a second `Host`, `Origin`, `Content-Length` or `Paneport-Session`, a folded line, a blank before a colon, a control character, or a `GET` with a body.

### 4.2 The list

```json
{"kind":"folder","name":"Orchard","choice":"9f3c61a0b27d4e58","files":[{"path":"game.exe","size":1048576,"time":1767225600000},{"path":"data/empty.txt","size":0,"time":1767225600000}],"folders":["saves"]}
{"kind":"zip","name":"Orchard.zip","choice":"04d1e7b95a8c2f36","files":[{"path":"Orchard.zip","size":734003200,"time":1767225600000}],"folders":[]}
```

| Property | Means |
|---|---|
| `kind` | `folder` or `zip` |
| `name` | The top folder's own name, or the zip's |
| `choice` | 16 hexadecimal digits that the browser's page makes at random when the player chooses the folder or the zip. It may be left out. It is no secret, and it is not logged |
| `files` | The files in the order in which their bytes are sent |
| `folders` | The folders that hold nothing at all, each by its path below the top folder. It may be left out, and a zip has none: its own empty folders come out when it is unpacked |
| `path` | Below the top folder, with `/` between the names; for a zip its name once more |
| `size` | Bytes |
| `time` | When the file was changed, in milliseconds since 1970 |

**The files go as one line of bytes.** All files of the list are laid end to end, also those that are there already. `at` is the place of the next missing byte in that line, and `until` how far a part may go without meeting a file that has something. A part begins at `at` and ends at `until` or before it. So no list of missing files crosses the wire, and a transfer's state is two numbers. The browser joins many small files into one part.

**A list that arrived already is not taken again.** The phone keeps the `choice` of the transfer that arrived last, for this run of the app. A list with that number is answered with `done` and the same name, whatever happened since: the app's page took notice of the arrival, a new code, another connection. The browser's page sends such a list when it did not hear that all had arrived. Every other list is a new transfer: a player who chooses the same folder again wants it again.

**A list is checked as a whole, before anything is written** (`TransferList`). The first fault is told:

| Refused | When |
|---|---|
| `badList` | It is not this JSON, or a property of a file is missing |
| `noProgram`, `tooManyFiles` | It has no file, or more than 200,000 files and empty folders together |
| `badName` | The top name is no name of Windows, or longer than 240 bytes of UTF-8 |
| `badList` | A zip's list is not the one file of its own name, ending in `.zip`, or names a folder; or `choice` is not 16 hexadecimal digits |
| `badName`, `pathTooLong` | A path of a file or a folder holds a `\`, or the file manager's rules for a path refuse it; `pathTooLong` when it is longer than 1,024 characters |
| `badList` | A size is negative, or the sum passes 64 bits |
| `pathTooLong` | A path with its place under `receiving/new/` is longer than 950 bytes. iOS takes 1,024 (believed), and the import moves the folder to a place whose path can be longer |
| `sameNames` | Two names are one for Windows or for the phone, also a folder that is spelled in two ways, or a name is a file and a folder. A folder of `folders` may not be named twice, be a file or lie below one |
| `noProgram` | A folder holds no `.exe` |

A `\` is refused first because `InstallPath.TryParse` takes it for the end of a folder, while a file on a Mac or on Linux may have it in its name. Names are compared as `PathTable` does, without case and in one form of their accents, because APFS takes two forms of "é" for one name.

### 4.3 The one answer

Every answer to `/code`, `/state`, `/list` and `/data`, and every refusal, is one JSON object of the same shape, whatever its status code (`ReceiveAnswer`). The browser's page goes by the object and never by the code. A property without a value is left out.

| Property | When |
|---|---|
| `step` | Always: `code`, `busy`, `choose`, `asking`, `receiving` or `done` |
| `error` | The request was refused (4.5) |
| `secret` | Only in the good answer to `/code`: 64 hexadecimal digits |
| `left` | With `wrongCode`: the tries that are left |
| `list` | With `asking` and `receiving`: the number of the list, from 1 |
| `name` | A transfer is under way, done, or unfinished on the phone |
| `zip` | `true` when what `name` names is a zip, else left out |
| `at`, `until` | With `receiving` |
| `have`, `total` | With `name`, in bytes |
| `lost` | With `asking`: the bytes that would be thrown away |
| `short` | The bytes to free on the phone, when there is too little room |
| `file` | The name at fault, as the browser sent it |

Without a valid secret `step` is `code`, or `busy` when another browser has the session, and the answer holds nothing of the transfer: only `step`, `error`, `left` and, after a good code, the secret with the state of the moment.

### 4.4 Good answers

Status 200. `/texts` and the page's files are their own content.

```json
GET /state, no secret         {"step":"code"}      {"step":"busy"}
GET /state, nothing yet       {"step":"choose"}
GET /state, unfinished        {"step":"choose","name":"Orchard","have":3200000000,"total":8000000000}
GET /state, too little room   {"step":"choose","short":2100000000}
POST /code                    {"step":"choose","secret":"<64 hex digits>"}
POST /list, taken             {"step":"receiving","list":3,"name":"Orchard","at":0,"until":8000000000,"have":0,"total":8000000000}
POST /list, asks first        {"step":"asking","list":4,"name":"Orchard","have":3200000000,"total":8000000000,"lost":1100000000}
POST /data                    {"step":"receiving","list":3,"name":"Orchard","at":8388608,"until":8000000000,"have":8388608,"total":8000000000}
POST /data, the last part     {"step":"done","name":"Orchard","have":8000000000,"total":8000000000}
```

A list of which everything is there, or that holds only empty files, is answered with `done` at once, and so is the list that arrived last when it comes again (4.2). After `asking` the browser's page asks `GET /state` until the step is `receiving` with the same `list` (the player said yes) or `choose` (said no). `GET /state` with the secret looks at the free space again.

`/texts` gives `{"lang":"en","texts":{...}}` in the app's language, `en` or `zh-CN`. The keys are the property names of `ReceivePageTexts` with a small first letter. The page fills in `{have}`, `{total}`, `{name}`, `{size}`, `{left}` and `{count}`.

### 4.5 Refusals

The object has `error`, the `step` of the moment and the properties of that step.

| Status | `error` | Means |
|---|---|---|
| 400 | `badRequest` | No request that the server takes: a faulty head, a faulty query of `/data`, a part without a byte, a body of `/code` without a code |
| 400 | `badList` | See 4.2 |
| 401 | `noSession` | No secret or an old one, for `/list` or `/data` |
| 403 | `foreign` | A wrong `Host` or `Origin`, or no session header. No try of the code |
| 403 | `wrongCode` | With `left` |
| 404 | `noSuchPage` | Also `/favicon.ico` |
| 405 | `badMethod` | With the header `Allow` |
| 408 | `tooSlow` | The head was begun and was not whole within 10 s |
| 409 | `busy` | `POST /code` while a browser has the session. No try |
| 409 | `otherFolder` | Another folder or zip of which something has arrived is unfinished, or one of the same name and the other kind |
| 409 | `noList` | The part belongs to no list that is taken, such as after a new start of the app |
| 409 | `position` | The part does not begin at `at`, or passes `until`. The answer has the right numbers |
| 411 | `badRequest` | A POST without `Content-Length` |
| 413 | `tooLarge` | The body passes its limit |
| 422 | `badName`, `sameNames`, `pathTooLong` | With `file` |
| 422 | `noProgram`, `tooManyFiles` | |
| 431 | `tooLarge` | The head passes 16 KiB |
| 500 | `failed` | The phone could not write or move files |
| 503 | `programRuns` | A Windows session starts or runs |
| 507 | `noSpace` | With `short` |

**A refusal must reach the browser.** A server that answers and closes while the body is still coming loses the answer (measured). So where `Content-Length` is known and at most 32 MiB, the server reads the rest of the body, throws it away and then answers. In other cases it answers, closes its sending side, reads and drops for at most 2 s, and closes.

A request that was ended gets no answer: one that a newer list or part replaced, and one whose connection was closed for a new code or with the server.

### 4.6 The order of the checks

| Step | Refused as |
|---|---|
| 1. At the connection: the computer is near, and there is a place for it (4.8) | Closed without a word |
| 2. The head | 400, 408 or 431 |
| 3. `Host` and `Origin` | `foreign` |
| 4. A `GET` of anything but `/state`, `/code`, `/list` and `/data`: a file of the page, which needs no session | `noSuchPage` |
| 5. The session header is there | `foreign` |
| 6. The path is known, and only `/data` has a query | `noSuchPage` |
| 7. The method | `badMethod` |
| 8. `GET /state` is answered | |
| 9. The query of `/data` | `badRequest` |
| 10. `Content-Length`, its limit, and a part of no byte | `badRequest` (411), `tooLarge`, `badRequest` |
| 11. `/code`: its JSON, whether a browser has the session, the code | `badRequest`, `busy`, `wrongCode` |
| 12. `/list` and `/data`: the secret | `noSession` |
| 13. The transfer's own checks (section 6) | As 4.5 |

The secret is checked before the body of a list or a part is read into anything.

### 4.7 Headers of every answer

```
Content-Length: <n>
Content-Type: application/json; charset=utf-8        (the page's files: their own)
Cache-Control: no-store
X-Content-Type-Options: nosniff
Referrer-Policy: same-origin
Cross-Origin-Resource-Policy: same-origin
Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'
Connection: keep-alive | close
```

`Referrer-Policy` is not `no-referrer`: with it a browser may send `Origin: null` with a POST (read, Fetch), which is refused. There is never an `Access-Control-` header. A connection stays open only for the browser with the session. Every answer without it closes, and so do the page's files.

An answer with the step `done` closes its connection too, in the gentle way of 4.5, and only then does the phone count the browser as told (`HasToldDone`). The app's page closes the server soon after that, and a connection that is closed at once can lose an answer that is still on its way.

### 4.8 Limits

| What | Limit |
|---|---|
| Connections at once | 8. A further one takes the place of one that has not shown the session: of those, the oldest of the address that holds the most, the new one counted in. It is closed at once when all 8 have shown the session |
| Head of a request | 16 KiB |
| First byte of a head | 10 s, and 60 s on a connection that has answered the session |
| Head from its first byte | 10 s |
| A body that stands still | 30 s |
| A body of a request without the session | 10 s in all |
| An answer that is not taken | 30 s |
| Memory of a connection | One buffer of 256 KiB; a list is also held whole while it is read. Up to 8 buffers of ended connections are kept for the next ones, until the server closes: a new array of this size each time would keep the collector busy |

One list or part is taken at a time. A newer `/list` or `/data` of the session ends the one before it, whose connection may be dead without the phone knowing.

## 5. The browser's page

Plain HTML, CSS and JavaScript in `Receiving/Page/`, embedded in the assembly, with no framework and nothing from another server (`ReceivePage`). It has no words of its own: all come from `/texts`, and a file's name is shown as text, never as HTML.

- **Choosing.** A button for a folder (`<input webkitdirectory>`), one for a zip, and a field to drop either onto (`webkitGetAsEntry`). Chrome and Edge give at most 100 entries of a dropped folder at a time, so it is asked until nothing comes (read). Another kind of archive is refused with a sentence that says to unpack it on the computer. Each choice gets a number of its own (4.2), from `crypto.getRandomValues`, which works over plain http.
- **Empty folders.** A dropped folder is walked by the page, so it names the folders that hold nothing. The button for a folder cannot know them, as the browser names files only. A sentence below the buttons says so, and that a drop or a zip brings them.
- **The page's own limits.** 200,000 files and empty folders, and a list of 32 MiB. A part holds at most 8 MiB of at most 256 files; the phone does not count the files of a part.
- **The code.** The field sends by itself at six digits. Full-width digits and pasted blanks are taken.
- **The session.** The secret is kept in the tab's `sessionStorage`, so a page that is loaded again keeps it and no other tab gets it.
- **One loop, one request at a time.** The next part is read while one is sent.
- **Letting go.** "Choose something else" forgets the chosen folder and shows the choice again, with the line about the unfinished transfer. What has arrived stays on the phone. A request that is under way goes on to its end, so a list that was on its way can still be taken, as an unfinished transfer with nothing in it, which gives way to whatever comes next (6.1).
- **A Mac's icon file.** A folder with a picture of its own holds a file named `Icon` with a carriage return. Windows refuses the name, so the page leaves exactly these files out of the list.

| Request | The page gives up after |
|---|---|
| `/state`, `/code`, `/texts` | 10 s |
| `/list` | 120 s |
| `/data` | 60 s. What arrived of it counts, so a very slow network moves on too |

| The page sees | It does |
|---|---|
| No answer, or an `error` that it has no sentence for | Says that the phone is not reached, waits 2 s, asks `GET /state`, without an end |
| `code` | Forgets the secret, keeps the chosen folder, asks for the code |
| `busy` | Says so and asks every 2 s |
| `choose` with no folder chosen | Shows the buttons, and the line about an unfinished transfer when something of it has arrived (`have`). With `zip` the line says to choose the same zip again. While there is a `name` it asks every 2 s, and a sentence about the unfinished one goes once the phone no longer has it |
| A chosen folder whose list has not been sent | `POST /list` |
| `choose` after `asking` | The player said no: says that the phone kept what has arrived, and lets go of the folder |
| `asking` with its number | "Answer on the phone", asks every 2 s |
| `short` | Says how much, asks every 2 s and goes on when it is gone. With no folder chosen, a sentence about why the last one was let go, such as that another one is unfinished, stays in its place. With no folder chosen and nothing of which something has arrived it says nothing of room |
| `receiving` with its number | The next part from `at`. After the same `position` twice it waits 2 s first |
| Another number, or `noList` | `POST /list` |
| `receiving` with `at` = `total` | The phone's last step failed, or takes long: waits 10 s, asks `GET /state`, and sends the list again only when the answer still says that everything is there |
| `programRuns`, `failed` | Says so, waits 10 s, asks again |
| A list refused for its content | Says so with the name at fault, and lets go of the folder |
| `done` | "Done", and stops |
| A chosen file cannot be read, also one that changed or that another program holds | Names the file, and lets go of the folder. The phone keeps what it has |

The browser asks before a page with a chosen folder is left.

**What plain http takes away** (read): a folder that the page could open again by itself, keeping the computer awake, service workers and hashing. So the page says to keep the computer awake, and asks for the folder again after it was closed.

## 6. The disk

The transfer (`Transfer`, `TransferFolder`) keeps one unfinished transfer in `Library/Application Support/Paneport/receiving/` (`StorageLayout.Receiving`), which is left out of backups.

| Entry | Means |
|---|---|
| `draft` | A list that is being written. Worth nothing |
| `list.json` | There is an unfinished transfer, and this is its list |
| `whole.json` | The list under another name: everything is there, only the move is left |
| `new/<name>/<path>`, for a zip `new/<name>` | The files that have arrived |

A list on the disk is the list of the wire with `"format":1` in front; one without `folders` or `choice` is read as well. **The length of each file is the only record of what has arrived**, so no second record can disagree with the files. No file is given a length ahead of its bytes. Every change but the writing of a part goes through `IFileOps`.

### 6.1 The order of the changes

**A new transfer:**

1. Check the whole list (4.2) and the room. A Windows session that starts or runs refuses it. Nothing is written for a refusal.
2. Delete what lies in `receiving/` without a list.
3. Write the list to `draft`, which is flushed to storage.
4. Rename `draft` to `list.json`. From here on there is a transfer.
5. Renew the folder's backup mark.

**A transfer of which nothing has arrived gives way.** The browser's page can let a folder go while its list is on its way, and the phone then has a transfer with not a byte in it. Another folder or zip takes its place without a question: it is deleted, and the new transfer begins. While it is not being received the status names nothing, so it is not shown as unfinished.

**A changed list** of the same name and kind:

1. Check. Add up the bytes in `new/` that belong to no file of the new list with the same path, size and time, or that pass its size. That is `lost`.
2. When `lost` is more than 0, answer `asking`, keep the new list in memory and change nothing. A "yes" goes on; a "no" forgets the new list.
3. Delete those files, and the folders that this emptied.
4. Then write `draft` and rename it to `list.json`. The other order would let the new list take an old file of the same size for its own. An equal list writes nothing. Other empty folders make another list, which loses nothing and so asks nothing.

A "yes" with too little room keeps the question. A "yes" while a program runs does nothing.

**A part.** The list number must be the one that is taken, and the part must begin at `at` and not pass `until`. Then, for each piece of at most 256 KiB that arrived: look for a session; cut the piece at the ends of files; make the folder of a file at its first byte; write; move `at` and `have` on. A file stays open until its last byte or the end of the part. A file of 256 MiB or more is flushed to storage at its end. A file that is shorter than what has arrived of it fails the part, so that no hole of zeros arises. A file that is longer than the list says is cut back first.

**The end,** when the last byte is there, and also for a list of which all is there. Nothing ends it early.

1. Delete below `new/` every link and every file that the list does not name.
2. Make the empty files of the list.
3. Compare every length with the list. Where one differs, the phone takes the lengths from the disk and goes on receiving.
4. Make the empty folders of the list, then rename `list.json` to `whole.json`.
5. Through the `FileWorkGate`: look for a session once more; make `Documents/Import/` if it has gone; rename `new/<name>` into it in one step, under the next free name when the name is taken. A link where the Import folder should be fails the move.
6. Delete `whole.json` and `new/`. The step is `done`, and the list's `choice` is kept (4.2).

Until step 5 `Documents/Import/` shows nothing of the transfer.

**A deletion by the player** ends a part that runs, and deletes `whole.json`, `list.json` and `new/`, the lists first. After the step `done` it does nothing.

**A failed write or move.** What stands in the way of the list's files is removed, and the lengths are read from the disk again. With too little room the answer is `noSpace`, else `failed`.

### 6.2 After an end of the app

`RecoverAsync` runs once in each run of the app, before anything else of the transfer.

| Found | Does |
|---|---|
| `whole.json` without `list.json`, and every file of it at its length | Steps 5 and 6 of the end. While a session runs, or when the move fails, it becomes `list.json` again |
| `whole.json` without `list.json`, and a file short or missing | It becomes `list.json` again |
| `whole.json`, and `new/<name>` is gone | The files reached `Documents/Import/`: deletes what is left |
| `list.json` | Deletes a `whole.json` beside it, reads the list and measures `new/` |
| A list that cannot be read, over files | A transfer of which no file is known, under the first name in `new/`. A list of that name and kind then asks before anything is deleted |
| Neither list | Deletes `draft` and `new/` |

| The app ended | Then |
|---|---|
| At a new transfer, before `draft` was renamed | As if no list had come |
| After the rename | An unfinished transfer with 0 bytes |
| At a changed list, among the deletions or before the rename | The old list with fewer files. The browser sends its list again, and the phone compares again |
| In a part | Each file is as long as what was written. The next part goes on in the middle of it |
| At the end, before `whole.json` | An unfinished transfer with all its bytes. It needs the computer once more, for 256 MiB at most |
| Between `whole.json` and the move | The next start moves it |
| After the move | The next start deletes what is left |
| In a deletion, after `list.json` was gone | The next start deletes the rest |

### 6.3 The last 256 MiB again

The app cannot tell whether only it ended or the phone went down. When the phone went down, a file can have its length before it has its bytes. So the first list that is taken in each run of the app, over files of an earlier run, treats the 256 MiB that were written last as missing: files by their time of change, the newest first, the last of them only its tail. By time and not by the place in the list, because after a changed list the newest files can lie anywhere. Nothing is deleted or cut for it: the bytes are written over in place. What lay further back is believed to be stored by then.

**The gap that stays.** It needs a phone that really went down, and then an end of the app again while those bytes are being sent, which takes some seconds. The file that is being written over is then the newest. Its whole length can use up the 256 MiB, and other files that were taken stay unchecked. Closing this would need the taken ranges kept on the disk.

### 6.4 Room

`short` is what has to be freed: the bytes that are not on the disk yet, 4,096 for each file of which nothing is there, and 256 MiB (`GameImporter.SpaceMargin`), less the free space, and for a changed list less `lost`. It is looked at with each list and before each part, because downloads may run meanwhile, so a phone that fills up stops early and keeps what has arrived. Free space that is not known counts as enough, as for the file manager. Where nothing is left to write, no room is asked for.

### 6.5 What runs beside it

- **The app goes to the background in a part.** The server closes the sockets, so the part ends and its file is closed. What was written counts.
- **Two parts at once.** The newer one ends the older one. The transfer lets it in only when the older one has left, and by then `at` is right.
- **A Windows session** that starts while a part arrives ends the part with `programRuns`.
- **Logs** hold counts, sizes and the type of an exception, and no name, path, address, code or secret (C-0012 section 4).

## 7. Safety

**What protects the phone in a shared network:**

- The server listens only while the app's page is open and the app is in front, on one address, and hears only computers near it (section 3).
- **The code.** Six digits from the system's random source, used up by the browser that types it. Another browser is then told that one is connected. After ten wrong codes the server stops listening until the player asks for a new code, so a guess succeeds once in about 100,000 codes.
- **The session.** The code is exchanged for a secret of 256 bits, compared in constant time, as the code is. A new code ends it and every connection.
- **Other web pages in the same browser** get nothing. There is no cookie. The header of our own makes a browser ask first when another page sends such a request (read, Fetch), and the app never agrees. `Host` must be exactly the shown address and port, which stops a foreign name that points at the phone. A request refused for these reasons is no try of the code.
- **One way.** No request reaches a file outside `receiving/`, gives out what a file holds, or starts a program. So nobody can take a game out of the app this way (C-0001 section 5).
- **Names and sizes** are checked for the list as a whole (4.2), and no file gets more bytes than its size in the list. No link arises, because only plain files and folders are made.
- **Bounds** for what a stranger can ask of the phone (4.8). A computer with one address, however many connections it opens and however slowly it sends, pushes out only its own once it holds more than the player's browser. The log counts refusals and writes no line for each, so nobody can fill it.

**What does not protect it.** There is **no encryption**. Others in an open Wi-Fi, and with some effort in one whose password they know, can read everything that is sent: names, files, the code and the session's secret. They can also change it, change the page on its way to the computer, or send files of their own in place of the player's, for example a changed program. That program would then run inside the app when the player starts it. Anyone in the network can also see that the phone listens, open the page, and disturb the receiving with many connections or with ten wrong codes. A connection that has shown the session is never closed for another, so strangers who only connect do not stop a transfer. What is left of that disturbance: one who uses many addresses, and opens connections faster than the player's browser sends its request on a new one, can still close it before it has shown the session. The browser then tries again, a load of the page can come out incomplete, and a code has to be typed again. So the app advises against a public Wi-Fi. A certificate that browsers trust does not exist for an address in a home, and a certificate of our own would only bring a warning that teaches players to click it away.

## 8. The pages in the app

Two view models, `ReceiveViewModel` and `UnzipViewModel`, and the iPhone's pages that show them.

**How it gets there.** The head makes one `FileReceiver`, which holds the one transfer and the one server, and puts it into `GameServices`. `AppStart` calls `RecoverAsync` at the start, beside that of the file manager. The sheet that adds a program (`ImportViewModel`) then offers to receive, shows a grey line about an unfinished transfer or one whose files are being put in place, and opens and closes the page. What has arrived closes it and goes on as if the player had chosen it: a folder is read, and a zip opens its page. The files of a folder are then only moved into the library, so a game needs its room once. Once the page is closed and an end that still ran is over, the sheet reads the Import folder again, so what arrived as the page was closed is listed, a folder as well as a zip. A sheet that is opened while an end runs does the same once that is over.

**It looks.** The server and the transfer each publish one status object (`ReceiveServerStatus`, `TransferStatus`) and raise no events. The server's says when the browser was last heard, and when bytes of a list or a part last came. The page reads both once a second, so a fast transfer never floods it. It listens only while it is shown, and closes the server inside the handler that says that the app went to the background, not later, because iOS suspends the app soon after. In front again it listens again. Leaving the page closes the server, makes a new code, which ends the session, and answers an open question with "no". An answer of the player counts only for the question that the page shows: when another list has taken its place meanwhile, nothing happens, and the next look shows the new question.

**A computer that is gone** asks nothing, so while room is missing the page asks for the free space itself, once a second, off the UI thread and never twice at once.

The first row that holds decides what is shown:

| Holds | Step | Listens | Says, and offers |
|---|---|---|---|
| The app is in the background | As before | No | |
| A Windows session starts or runs | `ProgramRuns` | No | Nothing can be received now |
| Too many wrong codes | `TooManyCodes` | No | "Receive again", which makes a new code |
| Everything is there | `Receiving` | Where it can | Everything has arrived. The sheet goes on once the browser was told, or after 5 s |
| The phone has no address | `NoNetwork` | No | The phone is not connected to Wi-Fi |
| No port could be opened | `NotOpened` | No | "Receive again" |
| Everything has arrived and the end of the transfer runs | `Receiving` | Yes | Everything is here, and the files are being put in place. Name, bar and amounts. The browser waits quietly for the answer to its last part, so how long it is silent does not count. Leaving the page asks nothing then, as the end goes on |
| The transfer asks | `FolderChanged` | Yes | How much of what has arrived will be deleted; with too little room also how much is missing. "Go on", "Not now" |
| Too little room, and a computer is connected. For a list that was refused, only while its browser still asks, which it stops when the player lets the folder go there | `NoRoom` | Yes | How much to free. "New code". With a transfer unfinished and nothing being sent, also "Delete what has arrived" |
| A list of this session is taken, and the browser was not heard for over 10 s | `CutOff` | Yes | It comes back by itself. "New code" |
| A list of this session is taken, and for over 20 s no bytes of a list or a part came, though the browser still asks | `Connected` | Yes | As in the row of `Connected`, with the unfinished line and its button. The browser's page was loaded again, let the folder go, or waits |
| A list of this session is taken | `Receiving` | Yes | Name, bar, amounts and the time left |
| A computer is connected | `Connected` | Yes | Choose the folder there. "New code" |
| The address is another one than before, and no computer has typed the new code | `AddressChanged` | Yes | The new address and code |
| Else | `Waiting` | Yes | The address and the code, that both need the same Wi-Fi and not a public one, and what to look at when the address does not open |

- With an unfinished transfer, `Connected`, `AddressChanged` and `Waiting` also say which, and offer "Delete what has arrived". The button only asks. The question says how much has arrived and that it would have to be sent from the start, and its yes deletes.
- "Nothing is being sent" means that no list of this session is taken, or that no bytes of a list or a part have come for over 20 s. Those 20 s, like the 10 s of `CutOff`, begin again when the app comes back, when the phone stops waiting for room or for the player's answer, and when an end of the transfer is over that did not complete it.
- Leaving while files arrive asks: stop receiving? What has arrived is kept. Where leaving stops nothing, it asks nothing. A question goes by itself when what it is about has ended, and with the page.
- `KeepAwake` keeps the screen on. The hold is given back after ten minutes in which the step, the server's state and the amount that has arrived did not change, and taken again at the next change. A browser that only asks does not count.
- A write that fails for another reason than room has no step of its own: the page shows `Receiving` without progress, and the browser's page says that the phone could not store the files.

**What the iPhone shows.** The page stands over the list of the sheet, with iOS's bar and its back button.

- **While it waits**, a card holds the address and the code, as large as fits and in digits of one width, the code in two groups of three. VoiceOver reads the code digit by digit. With the largest texts the address takes more lines, which end after a dot or the colon, because half a number is easily typed as a whole one. Around the card stand one sentence, the unfinished transfer and the help.
- **While something is under way**, a card holds the name, the bar and the amounts.
- **Every other step** is iOS's page for missing content: a symbol, a heading and a line.
- At most two buttons stand at the end of the sheet, where a thumb reaches them. With the largest texts, and on a phone on its side, they scroll with a card, which would have too little room above them. One is filled only where it is what the player wants next. "New code" is gray, and the one that deletes is red.
- **The sheet** covers the shelf and is modal, so nothing behind it can change the page. While files arrive, a swipe down asks as the back button does, and a swipe to the side does nothing. Closing the sheet closes the page, and with it the server.

**The page of a zip** (`UnzipViewModel`) is there for every zip that lies in `Documents/Import/` itself, however it came there. The sheet lists them below the folders.

1. It reads the zip's list, and says how much room the contents take. Too little room is said here, before anything is written, with how much to free. A zip that the file manager cannot unpack says why.
2. "Unzip and go on" unpacks it, with a bar and a cancel. The line below the button says that the zip is deleted afterwards.
3. The file manager does it, as in the Files tab ([file-manager.md](file-manager.md) section 5): the folder comes into its place in one step once it is whole, an end of the app in between is taken back at the next start, and the names follow the language of the programs.
4. Only then is the zip deleted, by the file manager too. A zip that cannot be deleted stays in the list, and the sheet goes on all the same.
5. While it unpacks, neither the back button nor a swipe leaves, because nothing else would show that it goes on.

The texts are in `Texts/ReceiveTexts.cs` and `Texts/UnzipTexts.cs`, in English and Simplified Chinese.

## 9. Where the code is

Without another folder, a path is below `src/Paneport.Core/`.

| Part | Where |
|---|---|
| The server: listening, connections, checks and answers | `Receiving/ReceiveServer.cs`, `ReceiveServer.Requests.cs`, `HttpConnection.cs`, `HttpHead.cs`, `ReceiveAnswer.cs`, `ReceiveSession.cs`, `LocalNetwork.cs` |
| What the server asks of a transfer, and the phone's address | `Receiving/ITransfer.cs`, `LocalAddress.cs`, `ILocalAddressSource.cs`, `PhoneAddressSource.cs` |
| The transfer on the disk | `Receiving/Transfer*.cs`, `PartWriter.cs` |
| The browser's page and its texts | `Receiving/Page/`, `Receiving/ReceivePage.cs`, `Texts/ReceivePageTexts.cs` |
| What a head creates | `Receiving/FileReceiver.cs`, `FileReceiverOptions.cs` |
| The app's pages and their texts | `ViewModels/ReceiveViewModel.cs`, `ReceiveStep.cs`, `UnzipViewModel.cs`, `UnzipStep.cs`, `ImportViewModel.cs`, `Texts/ReceiveTexts.cs`, `Texts/UnzipTexts.cs` |
| The iPhone's pages | In `src/Paneport.iOS/Pages/`: `ReceiveController.cs` with `AddressCard.cs`, `UnzipController.cs`, `AmountCard.cs`, and what both pages share: `StepPageController.cs`, `StepView.cs`, `PageOverTheList.cs` |
| What the head makes, and the watch of the Wi-Fi | `src/Paneport.iOS/CompositionRoot.cs`, `WifiWatch.cs` |

No dependency was added.

## 10. What the tests check

The tests are in `tests/Paneport.Core.Tests/Receiving/`, and those of the sheet and of the page of a zip in `Shelf/` beside it. They use `IPAddress.Loopback`, a temporary folder and invented names.

| Class | Checks |
|---|---|
| `HttpHeadTests` | Each kind of head that is taken, and each that is refused |
| `ReceiveServerTests`, `ReceiveLimitsTests` | The routes, the order of the checks, the code and the session, the headers, each refusal of the transfer, the limits with a clock of the test's own, which connection makes room for another, and closing and opening, against a fake transfer |
| `TransferListTests` | The rules of a list |
| `TransferTests`, `TransferRecoveryTests` | The positions, the questions, the room and the end; a cut at every byte of a small transfer, and an end of the app at every change of the disk |
| `ReceivePageTests` | The page loads nothing from another server, has no code outside its script and no word of its own, and every text is there in both languages |
| `ReceivingTests` | The real server over the real transfer, with a sender that plays the page: a whole folder, cuts, a new start of the app, a second computer, a lost answer, two parts at once, both answers to the question, a zip, and that the log holds no name, address, code or secret |
| `ReceiveViewModelTests` | Each row of the table of section 8, another address, the background and back, a session in the middle of a part, the screen hold, both questions, leaving the page and the time left |
| `PhoneAddressSourceTests` | Which address is chosen with a VPN, mobile data, a hotspot and no router, that no look runs on the thread that asks, and that a failure is logged once and without an address |
| `UnzipViewModelTests` | The page of a zip over the real file manager: the order of unpacking and deleting, too little room, a cancel, a damaged zip and a zip that stays |
| `AddingTests` | The sheet: what arrives as a folder and as a zip, what arrived as the page was closed, and that the sheet stays while a zip is unpacked |

**In the iOS simulator** the page `receive-walk` works the iPhone's pages, and a sender of our own plays the browser over the Mac's loopback address: a wrong code and the right one, half a folder, the way back with both answers, the rest with a new code, the background and back, and a zip up to the program that was in it. The pictures show each kind of step ([native-pages.md](native-pages.md) section 8).

**The page's own script has no automated test.** No check of C-0011 runs a browser, and a runner for JavaScript would be a new tool. So the script stays small, the phone checks everything again, and browsers are tried by hand.

## 11. Limits

- **No encryption** (section 7). The app must stay in front. One transfer, one browser and one address at a time, IPv4 only.
- **The last 256 MiB** after a phone that went down have the gap of section 6.3.
- **Small files are not flushed to storage** one by one. A phone that loses power shortly after the end can have files in `Documents/Import/` that are not whole (believed).
- **No check sum** beyond that of the network. A file that changed while its size and time stayed the same is not noticed.
- **Names** follow Windows. A top name has at most 240 bytes, a path with its place on the phone at most 950, and a transfer at most 200,000 files.
- **Empty folders** come with a dropped folder and with a zip, not with a folder chosen by the button, whose files are all that the browser names. The times of files are not kept, as with every copy in the app.
- **A zip** needs room for itself and for its contents at the same time, so the browser's page recommends the folder.

## 12. Assumed, and not checked on an iPhone

| Assumed | What shows it |
|---|---|
| iOS asks for no permission to listen, on 26 and on 27 | The first run on a phone |
| `NWPathMonitor` and .NET name the same interface for the Wi-Fi, with and without a VPN, and a hotspot gives an address that can be shown | The address on the page: with the VPN of JIT on and off, and with the phone's hotspot and no Wi-Fi |
| Browsers send an empty `Paneport-Session` header and a same-origin `Origin` over plain http to another address, and read an answer that comes after their whole body | A browser against the phone |
| A cancelled accept, receive or send ends on iOS under Mono, and the same port can be listened on again at once | Leaving the app while a part arrives, and coming back |
| A writing socket whose peer is gone ends with an error, not with the app | The same |
| iOS takes paths of 1,024 bytes | A folder with a path near the limit, and its import |
| The rename from `Library/` into `Documents/` is one step | A large folder on a phone; the file manager rests on it too |
| Whether, on an iPhone from mainland China, the switch for an app's use of WLAN and mobile data keeps a computer out | Not known |
| The real speed, for one large file and for many small ones, and how warm the phone gets | A large game on a phone |
| Safari and Firefox on the computer do what Chrome and Edge do | A try of each; Safari needs a Mac |

For the design, a reader of this kind was measured on the workstation with both ends on one machine, not the built code: about 2,000 files of 4 KiB a second and several hundred megabytes a second for one large file, with parts of 8 MiB one at a time (measured). On a real network the Wi-Fi is the limit (believed).

## 13. Sources

Read on 2027-01-01 for the design, in summaries of the pages and not word by word:

- Apple: [TN3179](https://developer.apple.com/documentation/technotes/tn3179-understanding-local-network-privacy), [TN2277](https://developer.apple.com/library/archive/technotes/tn2277/_index.html), forum threads [806694](https://developer.apple.com/forums/thread/806694), [831359](https://developer.apple.com/forums/thread/831359), [802375](https://developer.apple.com/forums/thread/802375) and [734338](https://developer.apple.com/forums/thread/734338), and [Apple Devices on Windows](https://support.apple.com/guide/devices-windows/mchl4bd77d3a/).
- .NET 10: the [project file of HttpListener](https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Net.HttpListener/src/System.Net.HttpListener.csproj) and its [limits in managed code](https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Net.HttpListener/src/System/Net/Managed/HttpListenerTimeoutManager.Managed.cs).
- Browsers: MDN on [features that need https](https://developer.mozilla.org/en-US/docs/Web/Security/Secure_Contexts/features_restricted_to_secure_contexts), [webkitdirectory](https://developer.mozilla.org/en-US/docs/Web/API/HTMLInputElement/webkitdirectory) and [readEntries](https://developer.mozilla.org/en-US/docs/Web/API/FileSystemDirectoryReader/readEntries); the [File API](https://w3c.github.io/FileAPI/); [Fetch](https://fetch.spec.whatwg.org/).
- No code and no interface of another product's transfer feature was looked at.
