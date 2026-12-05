---
title: DriveGit Architecture
description: Overall architecture and a per-method explanation of the DriveGit codebase.
---

This document answers two questions: **how the code is organized** and
**what each method does**. The scope is all hand-written code in `src/`
(the three projects `DriveGit`, `DriveGit.Core`, `DriveGit.Drive`) up to commit
`bf664e9`. Methods in `tests/` and generated code in `obj/` are out of
scope. The history of “which commit created which file” lives in
[`Read the Code`](../read-the-code/); this document focuses on the current
architecture and the meaning of each method.

**Learning goal (alongside the goal of shipping a product):** this project is also
a lesson about Git itself — learning **how Git is built internally**
(objects, hashes, refs, `HEAD`, index/staging, history, remotes) by reimplementing
a trimmed-down version you can read end to end, and at the same time learning **how to use Git**
through the matching DriveGit commands (`add`, `commit`, `status`, `log`,
`diff`, `checkout`, `push`, `pull`, `remote`). Section 6 at the end of the file maps each
original Git concept to how DriveGit implements it (including the places where it deliberately
simplifies or differs) and walks through the daily command workflow — reading the code in the
order given there is the learning path itself.

Conventions for reading the method tables:

- **Method** — an abbreviated signature (full parameter types omitted for less important parameters).
  Constructors are listed as methods too, because they decide dependencies.
- **Meaning** — why this method exists in the architecture.
- **In → Out / side effects** — input data, return value, and file writes/reads/deletes
  or network calls if any. This is the most important part when debugging.

## 1. Overview diagram

```mermaid
flowchart TD
  user["User types a command"] --> prog["src/DriveGit/Program.cs<br/>ConsoleAppFramework: root + 11 commands<br/>init · status · add · commit · log · diff<br/>checkout · push · pull · remote · setup"]
  prog --> cmds["Commands/*.cs — thin CLI layer<br/>checks .drivegit, calls services,<br/>prints results with Spectre.Console, returns 0/1<br/>SyncProgressRunner: progress bar in interactive terminals"]
  cmds --> core["DriveGit.Core — engine, NO NuGet packages<br/>ObjectStore · SnapshotService · StagingService<br/>StatusService · RepositoryIndex · HistoryService<br/>RestoreService · DiffService · SyncService<br/>TreeMirrorService · RepositoryConfig · RemoteUrl"]
  cmds --> driveproj["DriveGit.Drive — Google bridge<br/>GoogleAuthService · DriveLister · DrivePathMapper<br/>GoogleDriveRemoteStore · DriveRemoteFolder · SetupGuide"]
  core --> store[(".drivegit/<br/>objects · commits · refs · index.json (staging)<br/>HEAD · config.json")]
  core --> seam["IRemoteStore<br/>ListAsync / UploadAsync / DownloadAsync / DeleteAsync"]
  seam --> local["LocalFolderRemoteStore<br/>used for tests + local folder remote"]
  seam --> gdrive["GoogleDriveRemoteStore<br/>Google.Apis.Drive.v3 + OAuth"]
  gdrive --> gfolder[("One folder on Google Drive<br/>.drivegit/ metadata + HEAD mirror files at the root")]
  tests["tests/DriveGit.Tests<br/>xUnit + CsCheck property tests"] --> core
  tests --> driveproj
```

### The three projects and the dependency direction

| Project | Role | Depends on | Principle |
|---|---|---|---|
| `DriveGit` (CLI) | Receives commands from the terminal, orchestrates, prints results | `DriveGit.Core`, `DriveGit.Drive` | As thin as possible: no engine logic, only maps parameters → service → exit code `0/1` |
| `DriveGit.Core` | Local versioning engine + sync algorithms | **No NuGet packages** (BCL only: SHA-256, IO, JSON) | Dependency-free so the engine is independent of any backend; every “external touch point” is pushed behind an interface |
| `DriveGit.Drive` | Concrete Google Drive backend | `DriveGit.Core`, `Google.Apis.Drive.v3` | Isolates the Google library (heavy, reflection) from Core; only implements `IRemoteStore` |

The dependency direction only runs one way: `Drive` → `Core` → (nothing), and
`CLI` → both. `Core` never knows Google Drive exists — to swap the
backend you only need a new `IRemoteStore` implementation.

### Storage format of `.drivegit/`

```text
<repo>/
├── (the user's working files — working tree)
└── .drivegit/
    ├── objects/ab/cdef…        # file content, named by the SHA-256 of the content itself
    ├── commits/<id>.json       # manifest of one snapshot: parent, branch, timestamp, message, entries[]
    ├── refs/branches/main      # id of the latest commit on the branch (one line of text)
    ├── index.json              # staging area: { branch, head, staged: { path → hash } }
    ├── HEAD                    # current branch name, e.g. "main"
    └── config.json             # machine-local settings (remote URL, folder id…): NEVER synced
```

Four core ideas live in this format:

1. **Content-addressable**: an object's name is the SHA-256 of its content, so identical
   files are stored only once (deduplication falls out of the hash naturally).
2. **Manifest separate from objects**: a “commit” is just a JSON file mapping
   path → hash. Restore/diff/checkout only need to read the manifest + objects.
3. **`index.json` is the real staging area**: `add` writes the selected files here,
   `commit` only captures what is staged, `status` compares the three states
   `HEAD ↔ index ↔ working tree`. This is Git's model, except the index
   is stored as readable JSON.
4. **Machine-local vs synced data**: `config.json` holds the remote URL, folder id,
   and each machine's local remote path, so it is excluded from sync in both directions;
   everything else in `.drivegit/` (including `HEAD`) is synced.

On the remote side (Google Drive folder or local folder) there have been
two layers since commit `b145240`:

```text
<remote>/
├── .drivegit/                 # metadata synced up from the machine
│   ├── objects/ · commits/ · refs/
│   ├── index.json · HEAD
│   └── mirror.json            # mirror tracking ledger: path → hash (written by TreeMirrorService)
└── <project files>…          # mirror of the HEAD tree, keeping the real names so a human browsing Drive can read them
```

`mirror.json` is state of the remote (not of the repo), so it is also excluded
from sync like `config.json`; pull still reads old-style metadata sitting at the
remote root for backward compatibility.

## 2. Processing flow of each command

```text
drivegit init                    → creates .drivegit/ (objects, commits, refs/branches, config.json, HEAD, index.json)
drivegit status                  → StatusService.GetStatus: HEAD→index (staged) and index→working tree (unstaged/untracked)
drivegit add <path… | .>         → StagingService.Stage: hashes files into objects, writes index.json (add . = replaces the whole staged set with the working tree, including deleted files)
drivegit commit -m "…"          → SnapshotService.CommitStaged: manifest from index.staged → commits/, branch ref, index
drivegit log                     → HistoryService.List: HEAD → branch ref → follow Parent, newest first
drivegit diff <from> <to>         → DiffService.Compare: compares manifests by (path, hash) → Added/Removed/Changed/Unchanged
drivegit checkout <id|prefix>     → ResolveId → RestoreService.Restore: deletes extra files, rewrites files from objects, prunes empty directories
drivegit push                    → picks the remote from config (RemoteUrl) → SyncService.PushAsync (with progress)
                                 → TreeMirrorService.MirrorAsync: mirrors the HEAD tree to the remote root
drivegit pull                    → picks the remote like push → SyncService.PullAsync (with progress; metadata only, never touches the working tree)
drivegit remote [add|remove|set-url|-v]
                                 → RepositoryConfig.WithRemote: manages the single remote named origin
drivegit setup [--open|-f <json>] → guides/installs Google credentials into %LOCALAPPDATA%\DriveGit\credentials.json
```

