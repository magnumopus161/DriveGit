---
title: User Guide
description: Build, set up, and use DriveGit.
---

DriveGit is version control without the Git headache: your code is versioned
locally and synced through **Google Drive**, so there is no Git server, no
GitHub account, and no `.git` knowledge required. Your project files also stay
visible in Drive as normal files.

```text
Your project folder
  ├─ your source files          (working tree)
  └─ .drivegit/                 (version history, local)
        └─ synced to Google Drive on push
```

## Requirements

- .NET 10 SDK (to build from source).
- A Google account.

## Build

```powershell
cd C:\Users\nguye\Desktop\DriveGit
dotnet build DriveGit.slnx
$dg = "C:\Users\nguye\Desktop\DriveGit\src\DriveGit\bin\Debug\net10.0\DriveGit.exe"
```

All examples below assume `$dg` points at the executable. If you are inside a
project folder you can omit `--path`; otherwise pass `--path <folder>` **before**
positional arguments (for example `drivegit add --path C:\proj .`).

## 1. Connect Google Drive

```powershell
& $dg setup --open
```

This opens each Google page in order and waits for Enter between steps:

| Step | Page | What to do |
|---|---|---|
| 1/4 | Create a Google Cloud project | Create or select a project (free, no billing) |
| 2/4 | Google Drive API | Click **Enable** |
| 3/4 | Google Auth Platform | App name `DriveGit`, your email; Audience **External**; contact email |
| 4/4 | Create OAuth client | **Create client** → **Desktop app** → **Create** → **Download JSON** |

Then install the downloaded file:

```powershell
& $dg setup
```

`setup` looks for the newest `client_secret*.json` in your Downloads folder,
validates it, and copies it to `%LOCALAPPDATA%\DriveGit\credentials.json`.
You can also pass a path explicitly:

```powershell
& $dg setup --credentials-file "C:\path\to\client_secret.json"
```

If Google blocks sign-in with a "hasn't given you access" / "not verified"
error, open **Google Auth Platform → Audience** in the same project and add
your Gmail under **Test users**, then try again.

## 2. Create a repository

```powershell
& $dg init --path C:\work\MyProject
```

This creates `C:\work\MyProject\.drivegit\` with `config.json`, `HEAD`,
`index.json`, `objects/`, `commits/`, and `refs/branches/main`.

## 3. Connect a remote (optional)

The first `push` creates a Drive folder named after your project folder
(`MyProject.drivegit`). To choose the name yourself:

```powershell
& $dg remote --path C:\work\MyProject add origin drive:MyProject.drivegit
& $dg remote --path C:\work\MyProject -v
```

Remote URL forms:

| URL | Meaning |
|---|---|
| `drive:<folder-name>` | Google Drive folder with that name |
| `drive:id=<folder-id>` | Google Drive folder by id |
| `local:<path>` | Local folder (development/testing) |

Only one remote named `origin` is supported for now. If it already exists,
use `remote set-url origin <url>` instead of `add`.

## 4. Everyday workflow

```powershell
& $dg init            # once per project
& $dg status          # what changed?
& $dg add .           # stage everything (or: add file.txt)
& $dg commit -m "feat: my change"
& $dg log             # history, newest first
& $dg push            # upload history + mirror project files to Drive
```

| Command | Git equivalent | Purpose |
|---|---|---|
| `init` | `git init` | Create the repository |
| `status` | `git status` | Staged / unstaged / untracked changes |
| `add <paths...>` | `git add` | Stage files into the index |
| `commit -m` | `git commit` | Snapshot only the staged files |
| `log` | `git log` | Snapshot history |
| `diff <a> <b>` | `git diff` | Path-level differences between snapshots |
| `checkout <id>` | `git checkout` | Restore the working tree to a snapshot |
| `push` | `git push` | Upload history to the remote |
| `pull` | `git pull` | Download history from the remote |
| `remote ...` | `git remote` | Manage the remote |
| `setup` | — | Google credentials setup |

Snapshot ids can be given in full or as a unique prefix of at least 4 hex
characters (`& $dg checkout 397badf8`).

## What you see in Google Drive

After `push`, the Drive repository folder contains:

- **Your project files at HEAD**, as normal files with their real names
  (`hello.txt`, `sub/notes.txt`, ...). This mirror is written on every push:
  changed files are updated and deleted files are removed.
- **`.drivegit/`** with the version history (`objects/`, `commits/`,
  `refs/`, `index.json`, `HEAD`) and the mirror manifest. You normally never
  need to open it.

Notes:

- Only `.drivegit/` metadata is synced; working-tree files reach Drive only
  through the mirror of committed snapshots.
- `config.json` (machine settings) is never uploaded or downloaded.
- Credentials and sign-in tokens never leave your machine.

## Work on a second machine

```powershell
& $dg init --path C:\work\MyProject
& $dg remote --path C:\work\MyProject add origin drive:MyProject.drivegit
& $dg pull --path C:\work\MyProject
& $dg log --path C:\work\MyProject
& $dg checkout <snapshot-id> --path C:\work\MyProject
```

`pull` downloads history only; `checkout` writes the files into the working
tree. (Automatic clean-tree pull is a later feature.)

## Troubleshooting

| Symptom | Fix |
|---|---|
| `setup --open` installs something immediately without opening pages | A previous download was auto-detected; that is expected |
| Browser does not open | Copy the printed link into any browser |
| Sign-in blocked: "developer hasn't given you access" | Add your Gmail under Google Auth Platform → Audience → Test users |
| `redirect_uri_mismatch` when signing in | Recreate the OAuth client as **Desktop app**, then `setup --credentials-file <path>` again |
| `Remote 'origin' already exists` | Use `remote set-url origin <url>`, or `remote remove origin` and add again |
| `pull` finds nothing on the second machine | Configure the same remote there first (`remote add origin drive:<same-name>` or `drive:id=<id>`) |
| Asked to sign in again after about a week | Expected while the OAuth app is in Testing (7-day refresh-token limit); sign in again |
| Downloaded JSON not detected | Check it matches `client_secret*.json` in Downloads, or pass `--credentials-file` |

## Privacy

- `credentials.json` lives in `%LOCALAPPDATA%\DriveGit\`, outside any project.
- Sign-in tokens are cached in `%LOCALAPPDATA%\DriveGit\token-store\`.
- Delete that folder to sign out and revoke cached access completely.
