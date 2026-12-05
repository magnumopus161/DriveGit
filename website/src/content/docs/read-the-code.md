---
title: Read the Code
description: How DriveGit was built, commit by commit, with the architecture at HEAD.
---

How this codebase was built, commit by commit — the idea behind each commit,
the files it added, and the library it introduced — followed by the
architecture at HEAD. Read Section 1 top to bottom and you will have watched
every file in `src/` being born, in the order it was born.

> Scope: committed history on `main` as of 2026-12-06, last DriveGit feature
> commit `bf664e9`. Meta-commits about this guide, the docs site, or agent
> tooling (design specs, the implementation plan, rendered-docs updates,
> `.gitignore` chores) are excluded from the timeline. Uncommitted work in
> progress, if any exists when you read this in a dirty working tree, is
> excluded by definition — check `git status`.

**Learning goal.** Beyond shipping DriveGit, this project is also for learning
how Git is built internally — objects, hashes, refs, `HEAD`, index/staging,
history, remotes — by reimplementing a deliberately simplified version you can
read end to end, and for learning how to use Git through the matching commands
(`add`, `commit`, `status`, `log`, `diff`, `checkout`, `push`, `pull`,
`remote`). [`Architecture`](../architecture/) maps every Git concept to
its DriveGit counterpart (including where DriveGit intentionally differs) and
walks the daily command workflow; read the code in the order given there to
follow the lesson.

## 1. Commit timeline

Oldest first (reading order). One row per commit on `main`.

