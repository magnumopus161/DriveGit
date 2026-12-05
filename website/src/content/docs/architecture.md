---
title: Kiến trúc DriveGit
description: Kiến trúc tổng quan và giải thích từng method trong codebase DriveGit.
---

Tài liệu này trả lời hai câu hỏi: **code được tổ chức như thế nào** và
**từng method làm gì**. Phạm vi là toàn bộ code tự viết trong `src/`
(ba project `DriveGit`, `DriveGit.Core`, `DriveGit.Drive`) tính đến commit
`bf664e9`. Method trong `tests/` và code sinh tự động trong `obj/` không thuộc
phạm vi. Lịch sử “commit nào sinh ra file nào” nằm ở
[`Read the Code`](../read-the-code/); file này tập trung vào kiến trúc
hiện tại và ý nghĩa từng method.

**Mục tiêu học tập (bên cạnh mục tiêu làm ra sản phẩm):** project này còn là
một bài học về chính Git — học **Git được xây dựng thế nào bên trong**
(object, hash, ref, `HEAD`, index/staging, lịch sử, remote) bằng cách tự cài lại
một phiên bản rút gọn và đọc được toàn bộ, đồng thời học **cách sử dụng Git**
thông qua các lệnh tương ứng của DriveGit (`add`, `commit`, `status`, `log`,
`diff`, `checkout`, `push`, `pull`, `remote`). Mục 6 ở cuối file đối chiếu từng
khái niệm của Git gốc với cách DriveGit hiện thực (kèm những chỗ chủ đích đơn
giản hóa/khác đi) và trình bày luồng dùng lệnh hằng ngày — đọc code theo thứ
tự ở mục đó là lộ trình học luôn.

Quy ước đọc bảng method:

- **Method** — chữ ký rút gọn (bỏ kiểu đầy đủ của tham số ít quan trọng).
  Constructor cũng được liệt kê như một method vì nó quyết định dependency.
- **Ý nghĩa** — method này tồn tại để làm gì trong kiến trúc.
- **Vào → Ra / hiệu ứng phụ** — dữ liệu vào, kết quả trả về, và ghi/đọc/xóa
  file hay gọi mạng nếu có. Đây là phần quan trọng nhất khi debug.

## 1. Sơ đồ tổng quan

```mermaid
flowchart TD
  user["Người dùng gõ lệnh"] --> prog["src/DriveGit/Program.cs<br/>ConsoleAppFramework: root + 11 lệnh<br/>init · status · add · commit · log · diff<br/>checkout · push · pull · remote · setup"]
  prog --> cmds["Commands/*.cs — lớp CLI mỏng<br/>kiểm tra .drivegit, gọi service,<br/>in kết quả bằng Spectre.Console, trả 0/1<br/>SyncProgressRunner: progress bar khi terminal interactive"]
  cmds --> core["DriveGit.Core — engine, KHÔNG có NuGet package<br/>ObjectStore · SnapshotService · StagingService<br/>StatusService · RepositoryIndex · HistoryService<br/>RestoreService · DiffService · SyncService<br/>TreeMirrorService · RepositoryConfig · RemoteUrl"]
  cmds --> driveproj["DriveGit.Drive — cầu nối Google<br/>GoogleAuthService · DriveLister · DrivePathMapper<br/>GoogleDriveRemoteStore · DriveRemoteFolder · SetupGuide"]
  core --> store[(".drivegit/<br/>objects · commits · refs · index.json (staging)<br/>HEAD · config.json")]
  core --> seam["IRemoteStore<br/>ListAsync / UploadAsync / DownloadAsync / DeleteAsync"]
  seam --> local["LocalFolderRemoteStore<br/>dùng cho test + remote thư mục local"]
  seam --> gdrive["GoogleDriveRemoteStore<br/>Google.Apis.Drive.v3 + OAuth"]
  gdrive --> gfolder[("Một thư mục trên Google Drive<br/>.drivegit/ metadata + file HEAD mirror ở gốc")]
  tests["tests/DriveGit.Tests<br/>xUnit + CsCheck property tests"] --> core
  tests --> driveproj
```

### Ba project và chiều phụ thuộc

| Project | Vai trò | Phụ thuộc vào | Nguyên tắc |
|---|---|---|---|
| `DriveGit` (CLI) | Nhận lệnh từ terminal, điều phối, in kết quả | `DriveGit.Core`, `DriveGit.Drive` | Mỏng nhất có thể: không chứa logic engine, chỉ map tham số → service → mã thoát `0/1` |
| `DriveGit.Core` | Engine phiên bản cục bộ + thuật toán đồng bộ | **Không package NuGet nào** (chỉ BCL: SHA-256, IO, JSON) | Dependency-free để engine độc lập với mọi backend; mọi “điểm chạm bên ngoài” bị đẩy ra sau interface |
| `DriveGit.Drive` | Backend Google Drive cụ thể | `DriveGit.Core`, `Google.Apis.Drive.v3` | Cách ly thư viện Google (nặng, reflection) khỏi Core; chỉ hiện thực hóa `IRemoteStore` |

Chiều phụ thuộc chỉ chạy một hướng: `Drive` → `Core` → (không gì), và
`CLI` → cả hai. `Core` không bao giờ biết Google Drive tồn tại — muốn thay
backend chỉ cần một hiện thực `IRemoteStore` mới.

### Định dạng lưu trữ `.drivegit/`

```text
<repo>/
├── (file làm việc của người dùng — working tree)
└── .drivegit/
    ├── objects/ab/cdef…        # nội dung file, đặt tên bằng SHA-256 của chính nội dung
    ├── commits/<id>.json       # manifest của một snapshot: parent, branch, timestamp, message, entries[]
    ├── refs/branches/main      # id của commit mới nhất trên nhánh (một dòng text)
    ├── index.json              # staging area: { branch, head, staged: { đường dẫn → hash } }
    ├── HEAD                    # tên nhánh hiện tại, ví dụ "main"
    └── config.json             # cấu hình riêng của máy (remote URL, folder id…): KHÔNG bao giờ sync
```

Bốn ý tưởng cốt lõi nằm trong định dạng này:

1. **Content-addressable**: tên object = SHA-256 của nội dung, nên file giống
   hệt nhau chỉ lưu một lần (deduplication tự nhiên theo hash).
2. **Manifest tách khỏi object**: một “commit” chỉ là file JSON map
   đường dẫn → hash. Restore/diff/checkout chỉ cần đọc manifest + object.
3. **`index.json` là staging area thật**: `add` ghi các file đã chọn vào đây,
   `commit` chỉ chụp những gì đang staged, `status` so ba trạng thái
   `HEAD ↔ index ↔ working tree`. Đây là mô hình của Git, chỉ khác là index
   được lưu bằng JSON đọc được.
4. **Máy-local vs dữ liệu sync**: `config.json` chứa remote URL, folder id,
   đường dẫn remote local của từng máy nên bị loại khỏi sync ở cả hai chiều;
   mọi thứ còn lại trong `.drivegit/` (gồm cả `HEAD`) đều sync được.

Phía remote (thư mục Google Drive hoặc thư mục local) từ commit `b145240` có
hai lớp:

```text
<remote>/
├── .drivegit/                 # metadata đồng bộ từ máy lên
│   ├── objects/ · commits/ · refs/
│   ├── index.json · HEAD
│   └── mirror.json            # sổ theo dõi mirror: đường dẫn → hash (do TreeMirrorService ghi)
└── <file dự án>…              # bản mirror của cây HEAD, giữ nguyên tên thật để người mở Drive đọc được
```

`mirror.json` là trạng thái của remote (không phải của repo) nên cũng bị loại
khỏi sync như `config.json`; pull vẫn đọc được metadata kiểu cũ nằm ngay ở gốc
remote để tương thích ngược.

## 2. Luồng xử lý của từng lệnh

```text
drivegit init                    → tạo .drivegit/ (objects, commits, refs/branches, config.json, HEAD, index.json)
drivegit status                  → StatusService.GetStatus: HEAD→index (staged) và index→working tree (unstaged/untracked)
drivegit add <path… | .>         → StagingService.Stage: hash file vào objects, ghi index.json (add . = thay toàn bộ staged set theo working tree, kể cả file đã xoá)
drivegit commit -m "…"          → SnapshotService.CommitStaged: manifest từ index.staged → commits/, ref nhánh, index
drivegit log                     → HistoryService.List: HEAD → ref nhánh → lần theo Parent, mới nhất trước
drivegit diff <from> <to>         → DiffService.Compare: so manifest theo (path, hash) → Added/Removed/Changed/Unchanged
drivegit checkout <id|prefix>     → ResolveId → RestoreService.Restore: xóa file thừa, ghi lại file từ objects, dọn thư mục rỗng
drivegit push                    → chọn remote từ config (RemoteUrl) → SyncService.PushAsync (có progress)
                                 → TreeMirrorService.MirrorAsync: mirror cây HEAD lên gốc remote
drivegit pull                    → chọn remote như push → SyncService.PullAsync (có progress; chỉ metadata, không đụng working tree)
drivegit remote [add|remove|set-url|-v]
                                 → RepositoryConfig.WithRemote: quản lý remote duy nhất tên origin
drivegit setup [--open|-f <json>] → hướng dẫn/cài credentials Google vào %LOCALAPPDATA%\DriveGit\credentials.json
```

