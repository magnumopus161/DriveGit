# Read-the-Code Diagram Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the DriveGit "read the code" guide — a commit-by-commit timeline (idea, files, library per commit) plus a HEAD architecture map — as `docs/read-the-code.md` with Mermaid, and the same content as an interactive HTML artifact in chat.

**Architecture:** Markdown first as the single source of truth, derived only from verified `git log` / `git ls-files` / `*.csproj` facts collected in Task 1. The HTML artifact is derived from that Markdown (same facts, timeline cards + filter chips); no code files are modified.

**Tech Stack:** Markdown + Mermaid (repo doc), inline HTML/CSS/JS using T3 theme CSS variables (`--background`, `--foreground`, `--card`, `--border`, `--primary`, `--muted`, `--radius`, `--font-sans`, `--font-mono`) rendered via `html_preview` → `html_render`.

## Global Constraints

- Everything in this repository must be written in English: source code, comments, documentation, and commit messages.
- Timeline covers **committed DriveGit history on `main` only**, rechecked at Task 1; uncommitted work-in-progress in the working tree is excluded and named as excluded if present. The diagram's own meta-commits (this plan, the design spec `303c48b`, the guide commit) are excluded from the timeline rows and noted in one footnote line instead — the timeline documents DriveGit, not the diagram about it.
- Every hash, file list, and package version must come from `git log` / `git show --stat` / `git ls-files` / `*.csproj` output — never from memory.
- No code changes: this plan creates/modifies documentation and a chat HTML artifact only. Do not touch `src/` or `tests/` — concurrent Phase 2 work may be in flight there.
- Stage and commit only this plan's doc files (`docs/read-the-code.md`, and the plan/spec files when committed); never `git add -A` / `git add .` in this repo while other work is in flight.
- HTML artifact: leave `html`/`body`/outer element with no background, no `vh` units, no `height:100%` on html/body; use theme CSS variables only.

---

## File Structure

- Create: `docs/read-the-code.md` — the durable guide: Section 1 timeline table + Mermaid commit chain, Section 2 Mermaid architecture flowchart, Section 3 library and command reference tables.
- Create (chat only, no repo file): interactive HTML with one card per commit, layer/library filter chips, and an architecture block mirroring Section 2.
- Reference (read-only): `docs/superpowers/specs/2026-12-06-drivegit-read-the-code-design.md`, `docs/superpowers/plans/2026-12-05-drivegit.md`, `docs/superpowers/plans/2026-12-06-drivegit-phase2.md`, all `*.csproj`, `src/DriveGit/Program.cs`.

---

### Task 1: Collect verified facts at build time

**Files:**
- Read-only: git history, `*.csproj`, plan docs above. Creates no files.

**Interfaces:**
- Consumes: spec `docs/superpowers/specs/2026-12-06-drivegit-read-the-code-design.md`.
- Produces: the fact list Task 2/3 transcribe — ordered commit list (oldest→newest) with per-commit files, package versions per project, current `src/` file list, working-tree WIP to exclude.

- [ ] **Step 1: List committed history and per-commit files**

Run (PowerShell):
```powershell
git log --oneline --reverse
git log --stat --oneline --reverse
```
Expected: one row per commit on `main`. History is growing concurrently (Phase 2), so use whatever `git log` actually prints at execution time. Known DriveGit commits as of plan writing, oldest→newest: `6f4d3c7` scaffold → `aac041c` Spectre → `c3a3a34` init → `c2f356e` object store → `d0f518a` save → `425fe66` history/restore services → `89eb929` history/restore/diff commands → `200723f` Phase 2 plan (docs) → `59dc490` remote store → `5abcb85` sync service → `97fdaf7` sync/update commands → `f4ffe79` Google Drive remote store listing → `0c95340` Google desktop OAuth service → `c6c1211` sync repositories through Google Drive. Exclude only meta-commits about this diagram (spec `303c48b`, this plan, the guide commit from Task 2).