| # | Hash | Date | Subject | Idea (why this commit exists) | Files added / changed | Library / API introduced | Tests |
|---|------|------|---------|-------------------------------|-----------------------|--------------------------|-------|
| 1 | `6f4d3c7` | 2026-12-05 | chore: scaffold DriveGit CLI with ConsoleAppFramework | Start with the smallest runnable thing: a CLI skeleton whose only real decision is the framework. No engine, no storage yet. | `.gitignore`, Phase 1 plan doc, `src/DriveGit/DriveGit.csproj`, `src/DriveGit/Program.cs` | **ConsoleAppFramework 5.8.1** — source-generated CLI parsing/dispatch, `--help`/`--version` for free | — |
| 2 | `aac041c` | 2026-12-05 | feat: render root command output with Spectre.Console | Split the two CLI jobs from day one: ConsoleAppFramework *parses and dispatches*, Spectre.Console *renders*. The root command proves the rendering path before any real command exists. | `dotnet-tools.json`, `.slopwatch/baseline.json`, `DriveGit.csproj`, `Program.cs` | **Spectre.Console 0.57.2** — `AnsiConsole` markup/tables/progress for all rich output | — |
| 3 | `c3a3a34` | 2026-12-05 | feat: add local init command | First real command and first contact with storage: create the `.drivegit/` layout (`objects/`, `commits/`, `refs/branches/`, `config.json`, `HEAD`) that every later command assumes. | `src/DriveGit/Commands/InitCommands.cs`, `Program.cs` | — (BCL file IO only) | — |
| 4 | `c2f356e` | 2026-12-05 | feat: add content-addressable object store | Create the engine project and the test project together with the first piece of pure logic worth testing: SHA-256 content-addressed storage. Identical bytes deduplicate to one object — this is the foundation everything else stands on. | `DriveGit.slnx`, `src/DriveGit.Core/DriveGit.Core.csproj`, `src/DriveGit.Core/ObjectStore.cs`, `DriveGit.csproj`, `tests/DriveGit.Tests/DriveGit.Tests.csproj` | — in Core (**BCL SHA-256 only**, deliberately dependency-free); test stack arrives: **xUnit 2.9.3 + CsCheck 5.0.2** | `ObjectStoreTests.cs` |
| 5 | `d0f518a` | 2026-12-05 | feat: add save command | Turn working-tree files into a snapshot: hash each file into the object store, record the file→hash mapping in a commit manifest. “Save” is DriveGit's first word for Git's “commit”. | `src/DriveGit.Core/CommitManifest.cs`, `src/DriveGit.Core/SnapshotService.cs`, `src/DriveGit/Commands/SaveCommands.cs`, `Program.cs` | — | `SnapshotServiceTests.cs` |
| 6 | `425fe66` | 2026-12-06 | feat: add history and restore services | Build the *read side* of the engine as services first, before any CLI: list past snapshots (history) and write a snapshot's files back to disk (restore). | `src/DriveGit.Core/HistoryService.cs`, `src/DriveGit.Core/RestoreService.cs`, small tweaks in `ObjectStore.cs` / `SnapshotService.cs` | — | `HistoryRestoreTests.cs` |
| 7 | `89eb929` | 2026-12-06 | feat: add history, restore, and diff commands | Expose history/restore in the CLI and add the last read operation: diff between two commits, computed from their manifests (added/removed/changed paths). | `src/DriveGit.Core/DiffService.cs`, `src/DriveGit/Commands/HistoryCommands.cs`, `RestoreCommands.cs`, `DiffCommands.cs`, `Program.cs` | — | `DiffServiceTests.cs`, `HistoryRestoreTests.cs` |
| 8 | `200723f` | 2026-12-06 | docs: add Phase 2 implementation plan | **Docs-only commit — no code.** Phase 1 is a complete local engine; this commit plans Phase 2: syncing `.drivegit/` metadata to Google Drive behind an `IRemoteStore` interface, proven first against a local folder. | `docs/superpowers/plans/2026-12-06-drivegit-phase2.md` | — (Google Drive API is planned here, verified against official docs, not yet code) | — |
| 9 | `59dc490` | 2026-12-06 | feat: add remote store abstraction with local folder implementation | The Phase 2 seam: all sync logic will talk to `IRemoteStore` (List/Upload/Download by relative path). A local-folder implementation proves the contract in tests with zero network and zero credentials. | `src/DriveGit.Core/Remote/IRemoteStore.cs`, `src/DriveGit.Core/Remote/LocalFolderRemoteStore.cs` | — (interface only; BCL IO in the local implementation) | `RemoteStoreTests.cs` |
| 10 | `5abcb85` | 2026-12-06 | feat: add sync service over remote store | Push/pull the whole `.drivegit/` tree over `IRemoteStore`: immutable objects/commits are skipped when already present, mutable `index.json`/`refs/` upload only when changed, refs written last. Working tree is never touched by pull. | `src/DriveGit.Core/SyncService.cs` | — | `SyncServiceTests.cs` |
| 11 | `97fdaf7` | 2026-12-06 | feat: add sync and update commands with local remote | Wire sync into the CLI (`sync` = push, `update` = pull) against the local-folder remote, and extract machine-local settings (`config.json`: remote folder id, local remote path) into `RepositoryConfig` so they are never synced. | `src/DriveGit.Core/RepositoryConfig.cs`, `src/DriveGit/Commands/SyncCommands.cs`, `UpdateCommands.cs`, `InitCommands.cs`, `Program.cs` | — | `RepositoryConfigTests.cs` |
| 12 | `f4ffe79` | 2026-12-06 | feat: add Google Drive remote store listing | Create the separate `DriveGit.Drive` project (kept out of Core so the reflection-heavy Google client never infects the dependency-free engine) and prove the hard part first: listing a Drive folder and mapping Drive file IDs ↔ relative paths. | `DriveGit.slnx`, `src/DriveGit.Drive/DriveGit.Drive.csproj`, `src/DriveGit.Drive/DriveLister.cs`, `src/DriveGit.Drive/DrivePathMapper.cs`, test project reference | **Google.Apis.Drive.v3 1.78.0.4327** (direct package; pulls in `Google.Apis.Auth` transitively) | `GoogleDriveMappingTests.cs` |
| 13 | `0c95340` | 2026-12-06 | feat: add Google desktop OAuth service | Authentication as its own small service: desktop OAuth flow, client secrets loaded from outside the repo (`%LOCALAPPDATA%\DriveGit\credentials.json` or `DRIVEGIT_CREDENTIALS`), refresh token cached in a per-user data store. Never committed, never synced. | `src/DriveGit.Drive/GoogleAuthService.cs` | Google desktop OAuth via `Google.Apis.Auth.OAuth2` / `FileDataStore` (from the Drive.v3 package dependency) | `GoogleAuthServiceTests.cs` |
| 14 | `c6c1211` | 2026-12-06 | feat: sync repositories through Google Drive | Complete Phase 2: `GoogleDriveRemoteStore` implements `IRemoteStore` over Drive (resumable uploads, content hash in the `drivegitHash` app property), `sync`/`update` choose local-folder vs Drive from `RepositoryConfig`, and every relative path is funneled through one validator. | `src/DriveGit.Drive/GoogleDriveRemoteStore.cs`, `src/DriveGit.Drive/DriveRemoteFolder.cs`, `src/DriveGit.Core/Remote/RemotePathValidator.cs`, `LocalFolderRemoteStore.cs`, `SyncCommands.cs`, `UpdateCommands.cs`, `DriveGit.csproj` | — (uses Google.Apis.Drive.v3 from commit 12; resumable media upload is built into that client) | — (covered by commits 12–13 mapping/auth tests plus earlier `SyncServiceTests`) |
| 15 | `ed4fa2d` | 2026-12-06 | feat: add setup command with Google configuration links | Setting up Google Cloud is the most confusing part of using DriveGit → ship a guided `setup` command that prints the exact console URLs (project, Drive API, consent, OAuth client) instead of making users hunt for them. | `src/DriveGit/Commands/SetupCommands.cs`, `Program.cs`, minor `GoogleAuthService.cs`, Phase 2 plan tweak | Spectre.Console hyperlinks `[link=…]` | — |
| 16 | `0725be0` | 2026-12-06 | fix: update setup step 4 to Clients create-client flow | Google moved the OAuth client UI around → point step 4 at “Clients → Create client” so the instructions match today's console. | `SetupCommands.cs` | — | — |
| 17 | `f13ec3e` | 2026-12-06 | feat: setup installs downloaded credentials file | Users keep forgetting *where* `credentials.json` must live → `setup -f <path>` validates the downloaded JSON (must be Google OAuth client secrets) and copies it to `%LOCALAPPDATA%\DriveGit\credentials.json`. | `src/DriveGit.Drive/GoogleAuthService.cs` (`InstallCredentialsFile`), `SetupCommands.cs`, `GoogleAuthServiceTests.cs` | JSON validation via `System.Text.Json` (BCL) | `GoogleAuthServiceTests.cs` |
| 18 | `258e8a0` | 2026-12-06 | feat: setup --open opens Google configuration pages | Reading four URLs and pasting them is tedious → `--open` runs a wizard that opens each page in the browser and waits for Enter between steps; `SetupGuide` centralizes the step list so it lives in one place. | `src/DriveGit.Drive/SetupGuide.cs`, `SetupCommands.cs`, `SetupGuideTests.cs` | `Process.Start` + shell open (BCL) per OS; `DRIVEGIT_NO_BROWSER=1` dry-run for tests | `SetupGuideTests.cs` |
| 19 | `afbd2b1` | 2026-12-06 | feat: setup auto-detects downloaded credentials | The most-forgotten step is moving the JSON → scan the Downloads folder for the newest `client_secret*.json` and install it automatically (skipping invalid files). | `GoogleAuthService.cs` (`TryInstallLatestDownloadedCredentials`), `SetupCommands.cs`, `GoogleAuthServiceTests.cs` | — | `GoogleAuthServiceTests.cs` |
| 20 | `4a8b741` | 2026-12-06 | docs: add manual Phase 2 setup test guide | **Docs-only.** A human checklist to walk the whole Google setup + push/pull flow end to end before trusting it. | `docs/manual-test-phase2-setup.md` | — | — |
| 21 | `10c4745` | 2026-12-06 | fix: shorten redundant Enable wording in setup step 2 | Copy tweak: the step title already said “Enable”, repeating it in the text was noise. | `SetupGuide.cs` | — | — |
| 22 | `f807606` | 2026-12-06 | fix: align setup step 3 with Auth Platform contact flow | Google's consent-screen UI renamed fields → update step 3 wording to match the Auth Platform contact-information flow. | `SetupGuide.cs`, manual test guide | — | — |
| 23 | `d492b95` | 2026-12-06 | fix: mention test-user fallback in setup step 3 | If sign-in is blocked for an External app, adding yourself under Test users fixes it → say so in the guide and lock the wording with a test. | `SetupGuide.cs`, manual test guide, `SetupGuideTests.cs` | — | `SetupGuideTests.cs` |
| 24 | `8b267e7` | 2026-12-06 | feat: add staging and status services | The engine lacked Git's *staging area* and `status` → `RepositoryIndex` (index.json becomes `{branch, head, staged}`), `StagingService` (`add`, with `add .` replacing the staged set so deletions stage too), `StatusService` (HEAD ↔ index ↔ working tree), and `SnapshotService.CommitStaged` so commit captures only what was staged. | `src/DriveGit.Core/RepositoryIndex.cs`, `StagingService.cs`, `StatusService.cs`, `SnapshotService.cs`, `StagingStatusTests.cs` | — (BCL JSON) | `StagingStatusTests.cs` |
| 25 | `966cd47` | 2026-12-06 | feat: add git-style add/commit/status commands | Expose the staging engine in the CLI using Git's vocabulary (`add`, `commit`, `status`) instead of DriveGit's earlier one-step `save`. | `src/DriveGit/Commands/AddCommands.cs`, `CommitCommands.cs`, `StatusCommands.cs`, `Program.cs` | — | (covered by `StagingStatusTests` from commit 24) |
| 26 | `8da9c65` | 2026-12-06 | fix: drop friendly command aliases for alpha | Decide to keep Git-style names only (`log`, `checkout`, `push`, `pull`); the friendly `save`/`history`/`restore`/`sync`/`update` registrations are dropped. `SaveCommands` remains in code but is no longer registered. | `Program.cs`, `HistoryCommands.cs`, `SetupCommands.cs`, manual test guide | — | — |
| 27 | `77f05d9` | 2026-12-06 | feat: add remote URL configuration model | Give the remote a Git-like URL instead of raw fields: `local:<path>`, `drive:<folder-name>`, `drive:id=<folder-id>` (`gdrive:` alias), stored in `config.json`; `remoteFolderName` joins the config. | `src/DriveGit.Core/RemoteUrl.cs`, `RepositoryConfig.cs` (`WithRemote`, `RemoteFolderName`), `RemoteUrlTests.cs`, `RepositoryConfigTests.cs` | — | `RemoteUrlTests.cs` |
| 28 | `d90bb09` | 2026-12-06 | feat: add git-style remote command | `drivegit remote [add\|remove\|set-url\|-v]` manages the single `origin` remote; push/pull read the URL from config and honor a configured Drive folder name. | `src/DriveGit/Commands/RemoteCommands.cs`, `SyncCommands.cs`, `UpdateCommands.cs`, `Program.cs`, manual test guide | — | (covered by `RemoteUrlTests` from commit 27) |
| 29 | `82c2375` | 2026-12-06 | docs: update manual test guide for git-style commands | **Docs-only.** Rewrite the manual checklist around the new `add`/`commit`/`status`/`remote`/`push`/`pull` names. | `docs/manual-test-phase2-setup.md` | — | — |
| 30 | `f93624d` | 2026-12-06 | feat: show per-file sync progress | Syncing a whole metadata tree is opaque while it runs → make progress a first-class output: `SyncProgress(direction, path, current, total)` reported through `IProgress<T>`, with the transfer plan computed first so the total is known before the first byte moves. CLI side: `ConsoleProgress` prints one line per file. | `src/DriveGit.Core/SyncService.cs`, `src/DriveGit/Commands/ConsoleProgress.cs`, `SyncCommands.cs`, `UpdateCommands.cs` | `IProgress<T>` (BCL) | `SyncServiceTests.cs` |
| 31 | `c63f1d9` | 2026-12-06 | docs: document remote management commands | **Docs-only.** The manual test guide gains steps for `remote add/remove/set-url/-v` now that the command exists. | `docs/manual-test-phase2-setup.md` | — | — |
| 32 | `d6f511c` | 2026-12-06 | docs: make remote step re-runnable in manual test guide | **Docs-only.** The remote setup step can be re-run without erroring, so testers stop getting stuck half-way. | `docs/manual-test-phase2-setup.md` | — | — |
| 33 | `e2350e8` | 2026-12-06 | feat: add tree mirror service for HEAD snapshots | A remote full of hashed objects is unreadable for humans → also mirror HEAD's committed files to the remote root with their real names, tracked in `.drivegit/mirror.json` so unchanged files are skipped and stale files deleted. `IRemoteStore` grows `DeleteAsync` (both backends implement it; the local one prunes empty directories). | `src/DriveGit.Core/TreeMirrorService.cs`, `src/DriveGit.Core/Remote/IRemoteStore.cs`, `LocalFolderRemoteStore.cs`, `src/DriveGit.Drive/GoogleDriveRemoteStore.cs` | Google Drive `Files.Delete` in the Drive backend | `TreeMirrorTests.cs`, `RemoteStoreTests.cs` |
| 34 | `ac5b752` | 2026-12-06 | feat: mirror HEAD tree to remote on push | Wire the mirror into `push`: after the metadata sync, mirror HEAD and report how many project files changed. Push now leaves the remote usable as a plain folder browser. | `src/DriveGit/Commands/SyncCommands.cs` | — | (covered by `TreeMirrorTests`) |
| 35 | `b145240` | 2026-12-06 | feat: store remote metadata under .drivegit folder | Keep the remote root clean for the mirrored project files → metadata now lives under `.drivegit/` on the remote. Pull prefers the prefixed layout but still reads legacy root-level metadata (backward compatible), and `mirror.json` joins `config.json` as remote/machine state excluded from sync. | `src/DriveGit.Core/SyncService.cs` | — | `SyncServiceTests.cs` |
| 36 | `698751d` | 2026-12-06 | docs: turn manual test notes into end-user guide | **Docs-only.** The internal manual test checklist is rewritten as `docs/user-guide.md` for actual users (setup, remote, daily commands). | `docs/user-guide.md` (replaces `docs/manual-test-phase2-setup.md`) | — | — |
| 37 | `bf664e9` | 2026-12-06 | feat: animate sync progress in interactive terminals | One updating progress bar reads better than scrolling lines when a human is watching → `SyncProgressRunner` picks Spectre's live `Progress` in interactive terminals (description = direction + escaped path) and keeps the plain `ConsoleProgress` lines when output is redirected. | `src/DriveGit/Commands/SyncProgressRunner.cs`, `SyncCommands.cs`, `UpdateCommands.cs` | Spectre.Console `Progress` / `ProgressTask` | (Core side covered by `SyncServiceTests`) |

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
  c14 --> c15["15 · ed4fa2d setup command"]
  c15 --> c16["16 · 0725be0 setup step 4 fix"]
  c16 --> c17["17 · f13ec3e setup installs credentials"]
  c17 --> c18["18 · 258e8a0 setup --open wizard"]
  c18 --> c19["19 · afbd2b1 setup auto-detects Downloads"]
  c19 --> c20["20 · 4a8b741 manual test guide (docs)"]
  c20 --> c21["21 · 10c4745 step 2 wording"]
  c21 --> c22["22 · f807606 step 3 contact flow"]
  c22 --> c23["23 · d492b95 test-user fallback"]
  c23 --> c24["24 · 8b267e7 staging + status services"]
  c24 --> c25["25 · 966cd47 add/commit/status commands"]
  c25 --> c26["26 · 8da9c65 drop friendly aliases"]
  c26 --> c27["27 · 77f05d9 RemoteUrl model"]
  c27 --> c28["28 · d90bb09 remote command"]
  c28 --> c29["29 · 82c2375 manual guide update (docs)"]
  c29 --> c30["30 · f93624d per-file sync progress"]
  c30 --> c31["31 · c63f1d9 remote docs (docs)"]
  c31 --> c32["32 · d6f511c re-runnable remote step (docs)"]
  c32 --> c33["33 · e2350e8 TreeMirrorService<br/>IRemoteStore.DeleteAsync"]
  c33 --> c34["34 · ac5b752 push mirrors HEAD"]
  c34 --> c35["35 · b145240 remote metadata under .drivegit/"]
  c35 --> c36["36 · 698751d user guide (docs)"]
  c36 --> c37["37 · bf664e9 animated progress bar"]