Common to every CLI command (except `setup`): it first checks whether `.drivegit/`
exists — if not, it prints a red error and returns `1`; it calls exactly one service in Core (or
Drive); it catches **selected exceptions** (IO, access permission, invalid state, bad
arguments, and for push/pull also Google API errors) and only then prints the error.
Data entered by the user always goes through `Markup.Escape` before being put into
Spectre.Console markup, to avoid formatting/markup-injection errors.

## 3. Data types (records) used throughout

| Type | Lives in | Meaning of the fields |
|---|---|---|
| `CommitManifest` | `DriveGit.Core` | An immutable snapshot: `Id` (SHA-256 of the manifest itself excluding the `Id` field), `Parent`, `Branch`, `Timestamp`, `Message`, `Entries` (map path → object hash) |
| `RepositoryIndex` | `DriveGit.Core` | Staging area in `index.json`: `Branch`, `Head` (commit at the last stage) and `Staged` (map path → hash). Old files using the `entries` key are read as `Staged` |
| `RepositoryStatus` | `DriveGit.Core` | Result of `status`: `Branch`, `Head`, plus 3 staged groups (`StagedAdded/Deleted/Modified`) and 3 unstaged groups (`UnstagedAdded/Deleted/Modified`); property `IsClean` = all empty |
| `SnapshotDiff` | `DriveGit.Core` | Path-level diff result: `Added`, `Removed`, `Changed`, `UnchangedCount` |
| `SyncResult` | `DriveGit.Core` | Result of a one-way sync: `Uploaded` **or** `Downloaded` carries data, the other direction is empty, plus `Skipped` |
| `SyncProgress` (+ `SyncDirection`) | `DriveGit.Core` | One file just transferred: `Direction` (`Push`/`Pull`), `RelativePath`, `Current`, `Total` (position in the pre-computed transfer plan) |
| `RepositoryConfig` | `DriveGit.Core` | Machine-local config in `config.json`: `Version`, `DefaultBranch`, `RemoteFolderId`, `RemoteFolderName`, `LocalRemotePath` (the three remote fields are omitted when written if `null`) |
| `RemoteUrl` (+ `RemoteKind`) | `DriveGit.Core` | Parsed remote: `Kind` (`Local`/`DriveName`/`DriveId`) + `Value`; property `CanonicalUrl` prints it back as `local:…`, `drive:…`, `drive:id=…` |
| `RemoteEntry` | `DriveGit.Core` | One remote file: `RelativePath` (`/`-separated), `Size`, `Hash` (may be `null`) |
| `DriveListing` | `DriveGit.Drive` | Result of a recursive Drive listing: list of `RemoteEntry` + map path → Drive file id / folder id |
| `SetupStep` | `DriveGit.Drive` | One Google setup step: `Number`, `Title`, `Url` |

## 4. Method-by-method explanation

### 4.1 `src/DriveGit.Core/ObjectStore.cs` — content-addressed object store

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `ObjectStore(objectsDirectory)` | Constructor: remembers the objects directory, normalized to an absolute path once | In: directory → Out: instance; does not create the directory |
| `ComputeHash(content)` (static) | Computes the SHA-256 of the byte array and returns the 64-character lowercase hex — this is the object's “address” | In: `byte[]` → Out: `string` hash; throws if `content` is null |
| `Store(content)` | Stores content in the object store and returns its hash. Storing duplicate content is a no-op thanks to hash-based file names | In: `byte[]` → Out: hash; effect: creates the fan-out directory `objects/ab/` and writes the file if missing |
| `Exists(hash)` | Checks whether the object already exists (to avoid redundant reads/writes) | In: hash → Out: `bool` |
| `Read(hash)` | Reads the full object content by hash | In: hash → Out: `byte[]`; throws IO if the file is missing |
| `PathFor(hash)` | Maps hash → physical path `objects/<first 2 chars>/<remaining 62 chars>` to avoid one directory holding too many files | In: hash → Out: absolute path (goes through `NormalizeHash`, so it validates itself) |
| `NormalizeHash(hash)` (internal static) | Normalizes + validates a hash: trims, lowercases, must be exactly 64 hex characters | In: raw string → Out: clean hash; throws `ArgumentException` if malformed. Every entry into the store goes through here, so a bad hash fails early |

### 4.2 `src/DriveGit.Core/SnapshotService.cs` — creating commits

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `SnapshotService(store)` | Constructor: takes `ObjectStore` via manual dependency injection, null-checks immediately | In: store → Out: instance |
| `Save(repositoryDirectory, message)` | Captures the **entire** working tree: stores every file in the object store and writes the commit immediately (bypassing staging). Still useful for quick snapshots, but the `save` command is no longer registered in the CLI — the main flow is `add` + `commit` | In: repo directory + message → Out: `CommitManifest`; write effects: objects, manifest, ref, index |
| `CommitStaged(repositoryDirectory, message)` | **Core of the `commit` command**: reads `index.json`, throws if nothing is staged, sorts the staged entries and writes the commit from exactly that set (unstaged files are not committed) | In: repo + message → Out: `CommitManifest`; write effects: manifest, ref, index (the index is reset to the committed entries) |
| `WriteCommit(driveGitDir, branch, parent, message, entries)` (private) | Shared part of `Save`/`CommitStaged`: generates the timestamp + default message, computes `Id` = SHA-256 of the canonical JSON (parent, branch, timestamp, message, entries), writes `commits/<id>.json`, the branch ref, and the new `index.json` | In: commit data → Out: `CommitManifest`; writes 3 files |
| `ReadBranch(driveGitDir)` (private static) | Reads `HEAD`; empty → throws “HEAD does not contain a branch name” | In: `.drivegit` directory → Out: branch name |
| `ReadParent(driveGitDir, branch)` (private static) | Reads the branch ref to get the parent commit; missing ref/empty → `null` (first commit) | In: directory + branch → Out: id or `null` |
| `EnumerateWorkingFiles(root)` (internal static) | Enumerates every file in the working tree (recursively), converts separators to `/`, excludes all of `.drivegit/`, sorts ordinal by relative path so the result is deterministic (same content → same `Id`). Shared by `StagingService`, `StatusService`, `RestoreService` | In: root directory → Out: list of `(RelativePath, FullPath)` |

### 4.3 `src/DriveGit.Core/CommitManifest.cs`

A pure data record, **no hand-written methods** (getters, `Equals`,
`ToString` are compiler-generated). Role: the immutable “contract” between
`SnapshotService` (writes), `HistoryService` (reads), `RestoreService` /
`DiffService` (consumes). See the data-types table in section 3.