Điểm chung của mọi lệnh CLI (trừ `setup`): kiểm tra `.drivegit/` có tồn tại
không trước — chưa có thì in lỗi đỏ và trả `1`; gọi đúng một service ở Core (hoặc
Drive); bắt **các ngoại lệ đã chọn lọc** (IO, quyền truy cập, trạng thái không
hợp lệ, tham số sai, riêng push/pull thêm lỗi Google API) rồi mới in lỗi.
Dữ liệu do người dùng nhập luôn qua `Markup.Escape` trước khi đưa vào markup
Spectre.Console để tránh lỗi định dạng/trích markup.

## 3. Các kiểu dữ liệu (record) dùng xuyên suốt

| Kiểu | Nằm ở | Ý nghĩa các trường |
|---|---|---|
| `CommitManifest` | `DriveGit.Core` | Một snapshot bất biến: `Id` (SHA-256 của chính manifest trừ trường `Id`), `Parent`, `Branch`, `Timestamp`, `Message`, `Entries` (map đường dẫn → hash object) |
| `RepositoryIndex` | `DriveGit.Core` | Staging area trong `index.json`: `Branch`, `Head` (commit lúc stage gần nhất) và `Staged` (map đường dẫn → hash). File cũ dùng key `entries` được đọc như `Staged` |
| `RepositoryStatus` | `DriveGit.Core` | Kết quả `status`: `Branch`, `Head`, cùng 3 nhóm staged (`StagedAdded/Deleted/Modified`) và 3 nhóm unstaged (`UnstagedAdded/Deleted/Modified`); property `IsClean` = tất cả rỗng |
| `SnapshotDiff` | `DriveGit.Core` | Kết quả diff cấp đường dẫn: `Added`, `Removed`, `Changed`, `UnchangedCount` |
| `SyncResult` | `DriveGit.Core` | Kết quả một chiều sync: `Uploaded` **hoặc** `Downloaded` có dữ liệu, chiều còn lại rỗng, kèm `Skipped` |
| `SyncProgress` (+ `SyncDirection`) | `DriveGit.Core` | Một file vừa được truyền: `Direction` (`Push`/`Pull`), `RelativePath`, `Current`, `Total` (vị trí trong kế hoạch truyền đã tính trước) |
| `RepositoryConfig` | `DriveGit.Core` | Cấu hình máy-local trong `config.json`: `Version`, `DefaultBranch`, `RemoteFolderId`, `RemoteFolderName`, `LocalRemotePath` (ba trường remote bị bỏ qua khi ghi nếu `null`) |
| `RemoteUrl` (+ `RemoteKind`) | `DriveGit.Core` | Remote đã parse: `Kind` (`Local`/`DriveName`/`DriveId`) + `Value`; property `CanonicalUrl` in lại dạng `local:…`, `drive:…`, `drive:id=…` |
| `RemoteEntry` | `DriveGit.Core` | Một file phía remote: `RelativePath` (`/`-separated), `Size`, `Hash` (có thể `null`) |
| `DriveListing` | `DriveGit.Drive` | Kết quả liệt kê đệ quy Drive: danh sách `RemoteEntry` + map đường dẫn → Drive file id / folder id |
| `SetupStep` | `DriveGit.Drive` | Một bước hướng dẫn Google: `Number`, `Title`, `Url` |

## 4. Giải thích từng method

### 4.1 `src/DriveGit.Core/ObjectStore.cs` — kho object theo nội dung

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `ObjectStore(objectsDirectory)` | Constructor: ghi nhớ thư mục objects, chuẩn hóa thành đường dẫn tuyệt đối một lần | Vào: thư mục → Ra: instance; không tạo thư mục |
| `ComputeHash(content)` (static) | Tính SHA-256 của mảng byte và trả hex thường 64 ký tự — đây là “địa chỉ” của object | Vào: `byte[]` → Ra: `string` hash; ném nếu `content` null |
| `Store(content)` | Lưu nội dung vào kho và trả hash. Lưu trùng nội dung là no-op nhờ tên file theo hash | Vào: `byte[]` → Ra: hash; hiệu ứng: tạo thư mục fan-out `objects/ab/` và ghi file nếu chưa có |
| `Exists(hash)` | Kiểm tra object đã tồn tại chưa (để khỏi đọc/ghi thừa) | Vào: hash → Ra: `bool` |
| `Read(hash)` | Đọc toàn bộ nội dung object theo hash | Vào: hash → Ra: `byte[]`; ném IO nếu không có file |
| `PathFor(hash)` | Map hash → đường dẫn vật lý `objects/<2 ký tự đầu>/<62 ký tự sau>` để tránh một thư mục chứa quá nhiều file | Vào: hash → Ra: đường dẫn tuyệt đối (qua `NormalizeHash` nên tự validate) |
| `NormalizeHash(hash)` (internal static) | Chuẩn hóa + kiểm tra hash: trim, về chữ thường, phải đúng 64 ký tự hex | Vào: chuỗi thô → Ra: hash sạch; ném `ArgumentException` nếu sai định dạng. Mọi đường vào kho đều qua đây nên hash hỏng sẽ lỗi sớm |

### 4.2 `src/DriveGit.Core/SnapshotService.cs` — tạo commit

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `SnapshotService(store)` | Constructor: nhận `ObjectStore` qua dependency injection thủ công, null-check ngay | Vào: store → Ra: instance |
| `Save(repositoryDirectory, message)` | Chụp **toàn bộ** working tree: lưu từng file vào object store rồi ghi commit ngay (không qua staging). Vẫn hữu ích cho snapshot nhanh nhưng lệnh `save` không còn được đăng ký ở CLI — luồng chính là `add` + `commit` | Vào: thư mục repo + message → Ra: `CommitManifest`; hiệu ứng ghi: objects, manifest, ref, index |
| `CommitStaged(repositoryDirectory, message)` | **Lõi của lệnh `commit`**: đọc `index.json`, ném lỗi nếu chưa stage gì, sắp xếp các entry staged rồi ghi commit từ đúng tập đó (file không staged không vào commit) | Vào: repo + message → Ra: `CommitManifest`; hiệu ứng ghi: manifest, ref, index (index được reset về entries vừa commit) |
| `WriteCommit(driveGitDir, branch, parent, message, entries)` (private) | Phần dùng chung của `Save`/`CommitStaged`: sinh timestamp + message mặc định, tính `Id` = SHA-256 của JSON chuẩn (parent, branch, timestamp, message, entries), ghi `commits/<id>.json`, ghi ref nhánh, ghi `index.json` mới | Vào: dữ liệu commit → Ra: `CommitManifest`; hiệu ứng ghi 3 file |
| `ReadBranch(driveGitDir)` (private static) | Đọc `HEAD`; rỗng → ném lỗi “HEAD does not contain a branch name” | Vào: thư mục `.drivegit` → Ra: tên nhánh |
| `ReadParent(driveGitDir, branch)` (private static) | Đọc ref nhánh để lấy commit cha; chưa có ref/rỗng → `null` (commit đầu tiên) | Vào: thư mục + nhánh → Ra: id hoặc `null` |
| `EnumerateWorkingFiles(root)` (internal static) | Liệt kê mọi file trong working tree (đệ quy), chuyển separator thành `/`, loại trừ toàn bộ `.drivegit/`, sắp xếp ordinal theo đường dẫn tương đối để kết quả xác định (cùng nội dung → cùng `Id`). Được `StagingService`, `StatusService`, `RestoreService` dùng chung | Vào: thư mục gốc → Ra: danh sách `(RelativePath, FullPath)` |

### 4.3 `src/DriveGit.Core/CommitManifest.cs`

Record thuần dữ liệu, **không có method tự viết** (getter, `Equals`,
`ToString` do compiler sinh). Vai trò: “hợp đồng” bất biến giữa
`SnapshotService` (ghi), `HistoryService` (đọc), `RestoreService` /
`DiffService` (tiêu thụ). Xem bảng kiểu dữ liệu ở mục 3.

