# Case-Insensitive File Lookup Cache

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-19T05:48Z |

Back to the [design index](README.md).

**Status: a proposal.** The cache changes the Wine fork, and a change of a fork is recelilious's decision, item by item ([forks.md](forks.md) section 4.2; the [L6 brief](stages/L6-2d-game.md), session log of 2026-12-17). Nothing in sections 3 to 5 is built or approved. What is built is the part that needs no fork, which recelilious asked to have first on 2026-12-17: the check program, the benchmark and the harness case that show today's behavior and that the cache must keep (sections 2 and 6). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. The problem

A Windows program asks for `Textures\Wall.png` and the game's files are stored as `textures/wall.PNG`: Windows looks names up without regard to letter case, and many games depend on that. iOS keeps the app's files on a case-sensitive APFS volume, so the host cannot do the matching, and Wine's Unix side finds the name by reading the whole folder and comparing each entry with the name ([precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ5, as the L6 brief cites it). A folder of thousands of files turns each such lookup into thousands of comparisons, in the loading code of a game that looks up files by the hundred.

The stage's check (S6.6.1 of the [L6 brief](stages/L6-2d-game.md)) is on a case-sensitive volume: lookups with and without the cache give the same result for names that exist, are missing, were created, renamed or deleted, and 10,000 lookups of names whose case differs from the files', in a folder of 10,000 files, run at least 10 times faster with a warm cache than without it.

## 2. What Wine does today

