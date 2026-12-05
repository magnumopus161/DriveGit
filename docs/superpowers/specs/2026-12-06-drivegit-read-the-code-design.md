# DriveGit "Read the Code" Diagram — Design

Date: 2026-12-06
Status: Approved design (user selected Timeline + Architecture, Interactive HTML + repo Markdown)

## Problem

The DriveGit repo was built commit-by-commit (10 commits on `main` at spec
writing, HEAD `5abcb85`; the count is rechecked at build time because Phase 2
work is landing concurrently).
A reader opening the code at HEAD sees the final shape but not *why* each piece
exists or *which library* introduced it. The user wants a diagram-like reading
guide that follows the generated code through its commit history, explaining the
idea behind each commit and the library used at each step.

## Goal

Produce one reading guide, in two renderings of the same content:

1. **Interactive HTML** shown in chat (scrollable timeline, clickable/filterable
   commits and libraries) — primary reading experience.
2. **`docs/read-the-code.md`** committed in the repo — durable Markdown with
   Mermaid diagrams that renders on GitHub and can be updated as new commits land.

## Non-goals

- No code changes in this work. The diagram describes existing code only.
- Uncommitted work-in-progress in the working tree (e.g. `sync`/`update` CLI
  commands, `RepositoryConfig`) is **excluded**: the timeline covers committed
  history on `main` only, rechecked at build time. If WIP lands as commits
  before the build, those commits join the timeline the same way.
- No new commits are created in the DriveGit history being diagrammed (other
  than the diagram's own `docs:` commit, and this spec's commit).
- Not a generic git-graph: `gitGraph` alone cannot carry idea/files/library per
  commit, so timeline cards + tables are the primary form.

## Content design

### Section 1 — Commit timeline (oldest → newest, reading order)

One entry per commit on `main` (verified via `git log --reverse`):

| # | Hash | Date | Subject | Idea (why) | Files added/changed | Library/API introduced | Tests |
|---|------|------|---------|------------|---------------------|------------------------|-------|
| 1 | `6f4d3c7` | 2026-12-05 | chore: scaffold DriveGit CLI with ConsoleAppFramework | Minimal CLI skeleton first; framework choice is the only commitment | `.gitignore`, plan doc, `DriveGit.csproj`, `Program.cs` | ConsoleAppFramework 5.8.1 | — |
| 2 | `aac041c` | 2026-12-05 | feat: render root command output with Spectre.Console | Separate concerns: parsing/dispatch vs rich rendering | `dotnet-tools.json`, `.slopwatch/baseline.json`, csproj, `Program.cs` | Spectre.Console 0.57.2 | — |
| 3 | `c3a3a34` | 2026-12-05 | feat: add local init command | First real command: create the local `.drivegit/` repo layout | `InitCommands.cs`, `Program.cs` | — (BCL only) | — |
| 4 | `c2f356e` | 2026-12-05 | feat: add content-addressable object store | Introduce Core + tests; SHA-256 content-addressed storage with dedup is the engine's foundation | `DriveGit.slnx`, `DriveGit.Core/` (`ObjectStore.cs`), test project | — (BCL SHA-256); xUnit + CsCheck arrive with test project | `ObjectStoreTests.cs` |
| 5 | `d0f518a` | 2026-12-05 | feat: add save command | Snapshot working files into objects + a commit manifest | `CommitManifest.cs`, `SnapshotService.cs`, `SaveCommands.cs` | — | `SnapshotServiceTests.cs` |
| 6 | `425fe66` | 2026-12-06 | feat: add history and restore services | Read side of the engine before exposing it in the CLI (services first, TDD) | `HistoryService.cs`, `RestoreService.cs` | — | `HistoryRestoreTests.cs` |
| 7 | `89eb929` | 2026-12-06 | feat: add history, restore, and diff commands | Expose history/restore in CLI and add diff between commits | `DiffService.cs`, `Diff/History/RestoreCommands.cs` | — | `DiffServiceTests.cs`, `HistoryRestoreTests.cs` |
| 8 | `200723f` | 2026-12-06 | docs: add Phase 2 implementation plan | Docs-only commit: plan for syncing `.drivegit/` to Google Drive. Kept in timeline and labeled docs-only, not skipped | Phase 2 plan doc | — (Google Drive API planned, not yet code) | — |
| 9 | `59dc490` | 2026-12-06 | feat: add remote store abstraction with local folder implementation | Phase 2 seam: sync logic behind `IRemoteStore`, proven with a local folder instead of network/credentials | `Remote/IRemoteStore.cs`, `Remote/LocalFolderRemoteStore.cs` | — (interface only; Drive impl is a later task) | `RemoteStoreTests.cs` |
| 10 | `5abcb85` | 2026-12-06 | feat: add sync service over remote store | Push/pull `.drivegit/` metadata over `IRemoteStore` (immutable objects/commits skipped if present; refs/index written last) — still no network | `SyncService.cs` | — | `SyncServiceTests.cs` |