### 4.4 `src/DriveGit.Core/HistoryService.cs` — đọc lịch sử

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `List(repositoryDirectory)` | Dựng lịch sử: đọc `HEAD` lấy tên nhánh, đọc ref nhánh lấy id đầu tiên, rồi lần theo `Parent` đến gốc. Có `HashSet` phát hiện vòng lặp (manifest lặp lại = dữ liệu hỏng). Chưa commit lần nào (ref rỗng) → danh sách rỗng | Vào: thư mục repo → Ra: `IReadOnlyList<CommitManifest>` mới nhất trước; chỉ đọc file |
| `ResolveId(repositoryDirectory, idPrefix)` | Cho phép người dùng gõ tiền tố ngắn (≥4 ký tự hex) thay vì id 64 ký tự: quét `commits/*.json`, lọc theo tiền tố | Vào: tiền tố → Ra: id đầy đủ; ném nếu không có ứng viên hoặc khớp nhiều ứng viên (mập mờ) |
| `Load(repositoryDirectory, commitId)` | Tiện ích công khai: nạp một manifest theo id đầy đủ từ repo | Vào: repo + id → Ra: `CommitManifest` |
| `LoadFromDriveGitDir(driveGitDir, commitId)` (internal static) | Phần lõi của `Load` (cả `List` dùng chung): chuẩn hóa id bằng `ObjectStore.NormalizeHash`, đọc `commits/<id>.json`, deserialize không phân biệt hoa thường; JSON rỗng/hỏng → ném “corrupt manifest” | Vào: thư mục `.drivegit` + id → Ra: `CommitManifest`; chỉ đọc |
| `ReadRef(driveGitDir, branch)` (private static) | Đọc file `refs/branches/<branch>`; thiếu file hoặc rỗng → `null` (tức nhánh chưa có commit) | Vào: thư mục + tên nhánh → Ra: id hoặc `null` |

### 4.5 `src/DriveGit.Core/RestoreService.cs` — khôi phục working tree (`checkout`)

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `RestoreService(store, history)` | Constructor: giữ `ObjectStore` (đọc nội dung) và `HistoryService` (nạp manifest), null-check | Vào: hai dependency → Ra: instance |
| `Restore(repositoryDirectory, commitId)` | Đưa working tree về đúng snapshot: **validate mọi đường dẫn trước khi đụng file**, xóa file không có trong manifest, ghi đè/tạo mới mọi file theo manifest từ object store, cuối cùng dọn thư mục rỗng. Cố ý **không** đổi `HEAD`, ref, `index.json` — checkout chỉ đổi file làm việc | Vào: repo + id → Ra: manifest đã khôi phục; hiệu ứng **thay đổi/xóa file thật trên đĩa** (hãy cẩn thận khi gọi) |
| `ValidateEntryPath(relativePath)` (private static) | Chống path traversal từ manifest bị sửa tay: cấm đường dẫn tuyệt đối, segment rỗng/`.`/`..`, và cấm entry đầu là `.drivegit` | Vào: một entry → Ra: void; ném `InvalidOperationException` nếu không an toàn |
| `RemoveEmptyDirectories(root)` (private static) | Sau khi xóa file thừa, xóa các thư mục rỗng còn sót (duyệt từ sâu xuống nông theo độ dài đường dẫn), bỏ qua `.drivegit/` | Vào: thư mục gốc → Ra: void; hiệu ứng: xóa thư mục rỗng |

### 4.6 `src/DriveGit.Core/DiffService.cs` — so sánh hai snapshot

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `DiffService(history)` | Constructor: giữ `HistoryService` để nạp manifest, null-check | Vào: history → Ra: instance |
| `Compare(repositoryDirectory, fromId, toId)` | Diff **cấp đường dẫn** (không diff nội dung từng dòng): nạp hai manifest, tính tập hợp `Added` (chỉ có ở `to`), `Removed` (chỉ có ở `from`), `Changed` (cùng path khác hash), đếm `Unchanged`; mọi danh sách sắp xếp ordinal | Vào: repo + hai id → Ra: `SnapshotDiff`; chỉ đọc |

### 4.7 `src/DriveGit.Core/RepositoryConfig.cs` — cấu hình riêng của máy

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `WithRemote(remote)` | Trả bản copy đã đặt remote và **xóa các trường remote còn lại** (local path, folder id, folder name loại trừ lẫn nhau) theo `remote.Kind`. Lõi của lệnh `remote add/set-url` | Vào: `RemoteUrl` → Ra: `RepositoryConfig` mới; không ghi file |
| `Load(driveGitDir)` (static) | Đọc `config.json`. Chưa có file hoặc JSON deserialize ra `null` → trả config mặc định (`version=1`, `defaultBranch=main`, các trường remote `null`) thay vì ném lỗi | Vào: thư mục `.drivegit` → Ra: `RepositoryConfig`; chỉ đọc |
| `Save(driveGitDir)` | Ghi config hiện tại xuống `config.json` (tạo thư mục nếu thiếu). Các trường remote bằng `null` sẽ bị bỏ qua khi serialize | Vào: thư mục + instance → Ra: void; ghi file |

### 4.8 `src/DriveGit.Core/RepositoryIndex.cs` — staging area

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `Load(driveGitDir)` (static) | Đọc `index.json` thành `RepositoryIndex`. Chưa có file → index rỗng (`Branch`/`Head` null, `Staged` rỗng). Đọc cả key mới `staged` lẫn key cũ `entries` (tương thích ngược), chỉ nhận value dạng chuỗi | Vào: thư mục `.drivegit` → Ra: `RepositoryIndex`; chỉ đọc |
| `Save(driveGitDir)` | Ghi `{ branch, head, staged }` xuống `index.json` | Vào: thư mục + instance ��� Ra: void; ghi file |
| `GetString(root, propertyName)` (private static) | Đọc một property chuỗi từ JSON một cách an toàn: thiếu hoặc sai kiểu → `null` | Vào: `JsonElement` gốc + tên property → Ra: `string?` |

### 4.9 `src/DriveGit.Core/StagingService.cs` — `add`

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `StagingService(store)` | Constructor: giữ `ObjectStore` để hash nội dung khi stage, null-check | Vào: store → Ra: instance |
| `Stage(repositoryDirectory, paths)` | **Lõi của lệnh `add`**: với từng path đầu vào, hash file vào object store và ghi vào staged set lấy từ index hiện tại. Đặc biệt: nếu path là chính thư mục repo (`add .`) thì **xóa staged set rồi dựng lại bằng toàn bộ working tree** — nhờ vậy file đã xóa cũng được stage (staged set = ảnh chụp working tree). Cuối cùng sắp xếp theo đường dẫn và ghi `index.json` | Vào: repo + danh sách path (rỗng → `ArgumentException`) → Ra: staged set đã sắp xếp; hiệu ứng ghi: objects + `index.json` |
| `IsRepositoryRootInput(root, input)` (private static) | Path đầu vào có phải chính thư mục repo không (so sánh đường dẫn tuyệt đối đã trim separator, case-insensitive trên Windows) | Vào: root + input → Ra: `bool` |
| `EnumerateInputFiles(root, input)` (private static) | Chuẩn hóa input thành đường dẫn tuyệt đối; chặn path nằm ngoài repo và path nằm trong `.drivegit`; file → một entry; thư mục → mọi file con (qua `EnumerateWorkingFiles`); không tồn tại → `FileNotFoundException` | Vào: root + input → Ra: danh sách `(RelativePath, FullPath)` |
| `ReadBranch(driveGitDir)` (private static) | Đọc `HEAD`, rỗng → ném lỗi | Vào: thư mục `.drivegit` → Ra: tên nhánh |

### 4.10 `src/DriveGit.Core/StatusService.cs` — `status`

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `GetStatus(repositoryDirectory)` | **Lõi của lệnh `status`**: đọc nhánh, ref HEAD, index; `committed` = entries của manifest HEAD; `working` = hash mọi file trong working tree; staged = so `committed → index.Staged`, unstaged = so `index.Staged → working` | Vào: repo → Ra: `RepositoryStatus`; chỉ đọc file/object, **không ghi gì** (chỉ hash trong bộ nhớ) |
| `Compare(from, to)` (private static) | So hai map path→hash: `Added` (có ở `to`), `Removed` (có ở `from`), `Changed` (cùng path khác hash), đều sắp xếp ordinal | Vào: hai map → Ra: ba danh sách |
| `ReadBranch(driveGitDir)` (private static) | Đọc `HEAD` | Vào: thư mục → Ra: nhánh |
| `ReadRef(driveGitDir, branch)` (private static) | Đọc ref nhánh; thiếu/rỗng → `null` | Vào: thư mục + nhánh → Ra: id hoặc `null` |

### 4.11 `src/DriveGit.Core/RemoteUrl.cs` — remote dạng URL

| Method / thành viên | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `RemoteKind` (enum) | Ba loại remote: `Local` (thư mục), `DriveName` (tên folder Drive), `DriveId` (id folder Drive) | — |
| `CanonicalUrl` (property) | In lại URL chuẩn: `local:<path>`, `drive:<name>`, `drive:id=<id>` | Ra: `string` |
| `Parse(url)` (static) | Parse `local:<path>` (đưa về full path), `drive:<name>`, `drive:id=<id>`; chấp nhận `gdrive:` như alias của `drive:`; ném `ArgumentException` nếu rỗng hoặc scheme lạ | Vào: chuỗi người dùng gõ → Ra: `RemoteUrl` |
| `FromConfig(config)` (static) | Suy ra `RemoteUrl` từ config theo thứ tự ưu tiên `LocalRemotePath` → `RemoteFolderId` → `RemoteFolderName`; không có gì → `null` | Vào: `RepositoryConfig` → Ra: `RemoteUrl?` |

