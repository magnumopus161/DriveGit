# DriveGit Phase 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Sync a repository's `.drivegit/` metadata (objects, commits, refs, index) to Google Drive as the remote storage, and pull it back on another machine — without ever uploading working-tree source files directly.

**Architecture:** All sync logic lives in Core behind an `IRemoteStore` interface (`List`/`Upload`/`Download` by relative path). A local-folder implementation proves the logic in tests with no network or credentials (Task 2a). The real Google Drive implementation lives in a separate `DriveGit.Drive` project so the Google client dependency (reflection-heavy, NativeAOT-unfriendly) never touches Core (Task 2b). The CLI gains `sync` (push) and `update` (pull); Phase 2 pull moves metadata only and never overwrites the working tree.

**Tech Stack:** .NET 10 / C# 13+, ConsoleAppFramework 5.8.1, Spectre.Console, CsCheck 5.x for tests, `Google.Apis.Drive.v3` + `Google.Apis.Auth` (Task 2b only).

## Global Constraints

- Everything in this repository must be written in English: source code, comments, documentation, and commit messages.
- After every step, run `dotnet tool run slopwatch analyze` and resolve or explicitly report every new finding before committing.
- The testing library is CsCheck; tests are written first (RED) and watched failing before implementation (GREEN), one small reviewed commit per task.
- Credentials and tokens never enter the repository and are never synced: default location `%LOCALAPPDATA%\DriveGit\` (`credentials.json` + token store), overridable via the `DRIVEGIT_CREDENTIALS` environment variable. `.gitignore` already covers repo-root `credentials.json`/`token.yaml` if a user deviates.
- `.drivegit/config.json` holds machine-local settings (including the remote folder id) and is **excluded from sync in both directions**.
- Only `.drivegit/` contents are synced. Working-tree files reach Drive exclusively as content-addressed objects via `save`.
- Phase 2 is single-user: push overwrites the remote ref/index last (refs written last), pull overwrites the local ref/index. Divergence detection and merge are Phase 3.
- `update` (pull) never touches the working tree in Phase 2. After a pull that advances the branch, the user runs `restore <id>` explicitly.

## Verified API facts (checked 2026-12-06)

- Package: `Google.Apis.Drive.v3`; service constructed as `new DriveService(new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "DriveGit" })`.
- Desktop OAuth: `GoogleWebAuthorizationBroker.AuthorizeAsync(clientSecrets, scopes, "user", ct, new FileDataStore(folder))` — opens the browser, caches the refresh token in the data store for reuse.
- Scopes are exposed as `DriveService.ScopeConstants.*`, including `DriveFile` (only files the app creates — the recommended least-privilege scope) and `Drive`.
- Listing: `service.Files.List()` with `q = "'<folderId>' in parents and trashed = false"`, `Fields = "nextPageToken, files(id, name, mimeType, size)"`, `PageSize = 1000`, paginate on `NextPageToken`. Folder mime type: `application/vnd.google-apps.folder`.
- Upload: `service.Files.Create(metadata, stream, mimeType)` returns a media-upload request (`UploadAsync()`), resumable by default in the .NET client (chunked, exponential backoff built in, `ChunkSize` in multiples of 256 KB). Updating an existing file uses `Files.Update(...)` (PATCH).
- Download: `service.Files.Get(fileId)` with `DownloadAsync(stream)` (client sets `alt=media`); `MediaDownloader` exists for chunked downloads with progress.
- Sources: Drive API guides (search-files, manage-uploads, manage-downloads), Google API .NET client media-upload guide, official `dotnet-samples` DriveV3Snippets.

---

### Task 2a-1: `IRemoteStore` interface + local-folder implementation

**Files:**
- Create: `src/DriveGit.Core/Remote/IRemoteStore.cs`
- Create: `src/DriveGit.Core/Remote/LocalFolderRemoteStore.cs`
- Create: `tests/DriveGit.Tests/RemoteStoreTests.cs`

**Interfaces:**
- Consumes: validated relative paths (`/`-separated, no rooted/`..`/empty segments — same rules as manifest entry validation in `RestoreService`).
- Produces:

```csharp
public sealed record RemoteEntry(string RelativePath, long Size, string? Hash);