- [ ] **Step 2: Confirm working-tree exclusions**

Run:
```powershell
git status --short
git ls-files
```
Expected: any `??`/` M` entries are uncommitted WIP (e.g. a new project folder); record them as excluded from the timeline. `git ls-files` is the committed file inventory Task 2/3 must match.

- [ ] **Step 3: Confirm libraries and entry points**

Run:
```powershell
Get-ChildItem -Recurse -Filter *.csproj | ForEach-Object { Write-Output $_.FullName; Get-Content $_.FullName }
Get-Content src\DriveGit\Program.cs
```
Expected: `DriveGit` (CLI) references ConsoleAppFramework 5.8.1 + Spectre.Console 0.57.2 and registers `""`, `init`, `save`, `history`, `restore`, `diff`, `sync`, `update` (as committed by execution time — transcribe `Program.cs` exactly); `DriveGit.Core` has no `PackageReference`; tests reference xUnit 2.9.3, CsCheck 5.0.2, coverlet.collector 6.0.4, Microsoft.NET.Test.Sdk 17.14.1. If a `DriveGit.Drive` project exists at execution time (Phase 2), transcribe its packages exactly as printed (expected: Google Drive/Auth client libraries) and include it as its own architecture layer. Transcribe all versions exactly as printed.

---

### Task 2: Write `docs/read-the-code.md`

**Files:**
- Create: `docs/read-the-code.md`
- Read: Task 1 fact list, spec Sections 1–3.

**Interfaces:**
- Consumes: Task 1 facts (commit list, file lists, versions, entry points).
- Produces: the Markdown source of truth Task 3 derives HTML from. Headings and tables exactly: `# Read the Code: DriveGit`, `## 1. Commit timeline`, `## 2. Architecture at HEAD`, `## 3. Reference`.

- [ ] **Step 1: Write Section 1 — timeline**

Create `docs/read-the-code.md` starting:
```markdown
# Read the Code: DriveGit

How this codebase was built, commit by commit — the idea behind each commit,
the files it added, and the library it introduced — followed by the
architecture at HEAD.

## 1. Commit timeline

Oldest first (reading order). One row per commit on `main`.
```

Then one table row per commit from Task 1, columns: `# | Hash | Date | Subject | Idea | Files | Library/API introduced | Tests`. Transcribe the spec's Section 1 rows for commits 1–10. For later commits use their verified `git show --stat` (known as of plan writing: `97fdaf7` = `RepositoryConfig.cs` + `SyncCommands`/`UpdateCommands` + `Program.cs` registration + `RepositoryConfigTests.cs`, no new library; `f4ffe79`/`0c95340`/`c6c1211` = new `DriveGit.Drive` project, Google Drive listing/OAuth/sync — transcribe packages from its csproj per Task 1 Step 3). Mark docs-only commits (e.g. `200723f`) in the Idea column as docs-only; never skip a DriveGit commit.

Follow the table with a Mermaid commit chain, one node per commit, labels `"<hash> <short subject>"`, e.g.:
```mermaid
flowchart TD
  c1["6f4d3c7 scaffold CLI"] --> c2["aac041c Spectre.Console"]
  c2 --> c3["c3a3a34 init command"]
```
(extend to the last commit from Task 1; keep labels free of unescaped `|` and `"`).

- [ ] **Step 2: Write Section 2 — architecture at HEAD**

Add `## 2. Architecture at HEAD` with a Mermaid flowchart mirroring the spec:
`Program.cs` (ConsoleAppFramework: root + one node per registered command) → thin `Commands/*.cs` → `DriveGit.Core` services (`ObjectStore`, `SnapshotService`/`CommitManifest`, `HistoryService`, `RestoreService`, `DiffService`, `SyncService`, `Remote/IRemoteStore` + `LocalFolderRemoteStore`) → `.drivegit/{objects,commits,refs}` storage; tests node → Core. If Task 1 found a `DriveGit.Drive` project implementing `IRemoteStore` via Google Drive, add it as a separate layer node behind that interface (label: Google Drive client packages from its csproj) — Core must not depend on it. Label edges with the layer's library (CLI nodes: ConsoleAppFramework/Spectre.Console; Core nodes: BCL only; Drive nodes: Google client). Add 3–5 bullets under the diagram: thin CLI rule, dependency-free Core rule, `IRemoteStore` as the Phase 2 seam (local-folder implementation for tests, Drive implementation for real sync), sync writes refs last.