Read from `dlls/ntdll/unix/file.c` of the Wine fork at `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, the commit that `external/Paneport-wine` pins on `main` at the time of writing, with `gh api`, in memory. No fork file was saved, and nothing below quotes its code.

- **The entry.** `nt_to_unix_file_name_no_root` and its siblings call `lookup_unix_name` (from lines 3512, 3566 and 3886) to turn an NT path into a Unix path for every call that opens, creates or asks about a file: `NtCreateFile`, `NtOpenFile`, `NtQueryAttributesFile`, `NtQueryFullAttributesFile` and the rest. `GetFileAttributesW` and `CreateFileW` arrive there. `FindFirstFileW` does so only for the path of its folder: its file mask goes to `NtQueryDirectoryFile` and then `read_directory_data`, which for a mask with no wildcard first tries `getattrlist` and `stat` with the exact spelling, and on a miss falls back to `read_directory_data_readdir`, a scan of the whole folder that matches each entry against the mask without regard to case. A no-wildcard `FindFirstFileW` by another case is therefore a scan that `find_file_in_dir` and the proposed cache never see. This proposal leaves that scan as it is; covering it would be a second change in `read_directory_data_readdir`, and it is for recelilious to say whether it is wanted (section 7).
- **`lookup_unix_name` (line 3265).** It first tries the whole path, written as the host's bytes, with one `fstatat`; on success it returns. A path in the exact case of the files costs that one call. On a miss it walks the path component by component and calls `find_file_in_dir` for each, so a component that already has the right case costs one `fstatat` and only a component that does not match scans.
- **`find_file_in_dir` (line 2689).** For one component it tries the exact name again with `fstatat`. A lookup by a Unix name (`\??\unix\...`) stops there. Then, unless the name is one that could be an 8.3 short name, it asks `get_dir_case_sensitivity` (line 1050) whether the volume of the folder tells names apart by case. On a volume that does not, the miss is final, because the host's own matching already looked at every case in the first `fstatat`; this is the case on the default Mac volume, and it is why a Mac never scans. On a volume that does, which is every volume of the iPhone, the function opens the folder, reads its entries one after the other, converts each name to wide characters and compares it with the wanted name by `wcsnicmp`, and returns the first entry that matches. The 8.3 branch compares every entry again with its generated short name. The scan has no index and no early end but the first match, so a name that is missing reads the whole folder, and one that exists reads half of it on average.
- **A miss is scanned twice.** When `find_file_in_dir` does not find a component, `lookup_unix_name` asks again for the same name with a question mark added, which is how it finds a file that stands for a reparse point, and that is a second full scan. A missing file, and a file that a program is about to create, therefore cost two scans of the folder.
- **What is cached.** For lookups of a name, only the answer to "is this volume case-sensitive", in a table of 64 volumes keyed by device and file system ID under `fs_cache_mutex` (lines 820 to 1000). The table's rows are `Shared` in the [inventory of the Unix state](pseudo-processes.md) (appendix A.2). No name or lookup is kept between two calls. The one other cache is `dir_data_cache`, with the per-handle directory cache that `get_cached_dir_data` serves: it is keyed by an open directory handle, holds a listing for a program that enumerates one folder through that handle, and does not help a lookup by name, which opens no handle.

So the cost of a lookup by another case grows with the folder: one scan for a name that exists, two for one that does not. The benchmark of section 6 gives the first figures for it, and they have not been taken yet: the numbers above are a reading of the code, not a measurement.

## 3. The proposed cache

The proposal is one new source file of the fork's ntdll Unix side, `dlls/ntdll/unix/lookup_cache.c`, and a few lines at four places of `file.c`: 250 to 500 lines by the estimate of the L6 brief, on a branch `paneport/S6.6.1` of the Wine fork.

### 3.1 Where it sits

Inside `find_file_in_dir`, after the exact `fstatat` and after the volume test, in place of the open and the read of the folder. Everything before that stays as it is, so exact names, Unix names, case-insensitive volumes and the first component that matches keep their cost and their result. The cache answers three questions for a folder and a name that did not match exactly: it holds the real name of the entry whose name folds to the same string (a hit), it knows that no such entry exists (a negative answer, which also ends the second scan for the question-mark name), or it cannot say (the folder is not cached, is racy, or is too large), and the function reads the folder as today.

Names that could be 8.3 short names (`~` in the fifth place of an 8-character name) bypass the cache and scan as today. They are a rare lookup, and the short-name hash needs every entry.

### 3.2 What it keys on

- **The folder: its device and inode number**, not its path. A path would have to be resolved each time, differs between the spellings of one folder (a drive letter, a symbolic link, another case), and goes stale at the rename of any parent. The function already has the path of the folder in hand; one `fstatat` of it gives device, inode, and the stamp below, and costs one system call per lookup that reaches the cache.
- **The name: its folded form.** The key is the wide-character name folded with the function that `wcsnicmp` compares with, so that the cache and the scan agree on which names are the same. The value is the entry's name as the host spells it, in the bytes that `readdir` gave.
- **The version of the folder: its modification time and change time in nanoseconds, with the entry count that the listing had.** A folder's modification time changes whenever an entry is added, removed or renamed in it, by anyone.

A listing is built once, by one pass over the folder, when a folder is missed for the second time at one version (section 3.3), and holds every entry. A later lookup of any name in that folder is then one `fstatat` of the folder and one hash lookup. When two entries fold to the same string, which a case-sensitive volume allows, the table keeps the one that `readdir` gave first, which is the one that the scan would return, as long as the folder does not change.

### 3.3 When the answer is trusted

The cache must give the answer that the scan would give now. It has three rules, and none needs a notification from the file system.

1. **The version must match.** Each use compares the folder's current version, from the `fstatat` that it makes anyway, with the version of the listing. A difference drops the listing and the function scans as today. That covers a create, rename or delete that Wine makes, in this process or through the wineserver, which is a thread of the same process and uses the same file system calls, and one that anything else makes: the Files app copying into the import folder, a game's own updater, the harness. No hook in Wine's create, rename and delete paths is needed for correctness. They would only save the next lookup a failed comparison, and the first change leaves them out.
2. **A hit is checked.** The real name that the table gives is looked up once with `fstatat` before it is returned, as the scan's result would have been a name that exists. A failure drops the listing and the function scans. This is what makes a positive answer safe in the window in which two changes fall in one timestamp.
3. **A negative answer is trusted only when the listing is not racy.** File systems give timestamps of some granularity: nanoseconds nominally on APFS, but the clock that stamps them may tick more slowly, and an older volume kept whole seconds. A listing made within 2 s after the folder's last modification could miss an entry that was added in the same tick; it is used for hits (rule 2 checks them) and not for negative answers, which fall through to the scan until the folder has been quiet for 2 s. The constant is the coarsest timestamp of the file systems that a Mac or an iPhone mounts (FAT's 2 s), and it is the one number of the design that a measurement may change.

A listing is also built only when the folder was missed for the second time at the same version. A folder that changes faster than it is read, such as one that a game fills file after file while it looks the names up, would otherwise be listed anew for each lookup, and that costs more than the scan, which stops at the first match. The first miss at a version scans as today and records the version and a count; the second builds the listing. A case for this is the benchmark's create time (section 6): it must not get slower with the cache than the baseline says.

### 3.4 Its memory bound

- At most **64 folders**, as the table of volumes has, and at most **8 MiB** of names and table overhead in all, counted when a listing is stored. The entry costs about 80 bytes (the folded name, the real name, the link of the table), so the benchmark's folder of 10,000 files takes about 800 KiB, and the budget holds some 100,000 entries in all.
- A folder whose listing would take more than half of the budget is not cached, and its lookups scan as today.
- When the budget or the 64 folders are full, the folder that was used least recently goes, with its whole listing.
- The cache keeps no handle, descriptor or reference to a folder, so it cannot keep a deleted folder alive or a volume busy for the unmount of a disk image.
- Whether the budget should shrink under memory pressure is the memory governor's question ([memory.md](memory.md)); the first change does not hook it. 8 MiB is small against a limit of 6 GiB, which the harness's case `memory_report` plants, but it counts against the process's footprint like any other memory.

### 3.5 Threads and pseudo-processes

The cache is one state of the app, `Shared` in the classes of [pseudo-processes.md](pseudo-processes.md) section 3: ntdll's Unix side is one library for every pseudo-process, and every thread of every process of the session calls into it. Keying on device and inode, and not on a path, a drive letter or a process's current folder, makes one listing right for all of them.

- **One mutex** guards the table, as `fs_cache_mutex` guards the table of volumes, taken with the same `mutex_lock` of `file.c`. It is held only to find a listing, copy the real name out into the caller's buffer, or store a listing. It is never held across a system call, a read of the folder or an allocation of a listing.
- **A listing is built outside the lock**, in memory that only the building thread has, and stored under the lock. Two threads that build the listing of one folder at the same time each build one, and the second to store replaces or drops the first; the work is wasted once, and neither listing is wrong.
- **A listing is never changed after it is stored**, only replaced or dropped, and a lookup copies its answer out under the lock. No pointer into a listing leaves the lock, so a thread that drops a listing cannot free what another reads.
- **Signals.** Lookups run on guest threads under the signal dispatcher of [signals.md](signals.md) like the rest of ntdll's file code, and the locking is the same wrapper that the file code uses already.
- **The inventory.** The new globals (the table, the mutex, the counters and the clock stamp of rule 3) become rows of appendix A.2 of `pseudo-processes.md`, `Shared`, `shared, lock`, in the same change, because the `ios` job's check of data symbols (section 3.3 of that document, S8.1.1) fails on a symbol that its list lacks.
- **Disabling it.** The Unix side reads one variable of the session's environment once, `PANEPORT_LOOKUP_CACHE`, and `0` turns the cache off. The harness's cases pass variables to the session already (`environment`), so the case that proves "with and without" (section 5) needs nothing else. It is a test switch: no setting of the app sets it.

### 3.6 What the cache does not change

Lookups by exact name, by Unix name and on case-insensitive volumes; the volume table; the 8.3 short names; listings with a wildcard (`FindFirstFileW` with `*`), which read the folder anyway; and the behavior that a name that exists in two spellings, which a case-sensitive volume allows and no Windows program can make, is found as its first entry. The change is Paneport's own, written from this document and not from another project's cache (C-0001 section 6).

## 4. Risks

- **A stale answer is the failure that costs most**, because a game that is told a file is missing, or gets the old spelling, fails far from the cause. The three rules of section 3.3 are the defense, and section 5's checks are each aimed at one hazard.
- **A folder that is read more than it changes is the gain, and one that changes as it is read is the loss.** The count of misses limits the loss to one extra `fstatat` per lookup. Whether the real games that Paneport runs are of the first kind is a device finding for S6.6.5.
- **The cost of the `fstatat` of the folder** is one system call per lookup that reaches the cache, against thousands of comparisons that it replaces in a big folder. In a folder of 20 files the scan is already cheap, and the cache can make a lookup slower by that call. The first change may skip folders below some entry count, which the benchmark's exact pass (section 6) shows the cost of.
- **The clock.** Rule 3 reads `CLOCK_REALTIME`. A clock that is set back makes a listing look younger than the folder's change, and the listing is then treated as racy, which is safe.
- **No measurement yet.** The 10-times gate is a plan figure. The scan's cost is about the folder's size and the cache's is constant, so a folder of 10,000 files should leave a wide margin, but it is an expectation until the benchmark has run on both sides.

## 5. How the case proves it

The check program `file_lookup.exe` and the cases of section 6 are written so that every statement below holds without the cache and has to keep holding with it.

| Statement | Hazard it catches | Where |
|---|---|---|
| An open, the attributes, the size, the file's identity (volume serial and index) and its content are the same for a name in the exact, lower, upper and swapped case, for files, folders and a file two folders deep, whose folder names are also written in another case | A hit that names another file, or no file | `file_lookup`, group 1 |
| A search of the folder by one name in any case (`FindFirstFileW`) returns the entry as stored | A change that makes the folded name leak into a result. The search is matched in the listing code and not in `find_file_in_dir`, so this group does not exercise the cache; it guards the spelling that a listing gives back | group 2 |
| Names that do not exist, in a folder that does and in one that does not, are missing in every case with the same error | A negative answer that differs from the scan's, or the wrong one of `ERROR_FILE_NOT_FOUND` and `ERROR_PATH_NOT_FOUND` | group 3, after a wait of 2.2 s |
| A name that was looked up and was missing is then created in another case and found in every case, and creating an existing name in another case fails with `ERROR_FILE_EXISTS` | A negative answer that survives a create | group 4, after a wait of 2.2 s |
| A rename through a name of another case takes the old name away in every case and puts the new one in | A positive answer that survives a rename | group 5 |
| A delete through a name of another case takes the name away, and a new file of the same name in a third spelling is the one found, under its own spelling | A positive answer that survives a delete, and a listing that gives back the old spelling | group 6 |

The order inside the groups matters: each looks a name up first, so that the cache has an answer to go stale, and only then changes the folder. Groups 3 and 4 begin with a wait of 2.2 s, longer than the 2 s of rule 3 of section 3.3, so that the folder is quiet and the listing is old enough for a negative answer; without it every miss would fall inside the racy window and be scanned, and group 4 could not catch a negative answer that survives a create. The program prints one line per group and a result, and the case compares them with `tests/runtime/expected/file_lookup.txt`.

- **Without and with the cache.** Today there is no cache and the case passes. The change adds a copy of the case, `file_lookup_uncached`, with `PANEPORT_LOOKUP_CACHE` set to `0` in its `environment` and the same expected output. A pass of both on one expected output is the "same result with and without the cache" of the plan, for the names that exist, are missing, were created, renamed and deleted. Both run in single, pool and multi mode, so the lock and the single process are covered by the modes that exist.
- **The speed.** `file_lookup_bench` runs the benchmark with the cache on, and a copy with the switch at `0`. Each prints its figures, and a step of the `runtime` job, a short script beside `eng/mac/run-harness.sh` or a member of the case that the change adds, reads `warm_us` of both logs and fails when the cached run is not at least 10 times faster. The comparison is between two runs on one runner, so the runner's speed cancels out. That the gate is a comparison of two runs, and not a limit on one, is why the benchmark now only reports (section 6).
- **Changes from outside.** The program changes the folder through Wine, and Wine's own changes are what the stamp rule meets first. A change from outside, a host process that renames and deletes files in the volume between two of the program's lookups, needs the harness to act while the program waits, as `tier.exe --handshake` already waits for the harness. It is a second mode of the same program and a step of the harness's child, and it passes today, so it can be built before the fork, but it is not part of this stage's first part: the harness's part runs only on a Mac, and the handshake adds a protocol to both roles of single mode.
- **The volume.** The cases mount the case-sensitive volume themselves (section 6), and the harness checks before each run that the mounted volume tells `CaseProbe` from `caseprobe`, so a case cannot pass on a volume that folds case, where the scan would never run.

## 6. What is built

- **`tests/win32/programs/file_lookup.c` and `tests/win32/checks/file_lookup_check.c`.** `file_lookup.exe <folder> check` makes a folder of nine files and a folder two levels deep, with names in mixed case (`ReadMe.txt`, `SPRITES.png`, `mixed_Case_Name.Cfg`, `Sound Effect 3.WAV` and others), under the folder that it is given, and runs the six groups of section 5. `file_lookup.exe <folder> bench [files]` makes `files` files (10,000 by default), then three passes of one `GetFileAttributesW` per file, by the lower-case name in one order, by the upper-case name in another order, and by the exact name, and prints

  ```text
  file_lookup: timing files=10000 lookups=10000 create_us=... cold_us=... warm_us=... exact_us=...
  ```

  `create_us` is the time of the makes, each of which looks its name up and misses. `cold_us` is the first pass, `warm_us` the second, by a spelling that the first did not use, so that a cache keyed by the folded name answers it, and `exact_us` is the floor: the cost of a lookup that never scans. The benchmark fails only when a lookup does not find its file. It does not judge the speed, because the gate of the plan compares a run with the cache to one without it, and no cache exists yet to compare against.
- **The harness's volume.** `tests/runtime/harness/volume.c`, and the case member `case_sensitive_volume` (README of `tests/runtime`). For each run the harness makes a sparse disk image of 512 MiB with a case-sensitive APFS volume, `hdiutil create -size 512m -fs "Case-sensitive APFS" -type SPARSE`, in a temporary folder, mounts it with `hdiutil attach -mountpoint` at `C:\paneport-tests\volume` of the run's prefix (a folder of drive C: that the program reaches with no drive to map), checks that `CaseProbe` and `caseprobe` can both be created in it, and after the run detaches it with `-force` and deletes the image. `hdiutil` is part of macOS, so nothing is downloaded or installed, and the runner needs no privilege that it does not have. A failure of any step is an error of the case that names the command and its output. This answers the stage's open item of how the harness makes a case-sensitive volume. It is in every mode, and a unit test (`test_volume`) runs the module against a stand-in for `hdiutil`.
- **The cases.** `file_lookup` runs the check and passes today. `file_lookup_bench` runs the benchmark and compares everything but the figures (a pattern line takes them) with `file_lookup_bench.txt`. It does not fail on speed, because the 10-times check cannot pass before the fork's cache exists, and its figures are the baseline: they are on its `stdout.txt` in the logs that the `runtime` job uploads, one line per mode.
- **Not run on a Mac.** The harness part, `hdiutil` and Wine's behavior on the volume run only in the `runtime` job. Whether Wine on macOS does scan on a mounted case-sensitive image, as section 2 reads from the code, and how long 10,000 uncached lookups take, are the first things that its first run shows.

## 7. What the fork change would be, and what waits for recelilious

1. recelilious approves a depth-1 clone of the Wine fork for S6.6.1 ([forks.md](forks.md) section 4.2: a clone is a download), and approves the change itself.
   Also a decision for recelilious: whether the scan of `read_directory_data_readdir` for a no-wildcard `FindFirstFileW` by another case (section 2) is covered by the same change.
2. The new file and the four changes of `file.c`, on `paneport/S6.6.1`; the rows of the inventory in `pseudo-processes.md`; the case `file_lookup_uncached`; the comparison of the two benchmark runs; a design change in this document where the code shows that something here is wrong.
3. The fork's `paneport/integration` branch and the submodule pointer move as `forks.md` says, and the stage is Done when the `runtime` job shows both cases passing and the comparison at 10 times or more.

Open questions that recelilious may want to answer with the approval:

- Whether the test switch `PANEPORT_LOOKUP_CACHE` may exist in the product's Unix library, or the "without" side of the comparison should come from a second build of the fork. The switch is the smaller change.
- Whether the 8 MiB budget is right for the iPhone's memory limit, or the budget should be a setting of the session.
- Whether a lookup from outside the program (the handshake mode of section 5) is worth its protocol before the first game runs.

## 8. Sources

- The Wine fork at `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, `dlls/ntdll/unix/file.c`, read with `gh api` in memory: `find_file_in_dir`, `lookup_unix_name`, `get_dir_case_sensitivity`, the volume table and its mutex. No outside document was consulted on how other projects cache directory contents.
- [stages/L6-2d-game.md](stages/L6-2d-game.md): the S6.6.1 rows, the fork asks and the session logs of 2026-12-17.
- [pseudo-processes.md](pseudo-processes.md) sections 2 and 3 and appendix A.2: what is one for the app, the classes, the inventory check and the rows of the volume table.
- [runtime-macos-harness.md](runtime-macos-harness.md) sections 4 and 5: the test programs, the harness's cases and their prefix.
- The code of this repository: `tests/win32/checks/file_io_check.c` for the way the programs are written, and `tests/runtime/harness/shader_cache.c` for the temporary folders of cases.