public interface IRemoteStore
{
    Task<IReadOnlyList<RemoteEntry>> ListAsync(CancellationToken cancellationToken = default);
    Task UploadAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default);
    Task<byte[]?> DownloadAsync(string relativePath, CancellationToken cancellationToken = default);
}
```

`LocalFolderRemoteStore(string rootDirectory)` maps relative paths under one local folder (the fake's "remote `.drivegit`"), creates directories on upload, overwrites on re-upload, returns `null` on missing download, and lists recursively sorted ordinal. `Hash` is `ObjectStore.ComputeHash(content)` for files it reads.

- [ ] **Step 1: Write failing tests** — round-trip arbitrary bytes at nested paths (CsCheck), list ordering/metadata, missing → `null`, overwrite replaces content.
- [ ] **Step 2: Implement interface + local store** (sync-over-async via `Task.FromResult`/`Task.CompletedTask`).
- [ ] **Step 3: Green + slopwatch.** `dotnet test DriveGit.slnx`; `dotnet tool run slopwatch analyze`.
- [ ] **Step 4: Commit** — `feat: add remote store abstraction with local folder implementation`

### Task 2a-2: `SyncService` push/pull over `IRemoteStore`

**Files:**
- Create: `src/DriveGit.Core/SyncService.cs`
- Create: `tests/DriveGit.Tests/SyncServiceTests.cs`

**Interfaces:**
- Consumes: `IRemoteStore`, a repository directory with `.drivegit/` layout.
- Produces: `SyncService(IRemoteStore store)` with `Task<SyncResult> PushAsync(string repositoryDirectory, CancellationToken)` and `Task<SyncResult> PullAsync(string repositoryDirectory, CancellationToken)`, where `SyncResult(IReadOnlyList<string> Uploaded, IReadOnlyList<string> Downloaded, int Skipped)`.

Push algorithm: enumerate local `.drivegit/` files recursively (excluding `config.json`), sort by write priority — `objects/` (0), `commits/` (1), `index.json` (2), `refs/` (3), anything else (4) — then for each: skip if remote already has the path and it is immutable (`objects/`/`commits/`); for mutable paths (`index.json`, `refs/`) skip only if remote bytes equal local bytes; otherwise upload. Refs are therefore written last.

Pull algorithm: list remote, create local `.drivegit/{objects,commits,refs}` if missing, download missing files, and for mutable paths download only when bytes differ. `config.json` is never downloaded. Local-only files are never deleted. The working tree is not touched.

- [ ] **Step 1: Write failing tests** — push uploads objects+commits+index+ref; second push uploads nothing; pull into a fresh initialized repo makes `HistoryService.List` return the same ids; CsCheck integration property (save arbitrary content → push → pull to a second repo → restore → bytes equal).
- [ ] **Step 2: Implement `SyncService`.**
- [ ] **Step 3: Green + slopwatch.**
- [ ] **Step 4: Commit** — `feat: add sync service over remote store`

### Task 2a-3: CLI `sync`/`update` against a local-folder remote + config model

**Files:**
- Create: `src/DriveGit.Core/RepositoryConfig.cs`
- Modify: `src/DriveGit/Commands/InitCommands.cs` (write config via the model)
- Create: `src/DriveGit/Commands/SyncCommands.cs`
- Create: `src/DriveGit/Commands/UpdateCommands.cs`
- Modify: `src/DriveGit/Program.cs`

**Interfaces:**
- Produces: `RepositoryConfig { Version, DefaultBranch, RemoteFolderId, LocalRemotePath }` with `Load/Save` for `.drivegit/config.json` (case-insensitive JSON). `sync`/`update` are `Task<int>` commands, `-p|--path` option, mirroring `save`'s error style.
- Remote selection in this task: `LocalRemotePath` from config → `LocalFolderRemoteStore`. Google selection arrives in Task 2b-3.

- [ ] **Step 1: Implement `RepositoryConfig`** and switch `init` to use it (output JSON stays `{"version":1,"defaultBranch":"main"}` for a fresh repo).
- [ ] **Step 2: Implement `SyncCommands.Push`/`UpdateCommands.Pull`** (name the command methods `Sync`/`Update`): repo check → config load → local remote → `SyncService` → Spectre summary (`Uploaded N, skipped M` / `Downloaded N, skipped M`); missing `localRemotePath` → red error, exit 1.
- [ ] **Step 3: End-to-end manual check** — two scratch repos sharing one local remote folder: save in A → sync → update in B → B `history` matches A → B `restore <id>` reproduces A's files.
- [ ] **Step 4: Green + slopwatch. Commit** — `feat: add sync and update commands with local remote`

### Task 2b-1: `DriveGit.Drive` project + pure Drive mapping layer

**Files:**
- Create: `src/DriveGit.Drive/DriveGit.Drive.csproj` (package `Google.Apis.Drive.v3`)
- Create: `src/DriveGit.Drive/DriveLister.cs`
- Modify: `DriveGit.slnx`, `src/DriveGit/DriveGit.csproj` (project reference)
- Create: `tests/DriveGit.Tests/GoogleDriveMappingTests.cs`

**Interfaces:**
- Produces (this task): the pure mapping helpers plus a static `DriveLister.ListRecursiveAsync(DriveService service, string rootFolderId, CancellationToken)` returning `RemoteEntry` lists (and the path→id cache the full store reuses in Task 2b-3). No `IRemoteStore` implementation is committed in this task; `GoogleDriveRemoteStore` arrives complete in Task 2b-3.

List implementation: breadth-first traversal from the root folder, paginating every folder (`PageSize = 1000`, follow `NextPageToken`), caching `relativePath → fileId` and folder path → folder id for uploads/downloads within the call.

- [ ] **Step 1: Write failing tests** for the pure mapping helpers (query string escaping of ids, entry relative-path building, hash derivation from an `objects/ab/cdef...` path, folder detection).
- [ ] **Step 2: Implement** the mapping helpers and `DriveLister.ListRecursiveAsync` (breadth-first traversal, paginating every folder).
- [ ] **Step 3: Green + slopwatch. Commit** — `feat: add Google Drive remote store listing`

> Review-gate note: if no Google test account is available during 2b-1, split it into 2b-1a (mapping layer + tests, no network) and 2b-1b (live listing) at that review.

### Task 2b-2: Desktop OAuth (`GoogleAuthService`)

**Files:**
- Create: `src/DriveGit.Drive/GoogleAuthService.cs`
- Modify: `tests/DriveGit.Tests/...` (credentials-path resolution tests only; the browser flow itself is manual)

**Interfaces:**
- Produces: `GoogleAuthService(string? credentialsPath = null)` with `Task<DriveService> CreateServiceAsync(CancellationToken)`:
  - Credentials path: explicit constructor value → `DRIVEGIT_CREDENTIALS` env var → `%LOCALAPPDATA%\DriveGit\credentials.json`.
  - Missing file → `InvalidOperationException` with setup instructions (create a Google Cloud project, enable Drive API, OAuth consent screen, Desktop-app credentials download).
  - Secrets via `GoogleClientSecrets.Load(stream)`, authorization via `GoogleWebAuthorizationBroker.AuthorizeAsync(secrets, [DriveService.ScopeConstants.DriveFile], "user", ct, new FileDataStore(tokenFolder))`, token folder default `%LOCALAPPDATA%\DriveGit\token-store`.
  - Service: `new DriveService(new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "DriveGit" })`.

- [ ] **Step 1: Implement** path resolution (pure, tested) + authorization flow.
- [ ] **Step 2: Manual check** — `drivegit setup` prints the steps below with clickable Console links and creates the credentials folder; first `sync` call opens the browser consent flow once; second call reuses the cached token without a browser.
- [ ] **Step 3: Green + slopwatch. Commit** — `feat: add Google desktop OAuth service`

### Task 2b-3: Drive upload/download + CLI Google remote wiring

**Files:**
- Create: `src/DriveGit.Drive/GoogleDriveRemoteStore.cs`
- Modify: `src/DriveGit/Commands/SyncCommands.cs`, `src/DriveGit/Commands/UpdateCommands.cs` (remote selection: local path → Google)
- Modify: `src/DriveGit.Core/RepositoryConfig.cs` (persist `remoteFolderId` — already in the model from 2a-3)

**Interfaces:**
- `UploadAsync`: ensure the folder chain (find-or-create per segment, cache ids), then create-or-update: existing file → `Files.Update` media upload; new file → `Files.Create` with `Parents`, `Name`, `MimeType = "application/octet-stream"`, `AppProperties["drivegitHash"] = ObjectStore.ComputeHash(content)`. Await `UploadAsync()` and check `UploadStatus`.
- `DownloadAsync`: resolve relative path → file id via the traversal cache, `Files.Get(id)` + `DownloadAsync(MemoryStream)`; missing → `null`.
- Remote root resolution in the CLI: if `RemoteFolderId` is set, use it; else find-or-create a folder named `<repository folder name>.drivegit` in My Drive, store its id in `config.json`, then proceed.

- [ ] **Step 1: Implement upload/download** in `GoogleDriveRemoteStore`.
- [ ] **Step 2: Wire remote selection in `sync`/`update`** (local path wins for development/tests; otherwise Google).
- [ ] **Step 3: Manual integration checklist** — `sync` publishes `.drivegit` tree visible in the Drive web UI; second `sync` uploads 0; `update` in a fresh clone pulls identical history; `restore` reproduces files; delete the remote folder id from config → next `sync` creates a fresh remote folder.
- [ ] **Step 4: Green + slopwatch. Commit** — `feat: sync repositories through Google Drive`

## Open decisions for the Phase 2 review gate

1. **OAuth scope (recommended: `drive.file`)** — least privilege; the app can only access files/folders it created, which is all DriveGit needs since it creates its own remote folder. Full `drive` scope only if users must point DriveGit at pre-existing folders they created by hand.
2. **Remote folder name (recommended: `<repo folder name>.drivegit` in My Drive root)** — visible and recognizable in the Drive UI; id persisted in local config after first creation.
3. **Pull semantics (recommended: metadata only)** — `update` never overwrites the working tree in Phase 2; the user runs `restore <id>` explicitly. Automatic clean-tree pull is a Phase 3 candidate.
4. **Push conflict policy (recommended: last-writer-wins for ref/index, documented)** — safe for the single-user phase; divergence detection lands in Phase 3.

## Roadmap after Phase 2

- **Phase 3 — Collaboration & sync safety:** divergence detection on push/pull, optional locking, branch-aware sync.
- **Phase 4 — Branch/merge/conflict:** commit graph, three-way merge, conflict resolution screens.
- **Phase 5 — Packaging:** publish NativeAOT single-file (requires verifying `Google.Apis.*` trimming/AOT behavior — a known risk to spike before committing to it), README for vibe-coding users.