### 4.4 `src/DriveGit.Core/HistoryService.cs` — reading history

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `List(repositoryDirectory)` | Builds the history: reads `HEAD` for the branch name, reads the branch ref for the first id, then follows `Parent` to the root. A `HashSet` detects cycles (a repeated manifest = corrupt data). No commits yet (empty ref) → empty list | In: repo directory → Out: `IReadOnlyList<CommitManifest>` newest first; read-only |
| `ResolveId(repositoryDirectory, idPrefix)` | Lets the user type a short prefix (≥4 hex chars) instead of the 64-char id: scans `commits/*.json`, filters by prefix | In: prefix → Out: full id; throws if there is no candidate or multiple candidates match (ambiguous) |
| `Load(repositoryDirectory, commitId)` | Public convenience: loads one manifest by full id from the repo | In: repo + id → Out: `CommitManifest` |
| `LoadFromDriveGitDir(driveGitDir, commitId)` (internal static) | Core of `Load` (also shared by `List`): normalizes the id with `ObjectStore.NormalizeHash`, reads `commits/<id>.json`, deserializes case-insensitively; empty/corrupt JSON → throws “corrupt manifest” | In: `.drivegit` directory + id → Out: `CommitManifest`; read-only |
| `ReadRef(driveGitDir, branch)` (private static) | Reads `refs/branches/<branch>`; missing or empty file → `null` (i.e. the branch has no commits) | In: directory + branch name → Out: id or `null` |

### 4.5 `src/DriveGit.Core/RestoreService.cs` — restoring the working tree (`checkout`)

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `RestoreService(store, history)` | Constructor: keeps `ObjectStore` (reads content) and `HistoryService` (loads manifests), null-checks | In: two dependencies → Out: instance |
| `Restore(repositoryDirectory, commitId)` | Brings the working tree back to exactly one snapshot: **validates every path before touching files**, deletes files not in the manifest, overwrites/creates every file from the object store, and finally prunes empty directories. Deliberately does **not** change `HEAD`, refs, or `index.json` — checkout only changes working files | In: repo + id → Out: the restored manifest; effect: **changes/deletes real files on disk** (be careful when calling it) |
| `ValidateEntryPath(relativePath)` (private static) | Guards against path traversal from hand-edited manifests: rejects absolute paths, empty/`.`/`..` segments, and any entry whose first segment is `.drivegit` | In: one entry → Out: void; throws `InvalidOperationException` if unsafe |
| `RemoveEmptyDirectories(root)` (private static) | After deleting extra files, removes leftover empty directories (deepest first by path length), skipping `.drivegit/` | In: root directory → Out: void; effect: deletes empty directories |

### 4.6 `src/DriveGit.Core/DiffService.cs` — comparing two snapshots

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `DiffService(history)` | Constructor: keeps `HistoryService` to load manifests, null-checks | In: history → Out: instance |
| `Compare(repositoryDirectory, fromId, toId)` | **Path-level** diff (no per-line content diff): loads both manifests, computes `Added` (only in `to`), `Removed` (only in `from`), `Changed` (same path, different hash), counts `Unchanged`; every list sorted ordinal | In: repo + two ids → Out: `SnapshotDiff`; read-only |

### 4.7 `src/DriveGit.Core/RepositoryConfig.cs` — machine-local configuration

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `WithRemote(remote)` | Returns a copy with the remote set and **clears the other remote fields** (local path, folder id, folder name are mutually exclusive) according to `remote.Kind`. Core of the `remote add/set-url` command | In: `RemoteUrl` → Out: new `RepositoryConfig`; does not write files |
| `Load(driveGitDir)` (static) | Reads `config.json`. File missing or JSON deserializes to `null` → returns the default config (`version=1`, `defaultBranch=main`, remote fields `null`) instead of throwing | In: `.drivegit` directory → Out: `RepositoryConfig`; read-only |
| `Save(driveGitDir)` | Writes the current config to `config.json` (creates the directory if missing). Remote fields that are `null` are skipped during serialization | In: directory + instance → Out: void; writes a file |

### 4.8 `src/DriveGit.Core/RepositoryIndex.cs` — staging area

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `Load(driveGitDir)` (static) | Reads `index.json` into `RepositoryIndex`. File missing → empty index (`Branch`/`Head` null, `Staged` empty). Reads both the new `staged` key and the old `entries` key (backward compatible), accepting only string values | In: `.drivegit` directory → Out: `RepositoryIndex`; read-only |
| `Save(driveGitDir)` | Writes `{ branch, head, staged }` to `index.json` | In: directory + instance → Out: void; writes a file |
| `GetString(root, propertyName)` (private static) | Safely reads a string property from JSON: missing or wrong type → `null` | In: root `JsonElement` + property name → Out: `string?` |

### 4.9 `src/DriveGit.Core/StagingService.cs` — `add`

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `StagingService(store)` | Constructor: keeps `ObjectStore` to hash content when staging, null-checks | In: store → Out: instance |
| `Stage(repositoryDirectory, paths)` | **Core of the `add` command**: for each input path, hashes the file into the object store and writes it into the staged set taken from the current index. Special case: if the path is the repo directory itself (`add .`), it **clears the staged set and rebuilds it from the whole working tree** — so deleted files get staged too (the staged set = a snapshot of the working tree). Finally sorts by path and writes `index.json` | In: repo + path list (empty → `ArgumentException`) → Out: the sorted staged set; write effects: objects + `index.json` |
| `IsRepositoryRootInput(root, input)` (private static) | Is the input path the repo directory itself (compares absolute paths with trimmed separators, case-insensitive on Windows) | In: root + input → Out: `bool` |
| `EnumerateInputFiles(root, input)` (private static) | Normalizes the input to an absolute path; rejects paths outside the repo and paths inside `.drivegit`; file → one entry; directory → every child file (via `EnumerateWorkingFiles`); missing → `FileNotFoundException` | In: root + input → Out: list of `(RelativePath, FullPath)` |
| `ReadBranch(driveGitDir)` (private static) | Reads `HEAD`, empty → throws | In: `.drivegit` directory → Out: branch name |

### 4.10 `src/DriveGit.Core/StatusService.cs` — `status`

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `GetStatus(repositoryDirectory)` | **Core of the `status` command**: reads the branch, the HEAD ref, and the index; `committed` = entries of the HEAD manifest; `working` = hash of every file in the working tree; staged = compare `committed → index.Staged`, unstaged = compare `index.Staged → working` | In: repo → Out: `RepositoryStatus`; only reads files/objects, **writes nothing** (hashing is in memory) |
| `Compare(from, to)` (private static) | Compares two path→hash maps: `Added` (in `to`), `Removed` (in `from`), `Changed` (same path, different hash), all sorted ordinal | In: two maps → Out: three lists |
| `ReadBranch(driveGitDir)` (private static) | Reads `HEAD` | In: directory → Out: branch |
| `ReadRef(driveGitDir, branch)` (private static) | Reads the branch ref; missing/empty → `null` | In: directory + branch → Out: id or `null` |

### 4.11 `src/DriveGit.Core/RemoteUrl.cs` — remote as a URL

| Method / member | Meaning | In → Out / side effects |
|---|---|---|
| `RemoteKind` (enum) | Three remote kinds: `Local` (directory), `DriveName` (Drive folder name), `DriveId` (Drive folder id) | — |
| `CanonicalUrl` (property) | Prints the canonical URL: `local:<path>`, `drive:<name>`, `drive:id=<id>` | Out: `string` |
| `Parse(url)` (static) | Parses `local:<path>` (expanded to a full path), `drive:<name>`, `drive:id=<id>`; accepts `gdrive:` as an alias of `drive:`; throws `ArgumentException` if empty or an unknown scheme | In: the string the user typed → Out: `RemoteUrl` |
| `FromConfig(config)` (static) | Derives a `RemoteUrl` from the config in priority order `LocalRemotePath` → `RemoteFolderId` → `RemoteFolderName`; nothing set → `null` | In: `RepositoryConfig` → Out: `RemoteUrl?` |