- [ ] **Step 3: Write Section 3 — reference tables**

Add `## 3. Reference` with two tables from Task 1 facts:
1. Library table: `Package | Version | Project | First commit | Responsibility` — ConsoleAppFramework, Spectre.Console, xUnit, CsCheck, coverlet.collector, Microsoft.NET.Test.Sdk, plus a `(none — BCL only)` row for `DriveGit.Core`.
2. Command table: `Command | File | Core service | Storage touched` — one row per command registered in `Program.cs` at build time.

Close with a `## Scope` note: timeline = committed history as of the build date; uncommitted WIP present at build time (name it) is excluded.

- [ ] **Step 4: Verify Markdown facts**

Run:
```powershell
git log --oneline --reverse
Select-String -Path docs\read-the-code.md -Pattern 'TBD|TODO|FIXME'
```
Expected: table row count (excluding header) equals `git log` count for the covered range; placeholder search returns no matches.

- [ ] **Step 5: Commit**

```powershell
git add -- docs/read-the-code.md
git commit -m "docs: add read-the-code guide with commit timeline and architecture" -- docs/read-the-code.md
```
Expected: commit created containing only `docs/read-the-code.md`; other working-tree changes untouched.

---

### Task 3: Build and render the interactive HTML artifact

**Files:**
- Create: none in repo. Inline HTML passed to `html_preview`, then `html_render`.

**Interfaces:**
- Consumes: `docs/read-the-code.md` (Task 2) — same facts, same commit order.
- Produces: the in-chat interactive diagram the user reads.

- [ ] **Step 1: Write the HTML**

Structure: `<style>` using only theme variables (`--background`, `--foreground`, `--card`, `--card-foreground`, `--border`, `--primary`, `--muted`, `--muted-foreground`, `--radius`, `--font-sans`, `--font-mono`); a header line; filter chips (`All`, `CLI`, `Core`, `Tests`, `Docs`, plus one chip per library from Task 2's library table); one `<article data-layer="..." data-libs="...">` card per commit containing hash/date/subject, Idea, Files, Library, Tests; an architecture section mirroring Task 2 Step 2 (flex rows of boxes with arrows, library labeled per layer); the two reference tables as HTML tables. Small inline `<script>` filtering cards by chip (`display:none` on non-matching). No external URLs, no fixed colors, no `vh` units.

- [ ] **Step 2: Preview**

Call `html_preview` with the inline HTML (appearance `dark`).
Expected: returns a PNG preview height and empty console output (no errors).

- [ ] **Step 3: Render**

Call `html_render` with the same HTML, `title` = `DriveGit — read the code: commit timeline & architecture`, `height` = `contentHeight` from Step 2.
Expected: artifact shown above the final reply; do not paste its content into the reply text.

---

### Task 4: Final verification

**Files:**
- Read-only: `docs/read-the-code.md`, git state.

**Interfaces:**
- Consumes: Tasks 1–3 outputs.
- Produces: evidence the guide is accurate and complete.

- [ ] **Step 1: Cross-check counts and names**

Run:
```powershell
git status --short
git log --oneline -3
```
Expected: `docs/read-the-code.md` committed (Task 2 Step 5); no other files changed by this plan; any remaining dirty entries pre-date this plan (concurrent WIP) and are reported as such, not fixed.

- [ ] **Step 2: Report**

Final reply: link `docs/read-the-code.md` by absolute path, list commits covered (first/last hash), libraries covered, and explicitly note excluded uncommitted WIP if any existed at build time.