Exact per-commit file lists and ideas must be re-verified against
`git show --stat` and the Phase 1/2 plan docs during implementation; the table
above is the approved structure, not a substitute for that check.

### Section 2 — Architecture at HEAD (rechecked at build time)

A Mermaid flowchart (and the HTML equivalent) showing:

- **CLI layer** (`src/DriveGit/`): `Program.cs` registers `""`, `init`, `save`,
  `history`, `restore`, `diff` via ConsoleAppFramework; thin `Commands/*.cs`
  map arguments to Core services; all rich output via Spectre.Console.
- **Core layer** (`src/DriveGit.Core/`, no NuGet packages — BCL only):
  `ObjectStore` (SHA-256 CAS) → `SnapshotService` + `CommitManifest` (save) →
  `HistoryService` (list commits) → `RestoreService` (write files back) →
  `DiffService` (compare commits); `Remote/IRemoteStore` +
  `LocalFolderRemoteStore` as the Phase 2 sync seam, with `SyncService`
  (push/pull over `IRemoteStore`) on top of it.
- **Storage**: `.drivegit/{objects,commits,refs,index}` layout created by `init`.
- **Tests** (`tests/DriveGit.Tests/`): xUnit + CsCheck property tests +
  coverlet; one test file per Core service area.

Arrows: CLI command → Core service → `.drivegit/` storage; tests → Core.

### Section 3 — Reference tables

1. **Library table**: package → version → project → first commit → responsibility.
   - ConsoleAppFramework 5.8.1 (`src/DriveGit`, commit 1) — CLI parsing/dispatch, source-generated.
   - Spectre.Console 0.57.2 (`src/DriveGit`, commit 2) — all rich console rendering.
   - (none) (`src/DriveGit.Core`) — engine is deliberately dependency-free.
   - xUnit 2.9.3 / CsCheck 5.0.2 / coverlet.collector 6.0.4 (`tests`, commit 4) — unit + property tests.
2. **Command table**: `init/save/history/restore/diff` (+ root) → command file →
   Core service → storage touched.

## Rendering design

- **Markdown** (`docs/read-the-code.md`): headings, the three sections above,
  one Mermaid flowchart for architecture and one Mermaid timeline/`flowchart`
  for the commit chain. Must render standalone on GitHub.
- **HTML** (chat artifact via `html_preview` → `html_render`): same content;
  vertical timeline with one card per commit; filter chips by layer
  (CLI / Core / Tests / Docs) and library; clicking a commit highlights the
  architecture nodes/files it introduced. Uses T3 theme CSS variables only
  (`--background`, `--foreground`, `--card`, `--border`, `--primary`, …);
  no fixed page background, no `vh`/`height:100%` on html/body.
- Single source of truth: write Markdown first, derive HTML from it, so the two
  never diverge in facts. Hashes, file lists, package versions are copied from
  `git log` / `git ls-files` / `*.csproj` output, not from memory.

## Verification

- `git log --oneline --reverse` count matches timeline rows at build time
  (10 commits as of 2026-12-06; grows if concurrent Phase 2 commits land first).
- Every file named in the timeline exists in that commit (`git show --stat <hash>`).
- Every package/version matches `*.csproj` at HEAD.
- `html_preview` reports no console errors before `html_render`.
- Markdown Mermaid blocks are syntactically valid (no unescaped pipes in labels).

## Alternatives rejected

- **Commit stepper wizard** — hides architecture, poor as a durable reference.
- **Git-graph only (`gitGraph`)** — faithful to git but cannot carry
  idea/files/library per commit legibly.
- **Architecture only** — loses the commit-by-commit "idea" the user asked for.
