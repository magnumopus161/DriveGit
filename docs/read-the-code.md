# Read the Code: DriveGit

How this codebase was built, commit by commit — the idea behind each commit,
the files it added, and the library it introduced — followed by the
architecture at HEAD. Read Section 1 top to bottom and you will have watched
every file in `src/` being born, in the order it was born.

> Scope: committed history on `main` as of 2026-12-06, last DriveGit commit
> `c6c1211`. Meta-commits about this guide itself (design spec `303c48b`, the
> implementation plan, this guide's own commit) are excluded from the timeline.
> Uncommitted work in progress, if any exists when you read this in a dirty
> working tree, is excluded by definition — check `git status`.

## 1. Commit timeline

Oldest first (reading order). One row per commit on `main`.

| # | Hash | Date | Subject | Idea (why this commit exists) | Files added / changed | Library / API introduced | Tests |
|---|------|------|---------|-------------------------------|-----------------------|--------------------------|-------|
| 1 | `6f4d3c7` | 2026-12-05 | chore: scaffold DriveGit CLI with ConsoleAppFramework | Start with the smallest runnable thing: a CLI skeleton whose only real decision is the framework. No engine, no storage yet. | `.gitignore`, Phase 1 plan doc, `src/DriveGit/DriveGit.csproj`, `src/DriveGit/Program.cs` | **ConsoleAppFramework 5.8.1** — source-generated CLI parsing/dispatch, `--help`/`--version` for free | — |
| 2 | `aac041c` | 2026-12-05 | feat: render root command output with Spectre.Console | Split the two CLI jobs from day one: ConsoleAppFramework *parses and dispatches*, Spectre.Console *renders*. The root command proves the rendering path before any real command exists. | `dotnet-tools.json`, `.slopwatch/baseline.json`, `DriveGit.csproj`, `Program.cs` | **Spectre.Console 0.57.2** — `AnsiConsole` markup/tables/progress for all rich output | — |
| 3 | `c3a3a34` | 2026-12-05 | feat: add local init command | First real command and first contact with storage: create the `.drivegit/` layout (`objects/`, `commits/`, `refs/branches/`, `config.json`, `HEAD`) that every later command assumes. | `src/DriveGit/Commands/InitCommands.cs`, `Program.cs` | — (BCL file IO only) | — |
| 4 | `c2f356e` | 2026-12-05 | feat: add content-addressable object store | Create the engine project and the test project together with the first piece of pure logic worth testing: SHA-256 content-addressed storage. Identical bytes deduplicate to one object — this is the foundation everything else stands on. | `DriveGit.slnx`, `src/DriveGit.Core/DriveGit.Core.csproj`, `src/DriveGit.Core/ObjectStore.cs`, `DriveGit.csproj`, `tests/DriveGit.Tests/DriveGit.Tests.csproj` | — in Core (**BCL SHA-256 only**, deliberately dependency-free); test stack arrives: **xUnit 2.9.3 + CsCheck 5.0.2** | `ObjectStoreTests.cs` |
| 5 | `d0f518a` | 2026-12-05 | feat: add save command | Turn working-tree files into a snapshot: hash each file into the object store, record the file→hash mapping in a commit manifest. "Save" is DriveGit's word for Git's "commit". | `src/DriveGit.Core/CommitManifest.cs`, `src/DriveGit.Core/SnapshotService.cs`, `src/DriveGit/Commands/SaveCommands.cs`, `Program.cs` | — | `SnapshotServiceTests.cs` |
| 6 | `425fe66` | 2026-12-06 | feat: add history and restore services | Build the *read side* of the engine as services first, before any CLI: list past snapshots (history) and write a snapshot's files back to disk (restore). | `src/DriveGit.Core/HistoryService.cs`, `src/DriveGit.Core/RestoreService.cs`, small tweaks in `ObjectStore.cs` / `SnapshotService.cs` | — | `HistoryRestoreTests.cs` |
| 7 | `89eb929` | 2026-12-06 | feat: add history, restore, and diff commands | Expose history/restore in the CLI and add the last read operation: diff between two commits, computed from their manifests (added/removed/changed paths). | `src/DriveGit.Core/DiffService.cs`, `src/DriveGit/Commands/HistoryCommands.cs`, `RestoreCommands.cs`, `DiffCommands.cs`, `Program.cs` | — | `DiffServiceTests.cs`, `HistoryRestoreTests.cs` |
| 8 | `200723f` | 2026-12-06 | docs: add Phase 2 implementation plan | **Docs-only commit — no code.** Phase 1 is a complete local engine; this commit plans Phase 2: syncing `.drivegit/` metadata to Google Drive behind an `IRemoteStore` interface, proven first against a local folder. | `docs/superpowers/plans/2026-12-06-drivegit-phase2.md` | — (Google Drive API is planned here, verified against official docs, not yet code) | — |
| 9 | `59dc490` | 2026-12-06 | feat: add remote store abstraction with local folder implementation | The Phase 2 seam: all sync logic will talk to `IRemoteStore` (List/Upload/Download by relative path). A local-folder implementation proves the contract in tests with zero network and zero credentials. | `src/DriveGit.Core/Remote/IRemoteStore.cs`, `src/DriveGit.Core/Remote/LocalFolderRemoteStore.cs` | — (interface only; BCL IO in the local implementation) | `RemoteStoreTests.cs` |
| 10 | `5abcb85` | 2026-12-06 | feat: add sync service over remote store | Push/pull the whole `.drivegit/` tree over `IRemoteStore`: immutable objects/commits are skipped when already present, mutable `index.json`/`refs/` upload only when changed, refs written last. Working tree is never touched by pull. | `src/DriveGit.Core/SyncService.cs` | — | `SyncServiceTests.cs` |
| 11 | `97fdaf7` | 2026-12-06 | feat: add sync and update commands with local remote | Wire sync into the CLI (`sync` = push, `update` = pull) against the local-folder remote, and extract machine-local settings (`config.json`: remote folder id, local remote path) into `RepositoryConfig` so they are never synced. | `src/DriveGit.Core/RepositoryConfig.cs`, `src/DriveGit/Commands/SyncCommands.cs`, `UpdateCommands.cs`, `InitCommands.cs`, `Program.cs` | — | `RepositoryConfigTests.cs` |
| 12 | `f4ffe79` | 2026-12-06 | feat: add Google Drive remote store listing | Create the separate `DriveGit.Drive` project (kept out of Core so the reflection-heavy Google client never infects the dependency-free engine) and prove the hard part first: listing a Drive folder and mapping Drive file IDs ↔ relative paths. | `DriveGit.slnx`, `src/DriveGit.Drive/DriveGit.Drive.csproj`, `src/DriveGit.Drive/DriveLister.cs`, `src/DriveGit.Drive/DrivePathMapper.cs`, test project reference | **Google.Apis.Drive.v3 1.78.0.4327** (direct package; pulls in `Google.Apis.Auth` transitively) | `GoogleDriveMappingTests.cs` |
| 13 | `0c95340` | 2026-12-06 | feat: add Google desktop OAuth service | Authentication as its own small service: desktop OAuth flow, client secrets loaded from outside the repo (`%LOCALAPPDATA%\DriveGit\credentials.json` or `DRIVEGIT_CREDENTIALS`), refresh token cached in a per-user data store. Never committed, never synced. | `src/DriveGit.Drive/GoogleAuthService.cs` | Google desktop OAuth via `Google.Apis.Auth.OAuth2` / `FileDataStore` (from the Drive.v3 package dependency) | `GoogleAuthServiceTests.cs` |
| 14 | `c6c1211` | 2026-12-06 | feat: sync repositories through Google Drive | Complete Phase 2: `GoogleDriveRemoteStore` implements `IRemoteStore` over Drive (resumable uploads, content hash in the `drivegitHash` app property), `sync`/`update` choose local-folder vs Drive from `RepositoryConfig`, and every relative path is funneled through one validator. | `src/DriveGit.Drive/GoogleDriveRemoteStore.cs`, `src/DriveGit.Drive/DriveRemoteFolder.cs`, `src/DriveGit.Core/Remote/RemotePathValidator.cs`, `LocalFolderRemoteStore.cs`, `SyncCommands.cs`, `UpdateCommands.cs`, `DriveGit.csproj` | — (uses Google.Apis.Drive.v3 from commit 12; resumable media upload is built into that client) | — (covered by commits 12–13 mapping/auth tests plus earlier `SyncServiceTests`) |

The same chain as a diagram:

```mermaid
flowchart TD
  c1["1 · 6f4d3c7 scaffold<br/>ConsoleAppFramework"] --> c2["2 · aac041c<br/>Spectre.Console"]
  c2 --> c3["3 · c3a3a34 init"]
  c3 --> c4["4 · c2f356e object store<br/>Core + tests born"]
  c4 --> c5["5 · d0f518a save"]
  c5 --> c6["6 · 425fe66 history/restore services"]
  c6 --> c7["7 · 89eb929 history/restore/diff commands"]
  c7 --> c8["8 · 200723f Phase 2 plan (docs)"]
  c8 --> c9["9 · 59dc490 IRemoteStore + local folder"]
  c9 --> c10["10 · 5abcb85 SyncService"]
  c10 --> c11["11 · 97fdaf7 sync/update commands"]
  c11 --> c12["12 · f4ffe79 DriveGit.Drive listing<br/>Google.Apis.Drive.v3"]
  c12 --> c13["13 · 0c95340 Google OAuth"]
  c13 --> c14["14 · c6c1211 sync through Google Drive"]
```

Reading pattern to notice: **services before commands** (commits 6→7, 9→10→11),
**one library per commit at most** (1, 2, 12), and **tests land in the same
commit as the code they cover** from commit 4 onward.

## 2. Architecture at HEAD

```mermaid
flowchart TD
  user["User at terminal"] --> prog["Program.cs<br/>ConsoleAppFramework 5.8.1<br/>registers: root, init, save,<br/>history, restore, diff, sync, update"]
  prog --> cmds["Commands/*.cs (thin)<br/>arg mapping + exit codes<br/>Spectre.Console 0.57.2 rendering"]
  cmds --> core["DriveGit.Core — no NuGet packages (BCL only)"]
  core --> obj["ObjectStore<br/>SHA-256 CAS"]
  core --> snap["SnapshotService + CommitManifest<br/>HistoryService · RestoreService<br/>DiffService · SyncService · RepositoryConfig"]
  core --> remote["IRemoteStore<br/>List / Upload / Download"]
  snap --> store[(".drivegit/<br/>objects · commits · refs · index")]
  obj --> store
  remote --> local["LocalFolderRemoteStore<br/>(Core — tests + local remotes)"]
  remote --> gdrive["GoogleDriveRemoteStore + DriveLister<br/>+ GoogleAuthService (OAuth)<br/>DriveGit.Drive — Google.Apis.Drive.v3 1.78.0.4327"]
  gdrive --> drive[("Google Drive folder<br/>mirrors .drivegit layout")]
  tests["DriveGit.Tests<br/>xUnit + CsCheck property tests"] --> core
  tests --> gdrive
```

What the diagram is really saying — four rules the commits enforce:

1. **Thin CLI, fat Core.** `Program.cs` and `Commands/*.cs` only parse, map,
   call one Core service, and render via Spectre.Console (commit 2's split).
   All engine logic lives in `DriveGit.Core` services, which is why commits
   6 and 10 could land services before any command existed.
2. **Core has zero NuGet dependencies.** SHA-256, file IO, JSON — all BCL
   (commit 4). The Google client is reflection-heavy, so it lives in its own
   `DriveGit.Drive` project (commit 12) and Core never references it; the CLI
   project is the only place the layers meet.
3. **`IRemoteStore` is the Phase 2 seam.** `SyncService` (commit 10) speaks
   only List/Upload/Download. `LocalFolderRemoteStore` makes it testable
   offline; `GoogleDriveRemoteStore` (commit 14) is a drop-in second
   implementation. `sync`/`update` pick between them from `RepositoryConfig`.
4. **Storage is DriveGit's own format.** `.drivegit/` holds content-addressed
   `objects/`, `commits/` manifests, `refs/`, and `index.json` — never a raw
   `.git` folder, and working-tree files only reach Drive as objects via
   `save` → `sync`. Machine-local `config.json` (remote folder id / local
   remote path) is never synced in either direction.

## 3. Reference

### Libraries

| Package | Version | Project | First commit | Responsibility |
|---------|---------|---------|--------------|----------------|
| ConsoleAppFramework | 5.8.1 | `src/DriveGit` | `6f4d3c7` | CLI parsing and dispatch; source-generated (NativeAOT-safe), owns `--help`/`--version` |
| Spectre.Console | 0.57.2 | `src/DriveGit` | `aac041c` | All rich console rendering: markup, tables, errors, progress |
| *(none — BCL only)* | — | `src/DriveGit.Core` | `c2f356e` | The engine: SHA-256 hashing, file IO, JSON. Deliberately dependency-free |
| Google.Apis.Drive.v3 | 1.78.0.4327 | `src/DriveGit.Drive` | `f4ffe79` | Google Drive API v3 client: file list/create/update/download, resumable uploads; brings `Google.Apis.Auth` (desktop OAuth) transitively |
| xunit | 2.9.3 | `tests/DriveGit.Tests` | `c2f356e` | Test framework |
| CsCheck | 5.0.2 | `tests/DriveGit.Tests` | `c2f356e` | Property-based tests (`Gen<T>.Sample(...)` inside normal test methods) |
| Microsoft.NET.Test.Sdk | 17.14.1 | `tests/DriveGit.Tests` | `c2f356e` | Test host (`dotnet test`) |
| xunit.runner.visualstudio | 3.1.4 | `tests/DriveGit.Tests` | `c2f356e` | VSTest adapter for xUnit |
| coverlet.collector | 6.0.4 | `tests/DriveGit.Tests` | `c2f356e` | Code-coverage collection |

### Commands

| Command | File | Core service(s) | Storage touched |
|---------|------|-----------------|-----------------|
| *(root)* | `src/DriveGit/Program.cs` | — | — (prints help hint via Spectre.Console) |
| `init` | `src/DriveGit/Commands/InitCommands.cs` | — (layout creation; `RepositoryConfig` since commit 11) | Creates `.drivegit/{objects,commits,refs/branches}`, `config.json`, `HEAD` |
| `save` | `src/DriveGit/Commands/SaveCommands.cs` | `SnapshotService` + `ObjectStore` + `CommitManifest` | Writes objects + new commit manifest + refs/index |
| `history` | `src/DriveGit/Commands/HistoryCommands.cs` | `HistoryService` | Reads `commits/` + refs |
| `restore` | `src/DriveGit/Commands/RestoreCommands.cs` | `RestoreService` (+ `ObjectStore`) | Reads objects; writes working-tree files |
| `diff` | `src/DriveGit/Commands/DiffCommands.cs` | `DiffService` | Reads two commit manifests |
| `sync` (push) | `src/DriveGit/Commands/SyncCommands.cs` | `SyncService` over `IRemoteStore` (`LocalFolderRemoteStore` or `GoogleDriveRemoteStore`, chosen via `RepositoryConfig`) | Uploads `.drivegit/` (excluding machine-local `config.json`); refs last |
| `update` (pull) | `src/DriveGit/Commands/UpdateCommands.cs` | `SyncService` over `IRemoteStore` | Downloads missing/changed `.drivegit/` metadata only; working tree untouched — run `restore` after |

### Where to read next

Follow the timeline, then read in this order at HEAD: `src/DriveGit/Program.cs`
(12 lines — the whole command surface) → `Commands/SaveCommands.cs` (thinnest
possible command) → `src/DriveGit.Core/SnapshotService.cs` →
`ObjectStore.cs` → `src/DriveGit.Core/Remote/IRemoteStore.cs` →
`SyncService.cs` → `src/DriveGit.Drive/GoogleDriveRemoteStore.cs`. Each test
file in `tests/DriveGit.Tests/` is named after the commit that introduced its
subject — the fastest way to re-derive "why" for any Core class.