```

Reading pattern to notice: **services before commands** (commits 6→7, 9→10→11,
24→25), **one library per commit at most** (1, 2, 12), **tests land in the same
commit as the code they cover** from commit 4 onward, **the CLI vocabulary
converges on Git's** (25, 26, 28) after an initial exploratory phase, and the
**last stretch adds cross-cutting concerns** rather than new commands: progress
(30, 37), human-readable remote (33–35).

## 2. Architecture at HEAD

```mermaid
flowchart TD
  user["User at terminal"] --> prog["Program.cs<br/>ConsoleAppFramework<br/>root · init · status · add · commit<br/>log · diff · checkout · push · pull<br/>remote · setup"]
  prog --> cmds["Commands/*.cs (thin)<br/>arg mapping + exit codes<br/>Spectre.Console 0.57.2 rendering<br/>SyncProgressRunner (live progress)"]
  cmds --> core["DriveGit.Core — no NuGet packages (BCL only)"]
  core --> obj["ObjectStore<br/>SHA-256 CAS"]
  core --> staging["StagingService + RepositoryIndex<br/>staging area in index.json"]
  core --> snap["SnapshotService (Save / CommitStaged)<br/>HistoryService · RestoreService · DiffService<br/>StatusService · SyncService · TreeMirrorService<br/>RepositoryConfig · RemoteUrl"]
  core --> remote["IRemoteStore<br/>List / Upload / Download / Delete"]
  snap --> store[(".drivegit/<br/>objects · commits · refs · index.json<br/>HEAD · config.json")]
  obj --> store
  staging --> store
  remote --> local["LocalFolderRemoteStore<br/>(Core — tests + local remotes)"]
  remote --> gdrive["GoogleDriveRemoteStore + DriveLister<br/>+ GoogleAuthService (OAuth)<br/>DriveGit.Drive — Google.Apis.Drive.v3 1.78.0.4327"]
  gdrive --> drive[("Google Drive folder<br/>.drivegit/ metadata + HEAD files mirrored at root")]
  tests["DriveGit.Tests<br/>xUnit + CsCheck property tests"] --> core
  tests --> gdrive
