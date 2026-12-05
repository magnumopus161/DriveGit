# Manual Test: Phase 2 Google Setup (Real Flow)

Self-test DriveGit's Google Drive setup with your own Google account.
No environment overrides and no fake files are used in this guide.

## Prerequisites

- Windows PowerShell.
- The built executable from this repo.
- Internet access and a Google account.

```powershell
cd C:\Users\nguye\Desktop\DriveGit
dotnet build DriveGit.slnx

$dg = "C:\Users\nguye\Desktop\DriveGit\src\DriveGit\bin\Debug\net10.0\DriveGit.exe"
Remove-Item Env:DRIVEGIT_CREDENTIALS -ErrorAction SilentlyContinue
Remove-Item Env:DRIVEGIT_NO_BROWSER -ErrorAction SilentlyContinue
& $dg setup --help
```

Expected: help lists `-f, --credentials-file` and `--open`.

## Part 0 (optional): isolate previously downloaded files

If a `client_secret*.json` file from an earlier session is already in your
Downloads folder, `drivegit setup` will install it automatically and skip
the wizard in Part 1. That is correct behavior. To exercise the wizard,
move those files aside first and move them back (or delete them) after
Part 2 succeeds:

```powershell
$backup = "$env:USERPROFILE\Desktop\drivegit-creds-backup"
New-Item -ItemType Directory -Force -Path $backup | Out-Null
Get-ChildItem -LiteralPath "$env:USERPROFILE\Downloads" -Filter "client_secret*.json" -File |
    Move-Item -Destination $backup
```

## Part 1: run the setup wizard with a real browser

```powershell
& $dg setup --open
```

Four Google pages open one at a time. After finishing each page, press
**Enter** in the terminal to continue:

| Step | Page that opens | What to do |
|---|---|---|
| 1/4 | Create a Google Cloud project | Sign in, create or select a project (any name), make sure it is selected at the top |
| 2/4 | Google Drive API library | Click **Enable** |
| 3/4 | Google Auth Platform | App name `DriveGit`; user support email: your email; Audience **External**; contact information: your email. If Google later blocks sign-in with an “access denied / not verified” error, open **Audience** and add your email under **Test users**, then run `drivegit push` again |
| 4/4 | Create OAuth client | **Create client** -> Application type **Desktop app** -> **Create** -> **Download JSON** |

Expected at the end of the wizard: exit code `1` with steps 5-6 printed.
This is correct — installation happens in Part 2.

## Part 2: auto-detect and install the downloaded JSON

```powershell
& $dg setup
Write-Output "Exit code: $LASTEXITCODE"
Test-Path -LiteralPath "$env:LOCALAPPDATA\DriveGit\credentials.json"
```

Expected:

```text
Detected downloaded credentials at ...\Downloads\client_secret_....json
and installed them at ...\AppData\Local\DriveGit\credentials.json
Exit code: 0
```

The `Test-Path` check prints `True`. Do not print or share the contents
of `credentials.json` — it contains your OAuth client secret.

Fallback if auto-detection does not find the file:

```powershell
Get-ChildItem -LiteralPath "$env:USERPROFILE\Downloads" -Filter "client_secret*.json" -File
& $dg setup --credentials-file "<full-path-to-the-downloaded-json>"
```

## Part 3: first push (OAuth consent happens here)

```powershell
$a = "C:\Users\nguye\Desktop\DriveGit-Phase2-Test-A"
New-Item -ItemType Directory -Force -Path "$a\sub" | Out-Null
Set-Content -LiteralPath "$a\hello.txt" -Value "hello drive" -NoNewline
Set-Content -LiteralPath "$a\sub\notes.txt" -Value "first snapshot" -NoNewline

& $dg init --path $a
& $dg status --path $a
& $dg add --path $a .
& $dg status --path $a
& $dg commit -m "first snapshot" --path $a
& $dg status --path $a

# Optional: choose the remote folder name explicitly. Without this, push
# creates a folder named after the repository folder (<repo>.drivegit).
# Re-runnable: add fails if origin already exists (e.g. from an earlier
# push), so fall back to set-url.
& $dg remote --path $a add origin drive:<folder-name>
if ($LASTEXITCODE -ne 0) { & $dg remote --path $a set-url origin drive:<folder-name> }
& $dg remote --path $a -v

& $dg push --path $a
Write-Output "Exit code: $LASTEXITCODE"
```

Expected along the way: the first `status` lists both files as untracked,
the second shows them under **Changes to be committed**, and the third
prints `Nothing to commit, working tree clean`.