### 4.12 `src/DriveGit.Core/SyncService.cs` — đồng bộ metadata qua `IRemoteStore`

Thuật toán chung: file bất biến (`objects/`, `commits/`) không bao giờ ghi đè —
đã có phía bên kia thì bỏ qua. File biến thiên (`index.json`, `refs/`, còn lại)
chỉ truyền khi nội dung khác. Thứ tự ghi luôn là objects → commits → index →
refs → còn lại, để phía nhận không bao giờ thấy ref trỏ tới object chưa có.
Metadata trên remote nằm dưới prefix `.drivegit/`; `config.json` (máy-local) và
`mirror.json` (trạng thái mirror của remote) bị loại ở cả hai chiều. Mỗi chiều
tính **kế hoạch truyền** trước rồi mới thực thi, nên `SyncProgress` báo được
`Current/Total` chính xác.

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `SyncService(remote)` | Constructor: giữ backend `IRemoteStore` đã được chọn ở tầng CLI, null-check | Vào: remote → Ra: instance |
| `PushAsync(repositoryDirectory, progress, ct)` | Đẩy `.drivegit/` lên remote: liệt kê remote thành dictionary (khoá có prefix `.drivegit/`), duyệt file local theo `WritePriority`; bất biến đã có → skip, biến thiên giống hệt → tải xuống so sánh rồi skip, còn lại gom vào danh sách upload. Sau đó upload từng file và báo `SyncProgress` sau mỗi lần | Vào: repo + `IProgress<SyncProgress>?` → Ra: `SyncResult` (Uploaded + Skipped); hiệu ứng: ghi lên remote, không đụng working tree |
| `PullAsync(repositoryDirectory, progress, ct)` | Kéo `.drivegit/` về: tạo sẵn `objects/commits/refs/branches`, chọn metadata qua `SelectMetadataEntries` (loại `config.json`/`mirror.json`), sắp xếp theo `WritePriority`; file local đã có: bất biến → skip, biến thiên → tải xuống so byte mới quyết định; phần cần ghi gom thành plan rồi mới ghi từng file + báo progress | Vào: repo + `IProgress<SyncProgress>?` → Ra: `SyncResult` (Downloaded + Skipped); hiệu ứng: ghi file trong `.drivegit/`, **không** đụng working tree — phải chạy `checkout` riêng |
| `SelectMetadataEntries(remoteEntries)` (private static) | Chọn metadata remote: ưu tiên các entry dưới `.drivegit/` (bỏ prefix khi map về đường dẫn repo); nếu chưa có entry nào như vậy thì fallback đọc layout cũ ở gốc remote | Vào: danh sách `RemoteEntry` → Ra: danh sách `(RemotePath, RelativePath)` |
| `IsLegacyMetadataPath(relativePath)` (private static) | Nhận diện layout cũ: `HEAD`, `index.json`, hoặc tiền tố `objects/`, `commits/`, `refs/` | Vào: đường dẫn → Ra: `bool` |
| `EnumerateDriveGitFiles(driveGitDir)` (private static) | Quét đệ quy một chiều push: chuyển đường dẫn sang `/`, loại `config.json` và `mirror.json`, sắp theo `WritePriority` rồi theo đường dẫn; thư mục không tồn tại → danh sách rỗng | Vào: thư mục `.drivegit` → Ra: danh sách `(RelativePath, FullPath)` |
| `IsImmutable(relativePath)` (private static) | Phân loại bất biến: tiền tố `objects/` hoặc `commits/` | Vào: đường dẫn → Ra: `bool` |
| `WritePriority(relativePath)` (private static) | Số thứ tự ghi an toàn: objects=0, commits=1, index.json=2, refs=3, khác=4 — đảm bảo ref (con trỏ “mới nhất”) luôn đi sau dữ liệu nó trỏ tới | Vào: đường dẫn → Ra: `int` 0–4 |

### 4.13 `src/DriveGit.Core/Remote/IRemoteStore.cs` — hợp đồng backend

Interface thuần (4 khai báo, không thân method): `ListAsync` liệt kê mọi file
phía remote dạng `RemoteEntry`; `UploadAsync` ghi đè một file theo đường dẫn
tương đối `/`-separated; `DownloadAsync` đọc một file, không có thì trả `null`
(thay vì ném — sync dựa vào quy ước này để phân biệt “chưa có” với “lỗi”);
`DeleteAsync` xoá một file (dùng bởi mirror để dọn file đã biến mất khỏi HEAD).
Đây là điểm duy nhất `SyncService`/`TreeMirrorService` biết về backend.

| Method | Ý nghĩa | Vào → Ra |
|---|---|---|
| `ListAsync(ct)` | Liệt kê toàn bộ file remote | Ra: `IReadOnlyList<RemoteEntry>` |
| `UploadAsync(relativePath, content, ct)` | Ghi (ghi đè) một file | Vào: đường dẫn tương đối + bytes → Ra: `Task` |
| `DownloadAsync(relativePath, ct)` | Đọc một file | Ra: `byte[]?` (`null` nếu không tồn tại) |
| `DeleteAsync(relativePath, ct)` | Xoá một file | Vào: đường dẫn tương đối → Ra: `Task`; không tồn tại thì no-op |

### 4.14 `src/DriveGit.Core/Remote/LocalFolderRemoteStore.cs` — backend thư mục local

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `LocalFolderRemoteStore(rootDirectory)` | Constructor: chuẩn hóa thư mục gốc của “remote giả” thành đường dẫn tuyệt đối | Vào: thư mục → Ra: instance |
| `ListAsync(ct)` | Quét đệ quy thư mục gốc, đọc từng file để tính `Size` + SHA-256, sắp xếp ordinal. Thư mục chưa tồn tại → danh sách rỗng (coi như remote trống) | Ra: `RemoteEntry[]`; chỉ đọc |
| `UploadAsync(relativePath, content, ct)` | Validate đường dẫn, tạo thư mục chứa, ghi đè file | Hiệu ứng: ghi file dưới thư mục gốc |
| `DownloadAsync(relativePath, ct)` | Validate, đọc file nếu có, không có trả `null` | Ra: `byte[]?` |
| `DeleteAsync(relativePath, ct)` | Validate, xoá file nếu tồn tại rồi dọn các thư mục rỗng vừa sinh ra (dừng ở thư mục gốc) | Hiệu ứng: xoá file + thư mục rỗng dưới thư mục gốc |
| `PruneEmptyDirectories(directory)` (private) | Đi ngược từ thư mục vừa xoá lên trên, xoá mọi thư mục rỗng còn lại nhưng không vượt quá thư mục gốc của remote | Vào: thư mục bắt đầu → Ra: void; hiệu ứng: xoá thư mục |
| `ToLocalPath(relativePath)` (private) | Điểm chặn an toàn duy nhất: qua `RemotePathValidator.Validate` rồi mới nối vào thư mục gốc và đổi `/` thành separator của hệ điều hành | Vào: đường dẫn tương đối → Ra: đường dẫn tuyệt đối trong remote |
| `ToRelativePath(fullPath)` (private) | Ngược lại: đường dẫn tuyệt đối → đường dẫn tương đối `/`-separated để khớp hợp đồng `IRemoteStore` | Vào: đường dẫn tuyệt đối → Ra: chuỗi tương đối |