### 4.12 `src/DriveGit.Core/SyncService.cs` — syncing metadata through `IRemoteStore`

Algorithm in general: immutable files (`objects/`, `commits/`) are never overwritten —
if the other side already has them, skip. Mutable files (`index.json`, `refs/`, the rest)
are transferred only when the content differs. Write order is always objects → commits → index →
refs → the rest, so the receiving side never sees a ref pointing at an object it does not have yet.
Metadata on the remote lives under the `.drivegit/` prefix; `config.json` (machine-local) and
`mirror.json` (the remote's mirror state) are excluded in both directions. Each direction
computes a **transfer plan** first and only then executes it, so `SyncProgress` can report
`Current/Total` exactly.

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `SyncService(remote)` | Constructor: keeps the `IRemoteStore` backend chosen at the CLI layer, null-checks | In: remote → Out: instance |
| `PushAsync(repositoryDirectory, progress, ct)` | Pushes `.drivegit/` to the remote: lists the remote into a dictionary (keys prefixed with `.drivegit/`), walks local files by `WritePriority`; immutable and already present → skip, mutable and identical → download to compare then skip, the rest go into the upload list. Then uploads each file and reports `SyncProgress` after each one | In: repo + `IProgress<SyncProgress>?` → Out: `SyncResult` (Uploaded + Skipped); effect: writes to the remote, never touches the working tree |
| `PullAsync(repositoryDirectory, progress, ct)` | Pulls `.drivegit/` down: pre-creates `objects/commits/refs/branches`, selects metadata via `SelectMetadataEntries` (dropping `config.json`/`mirror.json`), sorts by `WritePriority`; for files that already exist locally: immutable → skip, mutable → download and compare bytes before deciding; what needs writing is gathered into a plan and only then written file by file + progress reported | In: repo + `IProgress<SyncProgress>?` → Out: `SyncResult` (Downloaded + Skipped); effect: writes files inside `.drivegit/`, **never** touches the working tree — run `checkout` separately |
| `SelectMetadataEntries(remoteEntries)` (private static) | Selects remote metadata: prefers entries under `.drivegit/` (stripping the prefix when mapping back to repo paths); if there are none, falls back to reading the old layout at the remote root | In: list of `RemoteEntry` → Out: list of `(RemotePath, RelativePath)` |
| `IsLegacyMetadataPath(relativePath)` (private static) | Recognizes the old layout: `HEAD`, `index.json`, or the prefixes `objects/`, `commits/`, `refs/` | In: path → Out: `bool` |
| `EnumerateDriveGitFiles(driveGitDir)` (private static) | Recursively scans one push direction: converts paths to `/`, drops `config.json` and `mirror.json`, sorts by `WritePriority` then by path; a missing directory → empty list | In: `.drivegit` directory → Out: list of `(RelativePath, FullPath)` |
| `IsImmutable(relativePath)` (private static) | Classifies as immutable: prefix `objects/` or `commits/` | In: path → Out: `bool` |
| `WritePriority(relativePath)` (private static) | Safe write order number: objects=0, commits=1, index.json=2, refs=3, other=4 — guarantees refs (the “latest” pointer) always travel after the data they point at | In: path → Out: `int` 0–4 |

### 4.13 `src/DriveGit.Core/Remote/IRemoteStore.cs` — the backend contract

A pure interface (4 declarations, no method bodies): `ListAsync` lists every file
on the remote as `RemoteEntry`; `UploadAsync` overwrites one file by `/`-separated relative
path; `DownloadAsync` reads one file, returning `null` if it does not exist
(instead of throwing — sync relies on this convention to distinguish “missing” from “error”);
`DeleteAsync` deletes one file (used by mirror to clean up files that disappeared from HEAD).
This is the only place where `SyncService`/`TreeMirrorService` know about the backend.

| Method | Meaning | In → Out |
|---|---|---|
| `ListAsync(ct)` | Lists every remote file | Out: `IReadOnlyList<RemoteEntry>` |
| `UploadAsync(relativePath, content, ct)` | Writes (overwrites) one file | In: relative path + bytes → Out: `Task` |
| `DownloadAsync(relativePath, ct)` | Reads one file | Out: `byte[]?` (`null` if it does not exist) |
| `DeleteAsync(relativePath, ct)` | Deletes one file | In: relative path → Out: `Task`; no-op if it does not exist |

### 4.14 `src/DriveGit.Core/Remote/LocalFolderRemoteStore.cs` — local folder backend

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `LocalFolderRemoteStore(rootDirectory)` | Constructor: normalizes the root directory of the “fake remote” to an absolute path | In: directory → Out: instance |
| `ListAsync(ct)` | Recursively scans the root directory, reads each file to compute `Size` + SHA-256, sorts ordinal. Missing directory → empty list (treated as an empty remote) | Out: `RemoteEntry[]`; read-only |
| `UploadAsync(relativePath, content, ct)` | Validates the path, creates the containing directory, overwrites the file | Effect: writes a file under the root directory |
| `DownloadAsync(relativePath, ct)` | Validates, reads the file if present, returns `null` otherwise | Out: `byte[]?` |
| `DeleteAsync(relativePath, ct)` | Validates, deletes the file if it exists, then prunes the empty directories just created (stopping at the root directory) | Effect: deletes the file + empty directories under the root |
| `PruneEmptyDirectories(directory)` (private) | Walks up from the deleted directory, removing every empty directory but never going above the remote root | In: starting directory → Out: void; effect: deletes directories |
| `ToLocalPath(relativePath)` (private) | The single safety gate: goes through `RemotePathValidator.Validate`, then joins with the root directory and converts `/` to the OS separator | In: relative path → Out: absolute path inside the remote |
| `ToRelativePath(fullPath)` (private) | The reverse: absolute path → `/`-separated relative path matching the `IRemoteStore` contract | In: absolute path → Out: relative string |

### 4.15 `src/DriveGit.Core/Remote/RemotePathValidator.cs`

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `Validate(relativePath)` (static) | Shared barrier for every backend: rejects null (throws `ArgumentNullException`), the empty/whitespace-only string, absolute paths, and any empty/`.`/`..` segment when split on both `/` and `\`. Blocks path traversal before any backend touches the file system/Drive | In: path → Out: void; throws `ArgumentException` if invalid |

### 4.16 `src/DriveGit/Program.cs` — CLI entry point

No hand-written methods: this is **top-level statements**. `ConsoleApp.Create()`
builds the command engine, `app.Add(...)` registers the root (a one-line lambda printing a greeting with
Spectre.Console) and 11 commands, and finally `app.RunAsync(args)` runs it:

| Command | Points to |
|---|---|
| `init` | `InitCommands.Init` |
| `status` | `StatusCommands.Status` |
| `add` | `AddCommands.Add` |
| `commit` | `CommitCommands.Commit` |
| `log` | `HistoryCommands.History` |
| `diff` | `DiffCommands.Diff` |
| `checkout` | `RestoreCommands.Restore` |
| `push` | `SyncCommands.Sync` |
| `pull` | `UpdateCommands.Update` |
| `remote` | `RemoteCommands.Remote` |
| `setup` | `SetupCommands.Setup` |

After commit `8da9c65` there are no more friendly aliases (`save`, `history`, `restore`,
`sync`, `update`): command names now match Git vocabulary. `SaveCommands.Save` still
exists in the code but is **no longer registered**. To know what the CLI offers,
just read this file.

### 4.17 `src/DriveGit/Commands/*.cs` — the thin CLI layer

Common pattern: static methods receive parameters already parsed by ConsoleAppFramework
(`CancellationToken` is passed by the framework; synchronous commands ignore it),
return `int` (0 = success, 1 = error) as the process exit code, and print messages
with Spectre.Console. The real logic lives entirely in Core/Drive.

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `InitCommands.Init(path)` | Initializes the repo: errors if `.drivegit/` already exists; otherwise creates `objects/`, `commits/`, `refs/branches/`, writes the default `config.json` (via `RepositoryConfig.Save`), `HEAD` = `main`, `index.json` = `{}`, and an empty `main` ref file | In: target directory (default `.`) → Out: `0/1`; effect: creates the `.drivegit/` directory tree |
| `StatusCommands.Status(path)` | Checks the repo, calls `StatusService.GetStatus`; prints branch + short HEAD; clean → “working tree clean”; otherwise prints the three groups “Changes to be committed” (added/modified/deleted), “Changes not staged for commit” (modified/deleted), “Untracked files” | In: repo → Out: `0/1`; read-only + printing |
| `StatusCommands.PrintRows(title, groups)` (private static) | Prints a group title and each `label: path` line with colors, skipping empty groups | In: title + tuples (color, label, paths) → Out: void |
| `AddCommands.Add(path, paths)` | No path given → prints usage and returns `1`; checks the repo; creates an `ObjectStore` pointing at `.drivegit/objects`, calls `StagingService.Stage`, prints the number of staged entries | In: repo + path list → Out: `0/1` |
| `CommitCommands.Commit(message, path)` | Checks the repo, calls `SnapshotService.CommitStaged`, prints short id + branch + file count | In: repo + message (`-m`, auto-generated if empty) → Out: `0/1` |
| `HistoryCommands.History(path)` | Checks the repo, calls `HistoryService.List`; no commits yet → yellow hint to `add`/`commit` and returns `0`; otherwise builds a Spectre table (Commit/Date/Message/Parent, 8-char short id) | In: repo → Out: `0/1`; read-only + table printing |
| `DiffCommands.Diff(fromId, toId, path)` | Resolves both ids, calls `DiffService.Compare`; no differences → green message; otherwise an Added/Removed/Changed table (green/red/yellow) plus a summary line including the unchanged count | In: two ids + repo → Out: `0/1`; read-only + printing |
| `RestoreCommands.Restore(commitId, path)` | Checks the repo, `ResolveId` of a prefix ≥4 chars → full id, creates the store + `RestoreService` and restores; prints the result (the CLI command is named `checkout`) | In: id/prefix + repo → Out: `0/1`; effect: changes the working tree (see the warning under `Restore`) |
| `SaveCommands.Save(path, message)` | Old code of the `save` command (snapshot of the whole working tree); still compiles but is **not registered** in `Program.cs` since `8da9c65` | In: repo + message → Out: `0/1`; effect: writes a snapshot |
| `SyncCommands.Sync(path)` | **Core of `push`**: reads the config; if `LocalRemotePath` is set → `LocalFolderRemoteStore`; otherwise creates a `DriveService`, takes `RemoteFolderId` from the config or creates a Drive folder from `RemoteFolderName` (if set) or the repo folder name, stores the id in the config, wraps `GoogleDriveRemoteStore`; runs `SyncProgressRunner.RunAsync("push", …)` around `SyncService.PushAsync`, then `TreeMirrorService.MirrorAsync` to mirror the HEAD tree and prints a summary | In: repo → Out: `0/1`; effect: uploads to the remote + mirrors project files, may create a Drive folder + write config |
| `UpdateCommands.Update(path)` | Symmetric to push (the CLI command is named `pull`): picks the backend identically, runs `SyncProgressRunner.RunAsync("pull", …)` around `SyncService.PullAsync`. Only pulls metadata into `.drivegit/`, does not restore working files itself | In: repo → Out: `0/1`; effect: downloads `.drivegit/` |
| `ConsoleProgress.Report(value)` | Display when the terminal is not interactive: prints one `push|pull <path> (current/total)` line per file | In: `SyncProgress` → Out: void; writes stdout |
| `SyncProgressRunner.RunAsync(label, operation)` | Chooses the display: not interactive → runs the operation with `ConsoleProgress`; interactive → builds a Spectre `Progress` with one task (auto-clear), runs the operation with `SpectreProgress`, sets the task to max when done | In: label + a function taking `IProgress<SyncProgress>` → Out: the operation's result `T` |
| `SpectreProgress(task)` (ctor) | Keeps Spectre's `ProgressTask` to update the progress bar | In: task → Out: instance |
| `SpectreProgress.Report(value)` | Updates the progress bar: `MaxValue = Total`, `Value = Current`, description = `push|pull` + `Markup.Escape`d path | In: `SyncProgress` → Out: void |
| `RemoteCommands.Remote(path, verbose, subcommand, args)` | Manages the single remote `origin`: no subcommand → list (`-v` prints the URL for both push/pull); `add <name> <url>`; `remove <name>`; `set-url <name> <url>`; unknown subcommand → error. Every operation reads/writes `config.json` through `RepositoryConfig` | In: repo + subcommand + args → Out: `0/1`; effect: writes config on add/remove/set-url |
| `RemoteCommands.ListRemote(config, verbose)` (private static) | No remote yet → suggests `remote add` and returns `1`; otherwise prints `origin` (or the canonical URL on two push/pull lines with `-v`) | In: config + verbose flag → Out: `0/1` |
| `RemoteCommands.AddRemote(config, driveGitDir, args)` (private static) | Requires exactly 2 args, the name must be `origin`, the remote must not exist yet, the URL must parse → `WithRemote(...).Save` | In: config + directory + args → Out: `0/1`; writes config |
| `RemoteCommands.RemoveRemote(config, driveGitDir, args)` (private static) | Requires exactly 1 arg named `origin`, the remote must exist → clears all three remote fields then saves | In: config + directory + args → Out: `0/1`; writes config |
| `RemoteCommands.SetRemoteUrl(config, driveGitDir, args)` (private static) | Requires exactly 2 args, name `origin`, the remote must already exist, the URL must parse → `WithRemote(...).Save` | In: config + directory + args → Out: `0/1`; writes config |
| `RemoteCommands.IsOrigin(name)` (private static) | Only accepts the name `origin` (a single remote for now); other names → prints an error and returns `false` | In: name → Out: `bool` |
| `RemoteCommands.TryParseRemoteUrl(value, out remote)` (private static) | Wraps `RemoteUrl.Parse`, catching `ArgumentException` to print an error instead of throwing | In: URL string → Out: `bool` + `RemoteUrl?` |
| `SetupCommands.Setup(credentialsFile, open)` | Guides credential installation in priority order: (1) if `-f` is given, validate + install that file via `GoogleAuthService.InstallCredentialsFile`; (2) the target file already exists → report it is ready; (3) auto-find the newest `client_secret*.json` in Downloads and install it; (4) nothing yet → create the credentials directory, print the 4 steps of `SetupGuide` (or run the browser wizard with `--open`), return `1` because it is not done | In: downloaded file path + browser flag → Out: `0` if credentials are ready, `1` if not |
| `SetupCommands.RunOpenWizard()` (private static) | `--open` mode: for each step in `SetupGuide.Steps`, prints the title + link, tries to open the browser, waits for Enter before the next step; closing stdin (EOF) stops the wizard | Effect: really opens the browser, reads the keyboard |
| `SetupCommands.TryOpenUrl(url)` (private static) | Opens a URL with the OS default: Windows uses `ProcessStartInfo` + `UseShellExecute`, macOS uses `open`, Linux uses `xdg-open`. Env var `DRIVEGIT_NO_BROWSER=1` → dry-run printing only and treated as success (for tests/CI). Failure to open → `false` so the caller prints the link for the user to copy | In: URL → Out: `bool` |
| `SetupCommands.PrintStep(number, text, url)` (private static) | Prints one step line with a clickable `[link=…]` Spectre.Console link | In: step number, title, URL → Out: void |

Note: the “pick backend” part is repeated verbatim in `SyncCommands` and
`UpdateCommands` — that is a deliberate trade-off of the thin CLI layer (each command is
self-contained, one file tells the whole command), not a bug. When the
remote-selection policy changes, fix both places.

### 4.18 `src/DriveGit.Drive/DrivePathMapper.cs` — pure Drive ↔ remote entry mapping

A fully pure static class (no network, no IO), so it can be tested with
property tests. Two companion constants: `FolderMimeType`
(`application/vnd.google-apps.folder`) and `HashAppProperty` (`drivegitHash` —
the key in a Drive file's appProperties where the SHA-256 is stored next to the file).

| Method | Meaning | In → Out |
|---|---|---|
| `IsFolder(mimeType)` | Is a Drive file a folder — matches Google's folder mime type | In: mime type (may be `null`) → Out: `bool` |
| `BuildListQuery(folderId)` | Builds the Drive API query “files inside this folder that are not trashed”: `'<id>' in parents and trashed = false`, with the id escaped | In: folder id → Out: query string |
| `EscapeQueryValue(value)` | Escapes a value put into a Drive query: `\` → `\\` then `'` → `\'` (order matters to avoid double escaping) | In: raw string → Out: escaped string |
| `ToEntry(relativePath, file)` | Turns one Drive file into a `RemoteEntry`: size from `file.Size` (missing → 0), hash from the `drivegitHash` app property when present, otherwise derived from the path with `DeriveHash` | In: path + Drive metadata → Out: `RemoteEntry` |
| `DeriveHash(relativePath)` | Recovers the hash without the app property: object path `objects/ab/<62 hex>` → join into 64 hex; commit file `commits/<64 hex>.json` (69 chars) → strip the `.json` suffix. Any other path → `null`. Useful when a file was uploaded by another tool or the app property got lost | In: relative path → Out: lowercase hash or `null` |
| `IsHex(value)` (private static) | Every character is ASCII hex — the condition `DeriveHash` uses to trust that a segment really is a hash | In: string → Out: `bool` |

### 4.19 `src/DriveGit.Drive/DriveLister.cs` — listing the Drive folder tree

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `ListFolderAsync(service, folderId, ct)` | Lists **one** subfolder: paging loop (`PageSize=1000`, following `nextPageToken` to the end), requesting only the `id, name, mimeType, size, appProperties` fields to save bandwidth | In: service + folder id → Out: the raw `DriveFile` list of exactly one folder |
| `ListRecursiveAsync(service, rootFolderId, ct)` | Convenience shortcut: lists the whole tree recursively and keeps only `Entries` (drops the id map) | Out: the sorted `IReadOnlyList<RemoteEntry>` |
| `ListRecursiveWithIdsAsync(service, rootFolderId, ct)` | Core of the recursive breadth-first listing (BFS with a queue): folders are enqueued for further traversal (cycle-guarded by `visitedFolderIds`), files become `RemoteEntry` + record the path→id map. The tree root is mapped under the empty key `""`. Entries are sorted ordinal before returning | Out: `DriveListing` (entries + `FileIdsByPath` + `FolderIdsByPath`) — the “memory” that saves later upload/download calls from listing again |

### 4.20 `src/DriveGit.Drive/DriveRemoteFolder.cs`

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `EnsureRepositoryFolderAsync(service, folderName, ct)` | Find-or-create the repo's root folder on Drive: queries Drive-wide for a non-trashed folder with the same name, returns the first id if found; otherwise creates a new top-level folder and returns its id. Called by `push`/`pull` when the config has no `RemoteFolderId`; the id is then saved to `config.json`, so this query costs only once | In: folder name → Out: Drive folder id; effect: may create a real folder on Drive |

### 4.21 `src/DriveGit.Drive/GoogleAuthService.cs` — desktop OAuth authentication

The class keeps two configuration paths: `CredentialsPath` (the JSON secrets file downloaded from Google Cloud) and `TokenStoreFolder` (where the refresh token is cached). By default both live in `%LOCALAPPDATA%\DriveGit\`; `CredentialsPath` can also be overridden by the `DRIVEGIT_CREDENTIALS` environment variable. The two static properties `DefaultCredentialsPath` / `DefaultTokenStoreFolder` are just getters computing the default paths.

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `GoogleAuthService(credentialsPath, tokenStoreFolder)` | Constructor: resolves paths by precedence — parameter > `DRIVEGIT_CREDENTIALS` env var > default in LocalApplicationData; the token store likewise (parameter > default only) | In: two optional paths → Out: instance |
| `InstallCredentialsFile(sourcePath)` | Validates then installs a downloaded secrets file at `CredentialsPath`: missing file → `FileNotFoundException`; source equals destination → no-op; parses the JSON, which must be an object with an `installed` or `web` key (Google client-secrets shape, otherwise `InvalidOperationException` with a hint); finally creates the destination directory and copies over | In: source file → Out: void; effect: writes `credentials.json` in the user folder (outside the repo) |
| `TryInstallLatestDownloadedCredentials(downloadsFolder)` | Automates the most-forgotten step: finds `client_secret*.json` files in Downloads (or the given folder), tries installing them newest-modified first, skipping any that are broken or unreadable and trying the next | In: optional folder → Out: the installed file path, or `null` if no valid file |
| `CreateServiceAsync(ct)` | Creates an authenticated `DriveService`: missing credentials → throws with a hint to run `drivegit setup`; creates the token store folder, reads the secrets, calls `GoogleWebAuthorizationBroker.AuthorizeAsync` with the **minimal `DriveFile` scope** (only files the app creates) and a `FileDataStore` to cache the token (the first time it opens a browser to sign in, later runs reuse the refresh token). This is the only method that can open a browser | In: `CancellationToken` → Out: a `DriveService` ready to call the API |

### 4.22 `src/DriveGit.Drive/GoogleDriveRemoteStore.cs` — the `IRemoteStore` implementation on Drive

The remote here is **one** Drive folder tree (root given by `rootFolderId`)
mirroring the `.drivegit/` structure exactly: subfolder ↔ Drive folder, file ↔ Drive
file `application/octet-stream` with the `drivegitHash` app property. The class keeps two
in-memory caches — `folderIdsByPath` (seeded with `""` → root) and
`fileIdsByPath` (lazily loaded on first listing) — so upload/download don't have to
re-list the whole tree every time.

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `GoogleDriveRemoteStore(service, rootFolderId)` | Constructor: null-checks, stores the root folder and seeds the folder cache with the empty key | In: DriveService + folder id → Out: instance |
| `ListAsync(ct)` | Recursively lists the whole tree under the root with `DriveLister.ListRecursiveWithIdsAsync`, loads/merges the cache, returns entries (hash preferred from the app property, else derived from the path) | Out: sorted `RemoteEntry[]`; effect: fills the id cache |
| `UploadAsync(relativePath, content, ct)` | Validates the path, ensures the chain of parent folders exists on Drive, looks for an existing file with the same name in the parent folder: found → `Files.Update`, not found → `Files.Create` (with parent). Metadata carries `drivegitHash` = SHA-256 of the content. Uploads through the client's resumable media upload, checks `Completed` before considering it done (throws with the upload exception otherwise), and finally updates the file id cache | Effect: creates/updates a file on Drive; throws `InvalidOperationException` when the upload did not complete |
| `DownloadAsync(relativePath, ct)` | Validates, takes the file id from cache (listing the whole tree once if missing), no id → `null`; otherwise `Files.Get(...).DownloadAsync` into a `MemoryStream` and returns the bytes | Out: `byte[]?` |
| `DeleteAsync(relativePath, ct)` | Validates, takes the file id from cache (missing → no-op), calls `Files.Delete(fileId)` on Drive and removes the id from the cache | Effect: really deletes the file on Drive |
| `EnsureFileIdsAsync(ct)` (private) | Lazy cache load: use the file id map if already present, otherwise list the whole tree and `CacheListing` | Out: path→file id dictionary (the internal cache object) |
| `CacheListing(listing)` (private) | Copies the file id map from one listing and merges the folder id map into the current cache (does not clear the old folder cache) | In: `DriveListing` → Out: void |
| `EnsureFolderChainAsync(parentPath, ct)` (private) | Walks each segment of the parent path: in cache → use it; not there → list the current folder looking for a folder with that name; still not there → create a new folder under the current folder. Returns the id of the deepest parent folder | In: parent path (may be empty → returns the root) → Out: folder id |
| `FindExistingFileAsync(parentId, fileName, ct)` (private) | Finds a file (not a folder) with the given name inside exactly one parent folder — used to decide Update vs Create when uploading | In: parent id + file name → Out: file id or `null` |

### 4.23 `src/DriveGit.Drive/SetupGuide.cs`

No hand-written methods. A static class holding the `Steps` property — the fixed 4-step Google Cloud list (create project → enable Drive API → configure Auth Platform/consent + test user → create an OAuth client of type Desktop app and download the JSON), each step a `SetupStep(Number, Title, Url)`. `SetupCommands` just prints/opens these URLs in order, so to change the guide content you edit exactly one place here (the latest version also mentions the fallback of adding yourself as a Test user if sign-in is blocked).

### 4.24 `src/DriveGit.Core/TreeMirrorService.cs` — mirroring the HEAD tree to the remote

After `SyncService` pushes the metadata, the remote still only holds objects named by hash. This service adds a “human-readable layer”: it uploads the actual HEAD files to the **remote root** under their real names. The `path → hash` state ledger is kept in `.drivegit/mirror.json` **on the remote** (the `MirrorManifestPath` constant), so the next push only uploads changed files and deletes files that disappeared. It is remote state, so `SyncService` excludes `mirror.json` from both sync directions. Mirror only **reads** the local repo; it changes nothing in `.drivegit/` or the working tree.

| Method | Meaning | In → Out / side effects |
|---|---|---|
| `MirrorAsync(repositoryDirectory, remote, ct)` | Reads `HEAD` → branch name, the branch ref → commit id (no commits yet → returns `0`); loads the HEAD manifest with `HistoryService` + `ObjectStore`; reads the old mirror manifest from the remote; uploads every entry that is new or has a changed hash; deletes files that were mirrored before but are no longer in the manifest; finally writes `mirror.json` back | In: repo + `IRemoteStore` → Out: number of uploaded files; effect: writes/deletes files on the remote, never touches the working tree |
| `LoadMirrorManifestAsync(remote, ct)` (private static) | Reads `.drivegit/mirror.json` from the remote and parses the `entries` object (accepting only string values); missing file or wrong JSON shape → empty dictionary | In: remote → Out: `IReadOnlyDictionary<string, string>`; read-only on the remote |

## 5. Four architectural “pinch points” to remember when reading the code

1. **`SnapshotService.WriteCommit` is the only place touching all three data layers**
   (objects → manifest/ref/index). Both `Save` (whole-tree snapshot) and
   `CommitStaged` (from the staging area) go through it. Understanding `WriteCommit` is
   understanding 80% of the engine.
2. **`index.json` is the staging area**. `StagingService` writes it, `StatusService`
   compares the three states `HEAD ↔ index ↔ working tree`, `CommitStaged` only reads it.
   This is Git's index model in a readable JSON form.
3. **`SyncService` + `TreeMirrorService` + `IRemoteStore` are the only place that knows about
   “remote”**. Every difference between local-folder and Google Drive sits behind the interface;
   `RemoteUrl` decides which backend `push`/`pull` pick. Sync handles
   metadata, mirror handles the human-readable copy.
4. **`config.json` is the machine-local boundary, `mirror.json` is the remote boundary**.
   The remote URL (`local:`, `drive:`, `drive:id=`), folder id/name and local path
   all live in `config.json`; `mirror.json` is the mirror state ledger stored on the
   remote. Both are excluded during sync (string comparison in `SyncService`).
   Future new config/state must remember these two points.

## 6. Learning Git through DriveGit: original concept → DriveGit → how to use it

Real Git and DriveGit share the same intellectual “backbone”: data is identified
by the hash of its content, a commit points at the state of a directory tree and
at its parent commit, a branch is just a movable pointer (ref), there is a staging area
between the working tree and commits, and a remote is where objects + refs live. DriveGit
keeps exactly those ideas but deliberately simplifies them so the whole thing can be read
in one sitting — the table below points out what is the same and what **differs**, so you don't learn
the wrong thing when comparing with real Git.

### 6.1 Concept-by-concept comparison

| Concept | Real Git | DriveGit | Lesson / difference |
|---|---|---|---|
| Working tree | The working directory holding files the user edits | The repo directory (everything except `.drivegit/`) | Same. `SnapshotService.EnumerateWorkingFiles` is exactly Git's “look at the working tree” step |
| Object database | `.git/objects`: blob (file content), tree (directory structure), commit, tag; zlib-compressed; identified by SHA-1 of header + content | `.drivegit/objects/<2 chars>/<62 chars>`: only raw content blobs, no compression, no Git header; identified by SHA-256 of the content (`ObjectStore.ComputeHash`/`Store`) | You learn the core idea “content is the address”. Differs: no tree/tag objects, no compression |
| Commit | An object holding: tree hash, parent list, author/committer, timestamp, message — forming a DAG | `commits/<id>.json`: holds `parent`, `branch`, `timestamp`, `message`, `entries` (map path → blob hash); `Id` = SHA-256 of that JSON excluding the `Id` field (`SnapshotService.WriteCommit`) | You learn “commit = snapshot + pointer to parent”. Differs: single parent (no merge yet), no author |
| Blob vs tree | Blob holds one file's content; tree holds the (name, type, hash) list of one directory | One flat `entries`: full path → blob hash. No separate tree object | A deliberate simplification: diff/restore are much easier, at the cost of no independent directory snapshots |
| Ref & branch | `refs/heads/*` are files holding a commit hash; a branch is a movable ref; `HEAD` is a symbolic-ref pointing at the current branch (or detached when pointing at a commit) | `refs/branches/main` holds the latest id; `HEAD` holds the branch name (`main`); every commit updates the ref (`SnapshotService.WriteCommit`, `HistoryService.ReadRef`) | You learn the mantra “a branch is just a file containing a hash”. Real difference: only `main` exists; the mechanism for reading the branch name from `HEAD` is already ready for multiple branches |
| Index / staging area | `.git/index` is binary and holds the **staged** file list (with stat data, conflict stages); `git add` selectively puts files here, then `git commit` writes the commit | `index.json` = `{ branch, head, staged }` where `staged` maps path → hash (`RepositoryIndex`). `add .` replaces the whole staged set with the current working tree (including deleted files); `commit` only captures staged entries | **Same model as Git** (add → commit are separate), different format: JSON instead of binary, no stat data, no conflict stages (no merge yet) |
| `status` | Compares HEAD ↔ index ↔ working tree, showing staged/unstaged/untracked | `StatusService.GetStatus` performs exactly those three comparisons and prints the three groups like Git | Very close to Git in spirit; differs in having no ignore rules yet, so junk files show up as “untracked” |
| History / log | `git log` walks the DAG from `HEAD`, showing message, author, diffstat | `log` walks from the branch ref following `Parent` — linear, newest first (`HistoryService.List`); accepts short ids ≥4 chars like Git short hashes (`ResolveId`) | You learn that history is a chain of `parent` pointers. Differs: no branching graph / merge base yet |
| Checkout / restore | `git checkout`/`git restore` write files from a commit into the working tree; they can lose uncommitted changes | `checkout <id-or-prefix>`: deletes files not in the snapshot, rewrites files from the object store, prunes empty directories; does not change `HEAD`/ref/index (`RestoreService.Restore`) | Equivalent in spirit to `git checkout <commit> -- .` plus pruning extra files. **Dangerous like the real thing**: uncommitted files get deleted |
| Diff | Compares two trees/commits, showing per-line content diffs | `diff <from> <to>` only compares at path level: Added / Removed / Changed (different hash) / Unchanged (`DiffService.Compare`) | You learn the manifest-comparison idea. Differs: no per-line content diff |
| Remote, push, pull | A remote is another Git repo; fetch/pull/push transfer objects + refs over the Git protocol; `clone` makes a fresh copy of the repo | The remote is **one mirror directory** (local or a Google Drive folder) behind `IRemoteStore`: metadata lives under `.drivegit/`, while the HEAD tree is mirrored at the root under real names (`TreeMirrorService`); declared with `remote add origin local:<path>` / `drive:<name>` / `drive:id=<id>` (`RemoteUrl`); `push` = sync metadata (refs written last) + mirror HEAD, `pull` = pull **metadata only**, then `checkout` separately; no `clone` yet — a new machine does `init` → `remote add` → `pull` → `checkout` | You learn why refs must be written last (the receiver never sees a ref pointing at a missing object), and why “machine data” (metadata) is separated from “human data” (mirror). Differs: no Git protocol, no packfile-style network transfer |
| `.gitignore` | Exclusion patterns keeping junk/sensitive files out of the index/status | **No ignore mechanism yet**: `add`/`save` scan every file outside `.drivegit/` — even a `credentials.json` accidentally placed in the repo. That is why credentials must live outside the repo (`%LOCALAPPDATA%\DriveGit\`) | A current limitation to know: never put secrets in the working tree |
| Merge, tag, rebase, stash… | Operations that manipulate the commit graph | Not implemented | Out of scope for now; the `parent` + ref + index foundation is already there for later |

### 6.2 Daily workflow (and which Git command each maps to)

```powershell
# --- current machine ---
drivegit init                      # ≈ git init: creates .drivegit/
drivegit remote add origin drive:my-project   # ≈ git remote add origin <url>
# ... edit code ...
drivegit status                    # ≈ git status
drivegit add .                     # ≈ git add -A (add <file|dir> is selective)
drivegit commit -m "add login"      # ≈ git commit -m "..." (only commits what is staged)
drivegit log                       # ≈ git log --oneline
drivegit diff <old-id> <new-id>     # ≈ git diff <old-id> <new-id> (file level only)
drivegit checkout <id-prefix>      # ≈ reset the working tree to that snapshot (deletes extra files!)
drivegit push                      # ≈ git push: upload .drivegit/ to the remote (refs last) + mirror the HEAD tree

# --- new machine ---
drivegit init                      # (no clone yet)
drivegit remote add origin drive:my-project
drivegit pull                      # ≈ git pull for metadata: downloads .drivegit/
drivegit checkout <id-prefix>      # writes real files into the working tree from objects
```

Three differences you must memorize when learning the workflow:

1. **No ignore and no extra branches** — DriveGit has no `.gitignore`
   and works only on `main`; every file in the working tree gets swept in by `add .`.
2. **`checkout` really deletes** — uncommitted files have no way back after checkout.
   Similar to Git but without `stash`/`reflog` to rescue them.
3. **`pull` never touches working files** — it only downloads metadata into `.drivegit/`;
   to see real files you must also run `checkout`. This is exactly why pull is safer
   than `git pull` (it never merges into the working tree on its own).

### 6.3 A code-reading path to learn Git

Following exactly this order, each Git concept appears as you go:

1. `ObjectStore.ComputeHash` → `Store` — object database and content hashing.
2. `RepositoryIndex` → `StagingService.Stage` — staging area and `git add`.
3. `SnapshotService.CommitStaged` → `WriteCommit` (read together with `ReadParent`) — commit captures only the index, then updates ref + index.
4. `StatusService.GetStatus` → `Compare` — comparing the three states HEAD/index/working tree.
5. `HistoryService.List` → `ResolveId` → `LoadFromDriveGitDir` — history is a chain of `parent`, short ids.
6. `DiffService.Compare` — a diff is really just comparing two manifests.
7. `RestoreService.Restore` (+ `ValidateEntryPath`) — checkout and the path safety barrier.
8. `RemoteUrl.Parse`/`FromConfig` → `RemoteCommands.Remote` → `SyncService.PushAsync`/`PullAsync` + `WritePriority` — a remote is a URL in the config, sync writes objects before refs, progress flows through `IProgress<SyncProgress>`.
9. `TreeMirrorService.MirrorAsync` → `IRemoteStore` → `LocalFolderRemoteStore` → `GoogleDriveRemoteStore` — the remote is an interface, not a protocol; mirror HEAD to the remote so humans can read it.

Quick self-check practice: edit a file then run `drivegit status`; `add`
one file, `status` again to see it change group; `commit` then open
`.drivegit/commits/<id>.json` and `refs/branches/main` to inspect them by eye; `add` and
`commit` the same content again to see deduplication yourself (count files in
`objects/`); try `checkout` back to a 4-character id prefix.

## 7. Related

- History by commit (the idea behind each change): [`Read the Code`](../read-the-code/)
- End-user guide: [`User Guide`](../guide/)
- Original Phase 1 / Phase 2 plans: [2026-12-05-drivegit.md](https://github.com/magnumopus161/DriveGit/blob/main/docs/superpowers/plans/2026-12-05-drivegit.md),
  [2026-12-06-drivegit-phase2.md](https://github.com/magnumopus161/DriveGit/blob/main/docs/superpowers/plans/2026-12-06-drivegit-phase2.md)