Expected on first push: your browser opens the Google sign-in/consent
screen. Sign in with the same Google account and click **Allow**. (A
"not verified" style warning may appear while your app is in Testing —
that is expected for your own unpublished app.) Then:

```text
Synced to remote: N uploaded, 0 skipped
Exit code: 0
```

Verify the remote setup:

```powershell
Get-Content -LiteralPath "$a\.drivegit\config.json"
```

Expected: JSON now contains a `remoteFolderId` value. In
<https://drive.google.com>, open the folder you configured above (or the
default `<repo-folder>.drivegit` folder when you skipped the optional
step) and confirm `objects/`, `commits/`, `refs/`
and `index.json` are visible.

Second push must be a no-op:

```powershell
& $dg push --path $a
```

Expected: `Synced to remote: 0 uploaded, N skipped`.

## Part 4: fresh clone — remote, pull, log, checkout

```powershell
$b = "C:\Users\nguye\Desktop\DriveGit-Phase2-Test-B"
& $dg init --path $b
& $dg remote --path $b add origin drive:<same-folder-name-as-Part-3>
& $dg remote --path $b -v
& $dg pull --path $b
Test-Path -LiteralPath "$b\hello.txt"
& $dg log --path $b
```

Expected: pull downloads metadata only, so `hello.txt` does **not**
exist yet (`False`), and log shows the `first snapshot` commit. If you
skipped the optional remote step in Part 3, `<same-folder-name-as-Part-3>`
is `DriveGit-Phase2-Test-A.drivegit` (the default folder name from the
source repo folder); or copy the `remoteFolderId` value from
`$a\.drivegit\config.json` and use `drive:id=<that-id>` instead.

Now restore it and verify the working tree:

```powershell
$short = (& $dg log --path $b | Select-String -Pattern '\b[0-9a-f]{8}\b' |
    Select-Object -First 1).Matches[0].Value
& $dg checkout $short --path $b
Get-Content -LiteralPath "$b\hello.txt" -Raw
Get-Content -LiteralPath "$b\sub\notes.txt" -Raw
```

Expected: `Restored snapshot ... (2 files)`, then `hello drive` and
`first snapshot`.

## Managing the remote

The remote is a single entry named `origin`:

```powershell
& $dg remote --path $b              # list: origin
& $dg remote --path $b -v           # origin  drive:... (push) / (pull)

# Point an existing repo at a different remote folder:
& $dg remote --path $b set-url origin drive:<other-folder-name>

# Remove the remote (e.g. to reconnect from scratch):
& $dg remote --path $b remove origin
& $dg remote --path $b              # "No remote configured ...", exit 1

# Re-add it:
& $dg remote --path $b add origin drive:<folder-name>
```

Notes:

- `add` fails if `origin` already exists (exit 1) — use `set-url` to change it.
- `remove`/`set-url` fail if no remote exists (exit 1) — use `add` first.
- Only `origin` is supported in the alpha; other names are rejected.
- The subcommands appear under `drivegit remote --help` as positional
  arguments, not as separate top-level commands.

## Troubleshooting

| Symptom | Meaning / fix |
|---|---|
| `setup --open` installs immediately without opening pages | A previous download in Downloads was auto-detected — expected; see Part 0 to exercise the wizard |
| Browser does not open | Copy the printed link manually; the steps work in any browser |
| Consent says the app/user is blocked | Add your email under Google Auth Platform -> Audience -> Test users |
| `redirect_uri_mismatch` during push sign-in | The OAuth client was not created as **Desktop app**; create a new one as Desktop app and reinstall it with `drivegit setup --credentials-file <path>` |
| Pull on the second machine finds nothing | The second repo is not configured with the same remote: run `drivegit remote add origin drive:<same-folder-name>` (or `drive:id=<id from the first repo's config>`) there first, then pull again |
| `Remote 'origin' already exists` on `remote add` | An earlier push already created `origin` in this repo's config. Use `drivegit remote set-url origin <url>` instead, or `drivegit remote remove origin` and add again |
| Downloaded file not detected | Check the name matches `client_secret*.json` in Downloads, or pass `--credentials-file` explicitly |
| Asked to sign in again after about a week | Expected while the app is in Testing (7-day refresh-token limit); just run `drivegit push` and consent again, or publish the app in Google Auth Platform later |

## Cleanup

```powershell
Remove-Item -Recurse -Force -LiteralPath $a
Remove-Item -Recurse -Force -LiteralPath $b
```

Delete the Part 0 backup folder only after Part 3 succeeded.
Do **not** delete `%LOCALAPPDATA%\DriveGit\` unless you intend to reset
credentials and cached sign-in tokens completely.