```

What the diagram is really saying — four rules the commits enforce:

1. **Thin CLI, fat Core.** `Program.cs` and `Commands/*.cs` only parse, map,
   call one Core service, and render via Spectre.Console (commit 2's split).
   All engine logic lives in `DriveGit.Core` services, which is why commits
   6, 10 and 24 could land services before any command existed.
2. **Core has zero NuGet dependencies.** SHA-256, file IO, JSON — all BCL
   (commit 4). The Google client is reflection-heavy, so it lives in its own
   `DriveGit.Drive` project (commit 12) and Core never references it; the CLI
   project is the only place the layers meet.
3. **`IRemoteStore` is the Phase 2 seam, and `RemoteUrl` picks the backend.**
   `SyncService` (commit 10) speaks only List/Upload/Download/Delete.
   `LocalFolderRemoteStore` makes it testable offline; `GoogleDriveRemoteStore`
   (commit 14) is a drop-in second implementation. `config.json` stores a
   remote URL (`local:`, `drive:`, `drive:id=`) via `RemoteUrl`/`RepositoryConfig`
   (commits 27–28), and `push`/`pull` choose the backend from it. Since commit
   33 `TreeMirrorService` also uses the same interface to mirror HEAD's files
   to the remote root.
4. **Storage is DriveGit's own format, with a real staging area.** `.drivegit/`
   holds content-addressed `objects/`, `commits/` manifests, `refs/`, and
   `index.json` = `{ branch, head, staged }` (commit 24) — never a raw `.git`
   folder, and working-tree files only reach Drive as objects via
   `add`+`commit` → `push`. On the remote, metadata lives under `.drivegit/`
   (commit 35) while HEAD's files are mirrored at the root for humans (commit
   34). Machine/remote-local state (`config.json`, `mirror.json`) is excluded
   from sync.

## 3. Reference

### Libraries

| Package | Version | Project | First commit | Responsibility |
|---------|---------|---------|--------------|----------------|
| ConsoleAppFramework | 5.8.1 | `src/DriveGit` | `6f4d3c7` | CLI parsing and dispatch; source-generated (NativeAOT-safe), owns `--help`/`--version` |
| Spectre.Console | 0.57.2 | `src/DriveGit` | `aac041c` | All rich console rendering: markup, tables, errors, hyperlinks |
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
| `init` | `src/DriveGit/Commands/InitCommands.cs` | RepositoryConfig | Creates `.drivegit/{objects,commits,refs/branches}`, `config.json`, `HEAD`, `index.json` |
| `status` | `src/DriveGit/Commands/StatusCommands.cs` | StatusService (+ RepositoryIndex, HistoryService) | Reads `HEAD`, ref, `index.json`, commit manifest, objects; hashes working tree in memory (no writes) |
| `add` | `src/DriveGit/Commands/AddCommands.cs` | StagingService (+ ObjectStore, RepositoryIndex) | Writes objects + `index.json` |
| `commit` | `src/DriveGit/Commands/CommitCommands.cs` | SnapshotService.CommitStaged | Writes `commits/<id>.json`, branch ref, `index.json` |
| `log` | `src/DriveGit/Commands/HistoryCommands.cs` | HistoryService | Reads `commits/` + refs |
| `diff` | `src/DriveGit/Commands/DiffCommands.cs` | DiffService | Reads two commit manifests |
| `checkout` | `src/DriveGit/Commands/RestoreCommands.cs` | RestoreService (+ ObjectStore, HistoryService) | Reads objects; writes/deletes working-tree files |
| `push` | `src/DriveGit/Commands/SyncCommands.cs` | SyncService + TreeMirrorService over `IRemoteStore` (chosen via `RemoteUrl`); progress via `SyncProgressRunner` | Uploads `.drivegit/` metadata (excluding `config.json`, `mirror.json`); mirrors HEAD files at the remote root; refs last |
| `pull` | `src/DriveGit/Commands/UpdateCommands.cs` | SyncService over `IRemoteStore`; progress via `SyncProgressRunner` | Downloads missing/changed `.drivegit/` metadata only (legacy root layout still read); working tree untouched — run `checkout` after |
| `remote` | `src/DriveGit/Commands/RemoteCommands.cs` | RepositoryConfig + RemoteUrl | Reads/writes `config.json` (`add`, `remove`, `set-url`, list) |
| `setup` | `src/DriveGit/Commands/SetupCommands.cs` | GoogleAuthService + SetupGuide (Drive) | Writes `credentials.json` under `%LOCALAPPDATA%\DriveGit\` (outside the repo) |

`save`, `history`, `restore`, `sync`, `update` are no longer registered since
`8da9c65`; `SaveCommands.cs` still compiles but is dead CLI surface.

### Where to read next

Follow the timeline, then read in this order at HEAD: `src/DriveGit/Program.cs`
(15 lines — the whole command surface) → `Commands/StatusCommands.cs` (read
only, three-state comparison) → `Commands/AddCommands.cs` → `Core/StagingService.cs`
→ `Core/RepositoryIndex.cs` → `Core/SnapshotService.cs` (`CommitStaged` →
`WriteCommit`) → `Core/StatusService.cs` → `Core/ObjectStore.cs` →
`Core/Remote/IRemoteStore.cs` → `Core/SyncService.cs` → `Core/TreeMirrorService.cs`
→ `Commands/SyncProgressRunner.cs` → `Core/RemoteUrl.cs` →
`src/DriveGit.Drive/GoogleDriveRemoteStore.cs`. Each test file in
`tests/DriveGit.Tests/` is named after the commit that introduced its subject —
the fastest way to re-derive "why" for any Core class.