### 4.15 `src/DriveGit.Core/Remote/RemotePathValidator.cs`

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `Validate(relativePath)` (static) | Rào chắn dùng chung cho mọi backend: cấm null (ném `ArgumentNullException`), chuỗi rỗng/toàn khoảng trắng, đường dẫn tuyệt đối, và mọi segment rỗng/`.`/`..` khi tách theo cả `/` lẫn `\`. Chặn path traversal trước khi bất kỳ backend nào đụng tới hệ file/Drive | Vào: đường dẫn → Ra: void; ném `ArgumentException` nếu không hợp lệ |

### 4.16 `src/DriveGit/Program.cs` — điểm vào CLI

Không có method tự viết: đây là **top-level statements**. `ConsoleApp.Create()`
tạo bộ máy lệnh, `app.Add(...)` đăng ký root (lambda một dòng in lời chào bằng
Spectre.Console) và 11 lệnh, cuối cùng `app.RunAsync(args)` chạy:

| Lệnh | Trỏ tới |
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

Sau commit `8da9c65` không còn alias thân thiện (`save`, `history`, `restore`,
`sync`, `update`): tên lệnh giờ trùng từ vựng Git. `SaveCommands.Save` vẫn
tồn tại trong code nhưng **không còn được đăng ký**. Muốn biết CLI có lệnh gì,
chỉ cần đọc file này.

### 4.17 `src/DriveGit/Commands/*.cs` — tầng CLI mỏng

Mẫu chung: method tĩnh nhận tham số đã được ConsoleAppFramework parse sẵn
(`CancellationToken` do framework truyền; các lệnh đồng bộ không dùng tới),
trả `int` (0 = thành công, 1 = lỗi) làm mã thoát tiến trình, và tự in thông báo
bằng Spectre.Console. Logic thật nằm hết ở Core/Drive.

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `InitCommands.Init(path)` | Khởi tạo repo: báo lỗi nếu `.drivegit/` đã tồn tại; ngược lại tạo `objects/`, `commits/`, `refs/branches/`, ghi `config.json` mặc định (qua `RepositoryConfig.Save`), `HEAD` = `main`, `index.json` = `{}`, và file ref `main` rỗng | Vào: thư mục đích (mặc định `.`) → Ra: `0/1`; hiệu ứng: tạo cây thư mục `.drivegit/` |
| `StatusCommands.Status(path)` | Kiểm tra repo, gọi `StatusService.GetStatus`; in nhánh + HEAD rút gọn; clean → “working tree clean”; ngược lại in ba nhóm “Changes to be committed” (added/modified/deleted), “Changes not staged for commit” (modified/deleted), “Untracked files” | Vào: repo → Ra: `0/1`; chỉ đọc + in |
| `StatusCommands.PrintRows(title, groups)` (private static) | In một tiêu đề nhóm và từng dòng `label: path` theo màu, bỏ qua nếu mọi nhóm rỗng | Vào: tiêu đề + các tuple (màu, nhãn, paths) → Ra: void |
| `AddCommands.Add(path, paths)` | Không có path nào → hướng dẫn và trả `1`; kiểm tra repo; tạo `ObjectStore` trỏ tới `.drivegit/objects`, gọi `StagingService.Stage`, in số entry đã staged | Vào: repo + danh sách path → Ra: `0/1` |
| `CommitCommands.Commit(message, path)` | Kiểm tra repo, gọi `SnapshotService.CommitStaged`, in id rút gọn + nhánh + số file | Vào: repo + message (`-m`, rỗng thì tự sinh) → Ra: `0/1` |
| `HistoryCommands.History(path)` | Kiểm tra repo, gọi `HistoryService.List`; chưa có commit nào → thông báo vàng gợi ý `add`/`commit` và trả `0`; ngược lại dựng bảng Spectre (Commit/Date/Message/Parent, id rút gọn 8 ký tự) | Vào: repo → Ra: `0/1`; chỉ đọc + in bảng |
| `DiffCommands.Diff(fromId, toId, path)` | Resolve cả hai id, gọi `DiffService.Compare`; không khác gì → thông báo xanh; khác → bảng Added/Removed/Changed (màu xanh/đỏ/vàng) kèm dòng tổng kết kể cả số unchanged | Vào: hai id + repo → Ra: `0/1`; chỉ đọc + in |
| `RestoreCommands.Restore(commitId, path)` | Kiểm tra repo, `ResolveId` tiền tố ≥4 ký tự → id đầy đủ, tạo store + `RestoreService` và khôi phục; in kết quả (lệnh CLI tên là `checkout`) | Vào: id/prefix + repo → Ra: `0/1`; hiệu ứng: thay đổi working tree (xem cảnh báo ở `Restore`) |
| `SaveCommands.Save(path, message)` | Code cũ của lệnh `save` (snapshot toàn working tree); vẫn biên dịch nhưng **không được đăng ký** ở `Program.cs` kể từ `8da9c65` | Vào: repo + message → Ra: `0/1`; hiệu ứng: ghi snapshot |
| `SyncCommands.Sync(path)` | **Lõi của `push`**: đọc config; có `LocalRemotePath` → `LocalFolderRemoteStore`; ngược lại tạo `DriveService`, lấy `RemoteFolderId` từ config hoặc tạo thư mục Drive theo `RemoteFolderName` (nếu có) hay tên thư mục repo, lưu id vào config, bọc `GoogleDriveRemoteStore`; chạy `SyncProgressRunner.RunAsync("push", …)` quanh `SyncService.PushAsync`, rồi `TreeMirrorService.MirrorAsync` để mirror cây HEAD và in tổng kết | Vào: repo → Ra: `0/1`; hiệu ứng: upload lên remote + mirror file dự án, có thể tạo thư mục Drive + ghi config |
| `UpdateCommands.Update(path)` | Đối xứng với push (lệnh CLI tên là `pull`): chọn backend giống hệt, chạy `SyncProgressRunner.RunAsync("pull", …)` quanh `SyncService.PullAsync`. Chỉ kéo metadata về `.drivegit/`, không tự khôi phục file làm việc | Vào: repo → Ra: `0/1`; hiệu ứng: tải xuống `.drivegit/` |
| `ConsoleProgress.Report(value)` | Cách hiển thị khi terminal không interactive: in một dòng `push|pull <path> (current/total)` mỗi file | Vào: `SyncProgress` → Ra: void; ghi stdout |
| `SyncProgressRunner.RunAsync(label, operation)` | Chọn cách hiển thị: không interactive → chạy operation với `ConsoleProgress`; interactive → dựng Spectre `Progress` một task (auto-clear), chạy operation với `SpectreProgress`, đặt task về max khi xong | Vào: nhãn + hàm nhận `IProgress<SyncProgress>` → Ra: kết quả `T` của operation |
| `SpectreProgress(task)` (ctor) | Giữ `ProgressTask` của Spectre để cập nhật thanh tiến trình | Vào: task → Ra: instance |
| `SpectreProgress.Report(value)` | Cập nhật thanh tiến trình: `MaxValue = Total`, `Value = Current`, mô tả = `push|pull` + đường dẫn đã `Markup.Escape` | Vào: `SyncProgress` → Ra: void |
| `RemoteCommands.Remote(path, verbose, subcommand, args)` | Quản lý remote duy nhất `origin`: không subcommand → liệt kê (`-v` in URL cho cả push/pull); `add <name> <url>`; `remove <name>`; `set-url <name> <url>`; subcommand lạ → lỗi. Mọi thao tác đọc/ghi `config.json` qua `RepositoryConfig` | Vào: repo + subcommand + args → Ra: `0/1`; hiệu ứng: ghi config khi add/remove/set-url |
| `RemoteCommands.ListRemote(config, verbose)` (private static) | Chưa có remote → gợi ý `remote add` và trả `1`; có → in `origin` (hoặc URL canonical hai dòng push/pull khi `-v`) | Vào: config + cờ verbose → Ra: `0/1` |
| `RemoteCommands.AddRemote(config, driveGitDir, args)` (private static) | Đòi đúng 2 args, tên phải là `origin`, remote chưa tồn tại, URL parse được → `WithRemote(...).Save` | Vào: config + thư mục + args → Ra: `0/1`; ghi config |
| `RemoteCommands.RemoveRemote(config, driveGitDir, args)` (private static) | Đòi đúng 1 arg tên `origin`, remote phải đang tồn tại → xóa cả ba trường remote rồi lưu | Vào: config + thư mục + args → Ra: `0/1`; ghi config |
| `RemoteCommands.SetRemoteUrl(config, driveGitDir, args)` (private static) | Đòi đúng 2 args, tên `origin`, remote phải đã tồn tại, URL parse được → `WithRemote(...).Save` | Vào: config + thư mục + args → Ra: `0/1`; ghi config |
| `RemoteCommands.IsOrigin(name)` (private static) | Chỉ chấp nhận tên `origin` (hiện tại một remote duy nhất); tên khác → in lỗi và `false` | Vào: tên → Ra: `bool` |
| `RemoteCommands.TryParseRemoteUrl(value, out remote)` (private static) | Bọc `RemoteUrl.Parse` bắt `ArgumentException` để in lỗi thay vì ném | Vào: chuỗi URL → Ra: `bool` + `RemoteUrl?` |
| `SetupCommands.Setup(credentialsFile, open)` | Hướng dẫn cài credentials theo thứ tự ưu tiên: (1) có `-f` thì validate + cài file đó qua `GoogleAuthService.InstallCredentialsFile`; (2) file đích đã có → báo đã sẵn sàng; (3) tự tìm `client_secret*.json` mới nhất trong Downloads để cài; (4) chưa có → tạo thư mục credentials, in 4 bước của `SetupGuide` (hoặc chạy wizard mở trình duyệt nếu `--open`), trả `1` vì chưa xong | Vào: đường dẫn file tải về + cờ mở trình duyệt → Ra: `0` nếu credentials sẵn sàng, `1` nếu chưa |
| `SetupCommands.RunOpenWizard()` (private static) | Chế độ `--open`: với từng bước trong `SetupGuide.Steps`, in tiêu đề + link, cố mở trình duyệt, chờ người dùng nhấn Enter mới sang bước tiếp; đóng stdin (EOF) thì dừng wizard | Hiệu ứng: mở trình duyệt thật, đọc bàn phím |
| `SetupCommands.TryOpenUrl(url)` (private static) | Mở URL mặc định theo hệ điều hành: Windows dùng `ProcessStartInfo` + `UseShellExecute`, macOS dùng lệnh `open`, Linux dùng `xdg-open`. Biến môi trường `DRIVEGIT_NO_BROWSER=1` → dry-run chỉ in ra và coi như thành công (cho test/CI). Mở thất bại → `false` để caller in link cho người dùng tự copy | Vào: URL → Ra: `bool` |
| `SetupCommands.PrintStep(number, text, url)` (private static) | In một dòng bước hướng dẫn kèm link bấm được `[link=…]` của Spectre.Console | Vào: số thứ tự, tiêu đề, URL → Ra: void |

Lưu ý: phần “chọn backend” bị lặp nguyên văn ở `SyncCommands` và
`UpdateCommands` — đó là đánh đổi có chủ đích của tầng CLI mỏng (mỗi lệnh tự
chứa, nhìn vào một file là hiểu toàn bộ lệnh), không phải lỗi. Khi cần đổi
chính sách chọn remote thì sửa cả hai nơi.

### 4.18 `src/DriveGit.Drive/DrivePathMapper.cs` — map thuần Drive ↔ remote entry

Class tĩnh toàn hàm thuần (không gọi mạng, không IO) nên test được bằng
property test. Hai hằng số đi kèm: `FolderMimeType`
(`application/vnd.google-apps.folder`) và `HashAppProperty` (`drivegitHash` —
key trong appProperties của file Drive để lưu SHA-256 bên cạnh file).

| Method | Ý nghĩa | Vào → Ra |
|---|---|---|
| `IsFolder(mimeType)` | Một file Drive có phải thư mục không — so khớp mime type thư mục của Google | Vào: mime type (có thể `null`) → Ra: `bool` |
| `BuildListQuery(folderId)` | Dựng câu truy vấn Drive API “file nằm trong thư mục này và chưa bị xóa”: `'<id>' in parents and trashed = false`, id đã escape | Vào: folder id → Ra: chuỗi query |
| `EscapeQueryValue(value)` | Escape giá trị đưa vào query của Drive: `\` → `\\` rồi `'` → `\'` (thứ tự quan trọng để không escape chồng) | Vào: chuỗi thô → Ra: chuỗi đã escape |
| `ToEntry(relativePath, file)` | Đổi một file Drive thành `RemoteEntry`: size lấy từ `file.Size` (thiếu → 0), hash lấy từ app property `drivegitHash` nếu có, không thì suy từ đường dẫn bằng `DeriveHash` | Vào: đường dẫn + metadata Drive → Ra: `RemoteEntry` |
| `DeriveHash(relativePath)` | Khôi phục hash mà không cần app property: path object `objects/ab/<62 hex>` → ghép 64 hex; tên commit `commits/<64 hex>.json` (dài 69 ký tự) → cắt đuôi `.json`. Mọi đường dẫn khác → `null`. Hữu ích khi file được upload bằng công cụ khác hoặc app property thất lạc | Vào: đường dẫn tương đối → Ra: hash thường hoặc `null` |
| `IsHex(value)` (private static) | Mọi ký tự đều là hex ASCII — điều kiện để `DeriveHash` tin rằng đoạn đó thật sự là hash | Vào: chuỗi → Ra: `bool` |

### 4.19 `src/DriveGit.Drive/DriveLister.cs` — liệt kê cây thư mục Drive

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `ListFolderAsync(service, folderId, ct)` | Liệt kê **một** thư mục con: vòng lặp phân trang (`PageSize=1000`, theo `nextPageToken` đến hết), chỉ lấy các trường `id, name, mimeType, size, appProperties` để tiết kiệm băng thông | Vào: dịch vụ + folder id → Ra: danh sách `DriveFile` thô của đúng một thư mục |
| `ListRecursiveAsync(service, rootFolderId, ct)` | Tiện ích rút gọn: liệt kê đệ quy toàn cây và chỉ giữ phần `Entries` (bỏ map id) | Ra: `IReadOnlyList<RemoteEntry>` đã sắp xếp |
| `ListRecursiveWithIdsAsync(service, rootFolderId, ct)` | Lõi liệt kê đệ quy theo chiều rộng (BFS bằng queue): folder thì enqueue để duyệt tiếp (chống lặp bằng `visitedFolderIds`), file thì thành `RemoteEntry` + ghi map path→id. Gốc cây được map bằng key rỗng `""`. Sắp xếp entries ordinal trước khi trả | Ra: `DriveListing` (entries + `FileIdsByPath` + `FolderIdsByPath`) — phần “bộ nhớ” giúp các lần upload/download sau khỏi liệt kê lại |

### 4.20 `src/DriveGit.Drive/DriveRemoteFolder.cs`

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `EnsureRepositoryFolderAsync(service, folderName, ct)` | Tìm-hoặc-tạo thư mục gốc của repo trên Drive: query thư mục có tên trùng (chưa xóa) trên toàn bộ Drive của người dùng, có rồi trả id đầu tiên; chưa có thì tạo thư mục mới ở cấp gốc rồi trả id. Được `push`/`pull` gọi khi config chưa có `RemoteFolderId`, sau đó id được lưu vào `config.json` nên chỉ tốn query này một lần | Vào: tên thư mục → Ra: Drive folder id; hiệu ứng: có thể tạo thư mục thật trên Drive |

### 4.21 `src/DriveGit.Drive/GoogleAuthService.cs` — xác thực OAuth desktop

Class giữ hai đường dẫn cấu hình: `CredentialsPath` (file JSON secrets tải từ
Google Cloud) và `TokenStoreFolder` (nơi cache refresh token). Mặc định cả hai
nằm trong `%LOCALAPPDATA%\DriveGit\`; `CredentialsPath` còn được ghi đè bởi biến
môi trường `DRIVEGIT_CREDENTIALS`. Hai property tĩnh `DefaultCredentialsPath` /
`DefaultTokenStoreFolder` chỉ là getter tính đường dẫn mặc định.

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `GoogleAuthService(credentialsPath, tokenStoreFolder)` | Constructor: phân giải đường dẫn theo bậc ưu tiên — tham số truyền vào > biến môi trường `DRIVEGIT_CREDENTIALS` > mặc định trong LocalApplicationData; token store tương tự (chỉ tham số > mặc định) | Vào: hai đường dẫn tùy chọn → Ra: instance |
| `InstallCredentialsFile(sourcePath)` | Validate rồi cài một file secrets tải về vào `CredentialsPath`: file không tồn tại → `FileNotFoundException`; nguồn trùng đích → no-op; parse JSON, bắt buộc là object có key `installed` hoặc `web` (định dạng client secrets của Google, sai thì `InvalidOperationException` kèm chú thích); cuối cùng tạo thư mục đích và copy ghi đè | Vào: file nguồn → Ra: void; hiệu ứng: ghi `credentials.json` ở thư mục người dùng (ngoài repo) |
| `TryInstallLatestDownloadedCredentials(downloadsFolder)` | Tự động hóa bước hay quên nhất: tìm trong Downloads (hoặc thư mục truyền vào) các file `client_secret*.json`, thử cài theo thứ tự mới sửa nhất trước, file nào hỏng/lỗi quyền thì bỏ qua thử file kế tiếp | Vào: thư mục tùy chọn → Ra: đường dẫn file đã cài, hoặc `null` nếu không có file hợp lệ nào |
| `CreateServiceAsync(ct)` | Tạo `DriveService` đã xác thực: thiếu credentials → ném lỗi hướng dẫn chạy `drivegit setup`; tạo thư mục token store, đọc secrets, gọi `GoogleWebAuthorizationBroker.AuthorizeAsync` với **scope `DriveFile` tối thiểu** (chỉ file app tạo ra) và `FileDataStore` để cache token (lần đầu mở trình duyệt đăng nhập, các lần sau dùng refresh token). Đây là method duy nhất có thể mở trình duyệt | Vào: `CancellationToken` → Ra: `DriveService` sẵn sàng gọi API |

### 4.22 `src/DriveGit.Drive/GoogleDriveRemoteStore.cs` — hiện thực `IRemoteStore` trên Drive

Remote ở đây là **một** cây thư mục Drive (gốc do `rootFolderId` chỉ định)
mirror đúng cấu trúc `.drivegit/`: thư mục con ↔ thư mục Drive, file ↔ file
Drive `application/octet-stream` kèm app property `drivegitHash`. Class giữ hai
bộ cache trong bộ nhớ — `folderIdsByPath` (khởi tạo với `""` → gốc) và
`fileIdsByPath` (lười nạp ở lần liệt kê đầu) — để upload/download không phải
liệt kê lại toàn cây mỗi lần.

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `GoogleDriveRemoteStore(service, rootFolderId)` | Constructor: null-check, ghi thư mục gốc và seed cache folder với key rỗng | Vào: DriveService + folder id → Ra: instance |
| `ListAsync(ct)` | Liệt kê đệ quy toàn cây gốc bằng `DriveLister.ListRecursiveWithIdsAsync`, nạp/kết hợp cache, trả entries (hash ưu tiên từ app property, thiếu thì suy từ path) | Ra: `RemoteEntry[]` đã sắp xếp; hiệu ứng: làm đầy cache id |
| `UploadAsync(relativePath, content, ct)` | Validate path, đảm bảo chuỗi thư mục cha tồn tại trên Drive, tìm file cùng tên đã có trong thư mục cha: có → `Files.Update`, chưa → `Files.Create` (kèm parent). Metadata gắn `drivegitHash` = SHA-256 nội dung. Upload qua media upload resumable của client, kiểm tra `Completed` mới coi là xong (ném lỗi kèm ngoại lệ upload nếu không), cuối cùng cập nhật cache file id | Hiệu ứng: tạo/cập nhật file trên Drive; ném `InvalidOperationException` khi upload không hoàn tất |
| `DownloadAsync(relativePath, ct)` | Validate, lấy cache file id (chưa có thì liệt kê toàn cây một lần), không có id → `null`; có thì `Files.Get(...).DownloadAsync` vào `MemoryStream` rồi trả byte[] | Ra: `byte[]?` |
| `DeleteAsync(relativePath, ct)` | Validate, lấy file id từ cache (chưa có → no-op), gọi `Files.Delete(fileId)` trên Drive rồi xoá id khỏi cache | Hiệu ứng: xoá file thật trên Drive |
| `EnsureFileIdsAsync(ct)` (private) | Lười nạp cache: đã có map file id thì dùng ngay, chưa thì liệt kê toàn cây và `CacheListing` | Ra: dictionary path→file id (đối tượng cache nội bộ) |
| `CacheListing(listing)` (private) | Sao chép map file id từ một lần liệt kê và gộp map folder id vào cache hiện tại (không xóa cache folder cũ) | Vào: `DriveListing` → Ra: void |
| `EnsureFolderChainAsync(parentPath, ct)` (private) | Đi từng segment của đường dẫn cha: có trong cache → dùng; chưa → liệt kê thư mục hiện tại tìm folder cùng tên; vẫn chưa → tạo folder mới dưới thư mục hiện tại. Trả id của thư mục cha sâu nhất | Vào: đường dẫn cha (có thể rỗng → trả gốc) → Ra: folder id |
| `FindExistingFileAsync(parentId, fileName, ct)` (private) | Tìm file (không phải thư mục) cùng tên trong đúng một thư mục cha — dùng để quyết định Update hay Create khi upload | Vào: parent id + tên file → Ra: file id hoặc `null` |

### 4.23 `src/DriveGit.Drive/SetupGuide.cs`

Không có method tự viết. Class tĩnh giữ property `Steps` — danh sách 4 bước
cố định của Google Cloud (tạo project → bật Drive API → cấu hình Auth
Platform/consent + test user → tạo OAuth client loại Desktop app và tải
JSON), mỗi bước là `SetupStep(Number, Title, Url)`. `SetupCommands` chỉ việc
in/mở lần lượt các URL này, nên muốn đổi nội dung hướng dẫn thì sửa đúng một
chỗ tại đây (bản mới nhất còn nhắc thêm fallback thêm mình vào Test users nếu
đăng nhập bị chặn).

### 4.24 `src/DriveGit.Core/TreeMirrorService.cs` — mirror cây HEAD lên remote

Sau khi `SyncService` đẩy metadata, remote vẫn chỉ là object đặt tên bằng hash.
Service này thêm một lớp “cho người đọc”: upload chính các file của HEAD lên
**gốc remote** với tên thật. Sổ trạng thái `path → hash` được giữ trong
`.drivegit/mirror.json` **trên remote** (hằng số `MirrorManifestPath`), nhờ vậy
lần push sau chỉ upload file đã đổi và xoá file đã biến mất. Đây là trạng thái
của remote nên `SyncService` loại `mirror.json` khỏi cả hai chiều sync. Mirror
chỉ **đọc** repo local, không sửa gì trong `.drivegit/` hay working tree.

| Method | Ý nghĩa | Vào → Ra / hiệu ứng phụ |
|---|---|---|
| `MirrorAsync(repositoryDirectory, remote, ct)` | Đọc `HEAD` → tên nhánh, đọc ref nhánh → commit id (chưa commit lần nào → trả `0`); nạp manifest HEAD bằng `HistoryService` + `ObjectStore`; đọc mirror manifest cũ từ remote; upload mọi entry mới/đổi hash; xoá các file từng mirror mà manifest không còn; cuối cùng ghi lại `mirror.json` | Vào: repo + `IRemoteStore` → Ra: số file đã upload; hiệu ứng: ghi/xoá file trên remote, không đụng working tree |
| `LoadMirrorManifestAsync(remote, ct)` (private static) | Đọc `.drivegit/mirror.json` từ remote và parse object `entries` (chỉ nhận value dạng chuỗi); chưa có file hoặc JSON không đúng cấu trúc → dictionary rỗng | Vào: remote → Ra: `IReadOnlyDictionary<string, string>`; chỉ đọc remote |

## 5. Bốn “điểm nghẽn” kiến trúc cần nhớ khi đọc code

1. **`SnapshotService.WriteCommit` là nơi duy nhất chạm cả ba tầng dữ liệu**
   (objects → manifest/ref/index). Cả `Save` (snapshot toàn bộ) lẫn
   `CommitStaged` (từ staging area) đều đi qua đây. Hiểu `WriteCommit` là
   hiểu 80% engine.
2. **`index.json` là staging area**. `StagingService` ghi nó, `StatusService`
   so ba trạng thái `HEAD ↔ index ↔ working tree`, `CommitStaged` chỉ đọc nó.
   Đây là mô hình index của Git phiên bản JSON dễ đọc.
3. **`SyncService` + `TreeMirrorService` + `IRemoteStore` là nơi duy nhất biết
   “remote”**. Mọi khác biệt local-folder vs Google Drive nằm sau interface;
   `RemoteUrl` quyết định backend nào được chọn trong `push`/`pull`. Sync lo
   metadata, mirror lo bản đọc được cho người.
4. **`config.json` là ranh giới máy-local, `mirror.json` là ranh giới remote**.
   Remote URL (`local:`, `drive:`, `drive:id=`), folder id/name và local path
   đều nằm ở `config.json`; `mirror.json` là sổ trạng thái mirror nằm trên
   remote. Cả hai bị loại trừ khi sync (so sánh chuỗi trong `SyncService`).
   Thêm cấu hình/trạng thái mới trong tương lai phải nhớ hai điểm này.

## 6. Học Git qua DriveGit: khái niệm gốc → DriveGit → cách dùng

Git thật và DriveGit dùng chung một “xương sống” ý tưởng: dữ liệu được định
danh bằng hash của nội dung, một commit trỏ tới trạng thái của cây thư mục và
commit cha, nhánh chỉ là một con trỏ (ref) có thể di chuyển, có staging area
giữa working tree và commit, và remote là nơi chứa các object + ref. DriveGit
giữ đúng các ý tưởng đó nhưng đơn giản hóa có chủ đích để đọc hết được trong
một buổi — bảng dưới đây chỉ rõ chỗ nào giống, chỗ nào **khác** để tránh học
sai khi đối chiếu với Git thật.

### 6.1 Đối chiếu từng khái niệm

| Khái niệm | Git thật | DriveGit | Bài học / điểm khác |
|---|---|---|---|
| Working tree | Thư mục làm việc chứa file người dùng sửa | Thư mục repo (mọi thứ trừ `.drivegit/`) | Giống nhau. `SnapshotService.EnumerateWorkingFiles` chính là bước “nhìn working tree” của Git |
| Object database | `.git/objects`: blob (nội dung file), tree (cấu trúc thư mục), commit, tag; nén zlib; định danh bằng SHA-1 của header + nội dung | `.drivegit/objects/<2 ký tự>/<62 ký tự>`: chỉ chứa blob nội dung thô, không nén, không header Git; định danh bằng SHA-256 của nội dung (`ObjectStore.ComputeHash`/`Store`) | Học được ý tưởng cốt lõi “nội dung là địa chỉ”. Khác: không có tree/tag object, không nén |
| Commit | Một object chứa: hash của tree, danh sách parent, author/committer, timestamp, message — tạo thành đồ thị DAG | `commits/<id>.json`: chứa `parent`, `branch`, `timestamp`, `message`, `entries` (map đường dẫn → hash blob); `Id` = SHA-256 của chính JSON đó trừ trường `Id` (`SnapshotService.WriteCommit`) | Học được “commit = snapshot + con trỏ tới cha”. Khác: chỉ một parent (chưa merge), không có author |
| Blob vs tree | Blob chứa nội dung một file; tree chứa danh sách (tên, loại, hash) của một thư mục | Một `entries` phẳng: đường dẫn đầy đủ → hash blob. Không có đối tượng tree riêng | Đơn giản hóa đánh đổi: diff/restore dễ hơn nhiều, đổi lại không có snapshot thư mục độc lập được |
| Ref & branch | `refs/heads/*` là file chứa commit hash; branch là ref di chuyển được; `HEAD` là symbolic-ref trỏ tới nhánh hiện tại (hoặc detached khi trỏ thẳng commit) | `refs/branches/main` chứa id mới nhất; `HEAD` chứa tên nhánh (`main`); mỗi lần commit lại cập nhật ref (`SnapshotService.WriteCommit`, `HistoryService.ReadRef`) | Học được câu thần chú “branch chỉ là một file chứa hash”. Khác thực tế: mới có `main`; cơ chế đọc tên nhánh từ `HEAD` đã sẵn sàng cho nhiều nhánh |
| Index / staging area | `.git/index` nhị phân giữ danh sách file **đã stage** (kèm stat, các stage cho conflict); `git add` chọn lọc từng file vào đây rồi `git commit` mới ghi commit | `index.json` = `{ branch, head, staged }` với `staged` là map đường dẫn → hash (`RepositoryIndex`). `add .` thay toàn bộ staged set bằng working tree hiện tại (kể cả file đã xoá); `commit` chỉ chụp các entry staged | **Giống mô hình Git** (add → commit tách rời), khác định dạng: JSON thay vì binary, không lưu stat, không có các stage conflict (chưa merge) |
| `status` | So HEAD ↔ index ↔ working tree, hiển thị staged/unstaged/untracked | `StatusService.GetStatus` làm đúng ba phép so đó, in ba nhóm như Git | Rất gần Git về ý tưởng; khác là chưa có ignore rules nên file rác hiện thành “untracked” |
| Lịch sử / log | `git log` duyệt DAG từ `HEAD`, hiển thị message, author, diffstat | `log` đi từ ref nhánh lần theo `Parent` — tuyến tính, mới nhất trước (`HistoryService.List`); nhận id rút gọn ≥4 ký tự như short hash của Git (`ResolveId`) | Học được cách lịch sử là một chuỗi con trỏ `parent`. Khác: chưa có đồ thị rẽ nhánh/merge base |
| Checkout / restore | `git checkout`/`git restore` ghi file từ một commit ra working tree; có thể làm mất thay đổi chưa commit | `checkout <id-hoặc-prefix>`: xóa file không có trong snapshot, ghi lại file từ object store, dọn thư mục rỗng; không đổi `HEAD`/ref/index (`RestoreService.Restore`) | Tương đương tinh thần `git checkout <commit> -- .` cộng dọn file thừa. **Nguy hiểm như thật**: file chưa commit sẽ bị xóa |
| Diff | So hai cây/commit, hiển thị diff nội dung theo từng dòng | `diff <from> <to>` chỉ so cấp đường dẫn: Added / Removed / Changed (khác hash) / Unchanged (`DiffService.Compare`) | Học được ý tưởng so manifest. Khác: không diff nội dung từng dòng |
| Remote, push, pull | Remote là một repo Git khác; fetch/pull/push truyền object + ref qua giao thức Git; `clone` tạo bản sao repo mới | Remote là **một thư mục mirror** (local hoặc folder Google Drive) đứng sau `IRemoteStore`: metadata nằm dưới `.drivegit/`, còn cây HEAD được mirror ở gốc bằng tên thật (`TreeMirrorService`); khai báo bằng `remote add origin local:<path>` / `drive:<name>` / `drive:id=<id>` (`RemoteUrl`); `push` = sync metadata (refs ghi cuối) + mirror HEAD, `pull` = pull **chỉ metadata** rồi phải `checkout` riêng; chưa có `clone` — máy mới làm bằng `init` → `remote add` → `pull` → `checkout` | Học được vì sao phải ghi refs sau cùng (bên nhận không thấy ref trỏ tới object chưa có), và vì sao tách “dữ liệu máy đọc” (metadata) khỏi “dữ liệu người đọc” (mirror). Khác: không có giao thức Git, không truyền qua mạng theo kiểu packfile |
| `.gitignore` | Mẫu loại trừ file khỏi index/status để không commit file rác/nhạy cảm | **Chưa có cơ chế ignore**: `add`/`save` quét mọi file ngoài `.drivegit/` — kể cả `credentials.json` lỡ để trong repo. Vì vậy credentials bắt buộc nằm ngoài repo (`%LOCALAPPDATA%\DriveGit\`) | Hạn chế hiện tại phải biết: tuyệt đối không để secret trong working tree |
| Merge, tag, rebase, stash… | Các thao tác thao túng đồ thị commit | Chưa có | Nằm ngoài phạm vi hiện tại; nền `parent` + ref + index đã có để mở rộng sau này |

### 6.2 Cách dùng hằng ngày (và nó tương ứng lệnh Git nào)

```powershell
# --- máy hiện tại ---
drivegit init                      # ≈ git init: tạo .drivegit/
drivegit remote add origin drive:my-project   # ≈ git remote add origin <url>
# ... sửa code ...
drivegit status                    # ≈ git status
drivegit add .                     # ≈ git add -A (add <file|dir> được chọn lọc)
drivegit commit -m "add login"      # ≈ git commit -m "..." (chỉ commit phần đã staged)
drivegit log                       # ≈ git log --oneline
drivegit diff <id-cu> <id-moi>      # ≈ git diff <id-cu> <id-moi> (chỉ cấp file)
drivegit checkout <id-prefix>      # ≈ quay working tree về snapshot đó (xóa file thừa!)
drivegit push                      # ≈ git push: upload .drivegit/ lên remote (refs sau cùng) + mirror cây HEAD

# --- máy mới ---
drivegit init                      # (chưa có clone)
drivegit remote add origin drive:my-project
drivegit pull                      # ≈ git pull phần metadata: tải .drivegit/ về
drivegit checkout <id-prefix>      # ghi file thật ra working tree từ objects
```

Ba khác biệt khi học cách dùng phải thuộc lòng:

1. **Không có ignore và không có nhánh phụ** — DriveGit không có `.gitignore`
   và chỉ làm việc trên `main`; mọi file trong working tree đều bị `add .`
   cuốn vào.
2. **`checkout` xóa thật** — file chưa commit không có đường lui khi checkout.
   Tương tự Git nhưng không có `stash`/`reflog` để cứu.
3. **`pull` không đụng file làm việc** — nó chỉ tải metadata về `.drivegit/`;
   muốn thấy file thật phải `checkout` thêm. Đây chính là lý do pull an toàn
   hơn `git pull` (không tự merge vào working tree).

### 6.3 Lộ trình đọc code để học Git

Đi đúng thứ tự này sẽ thấy từng khái niệm Git xuất hiện:

1. `ObjectStore.ComputeHash` → `Store` — object database và hàm băm nội dung.
2. `RepositoryIndex` → `StagingService.Stage` — staging area và `git add`.
3. `SnapshotService.CommitStaged` → `WriteCommit` (đọc kèm `ReadParent`) — commit chỉ chụp index, rồi cập nhật ref + index.
4. `StatusService.GetStatus` → `Compare` — so ba trạng thái HEAD/index/working tree.
5. `HistoryService.List` → `ResolveId` → `LoadFromDriveGitDir` — lịch sử là chuỗi `parent`, id rút gọn.
6. `DiffService.Compare` — diff thật ra chỉ là so hai manifest.
7. `RestoreService.Restore` (+ `ValidateEntryPath`) — checkout và rào chắn an toàn đường dẫn.
8. `RemoteUrl.Parse`/`FromConfig` → `RemoteCommands.Remote` → `SyncService.PushAsync`/`PullAsync` + `WritePriority` — remote là URL trong config, sync ghi objects trước refs sau, progress chạy qua `IProgress<SyncProgress>`.
9. `TreeMirrorService.MirrorAsync` → `IRemoteStore` → `LocalFolderRemoteStore` → `GoogleDriveRemoteStore` — remote là một interface, không phải một giao thức; mirror HEAD lên remote để con người đọc được.

Thực hành tự kiểm chứng nhanh: sửa một file rồi chạy `drivegit status`; `add`
riêng một file, `status` lại để thấy nó chuyển nhóm; `commit` rồi mở
`.drivegit/commits/<id>.json` và `refs/branches/main` ra xem bằng mắt; `add` và
`commit` lại cùng nội dung để tự thấy deduplication (đếm file trong
`objects/`); thử `checkout` về prefix id 4 ký tự.

## 7. Liên quan

- Lịch sử theo commit (ý tưởng đằng sau từng thay đổi): [`Read the Code`](../read-the-code/)
- Hướng dẫn sử dụng cho người dùng cuối: [`User Guide`](../guide/)
- Kế hoạch gốc Phase 1 / Phase 2: [2026-12-05-drivegit.md](https://github.com/magnumopus161/DriveGit/blob/main/docs/superpowers/plans/2026-12-05-drivegit.md),
  [2026-12-06-drivegit-phase2.md](https://github.com/magnumopus161/DriveGit/blob/main/docs/superpowers/plans/2026-12-06-drivegit-phase2.md)
