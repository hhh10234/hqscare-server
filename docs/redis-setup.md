# Cài đặt Redis cho môi trường dev và test

> Dành cho: thành viên nhóm chạy backend HQSCare trên Windows.
> Vì sao bắt buộc: [ADR-018](../.sdd/rfcs/ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md) — khoá đăng nhập sai và
> thu hồi refresh token lưu trong Redis. **Không có Redis thì API không khởi động**, và integration test không chạy được.

Chọn **một** trong hai cách. Cách 1 được khuyến nghị.

---

## Cách 1 — Docker Desktop (khuyến nghị)

### Yêu cầu

- Docker Desktop đã cài và **đang chạy** (biểu tượng cá voi ở khay hệ thống không còn hiện "starting").
- Kiểm tra trong PowerShell:

  ```powershell
  docker version
  ```

  Có cả phần `Client` lẫn `Server` là được. Chỉ có `Client` → Docker Desktop chưa chạy.

### Tạo container (làm một lần)

```powershell
docker run -d `
  --name hqscare-redis `
  -p 127.0.0.1:6379:6379 `
  -v hqscare-redis-data:/data `
  --restart unless-stopped `
  redis:7-alpine `
  redis-server --appendonly yes
```

| Tham số | Ý nghĩa |
| --- | --- |
| `-p 127.0.0.1:6379:6379` | Chỉ mở cho **chính máy mình**. Redis dev không có mật khẩu — **không** dùng `-p 6379:6379`, vì như vậy mọi máy cùng wifi (wifi trường, quán cà phê) đều đọc/ghi được Redis của bạn |
| `-v hqscare-redis-data:/data` | Lưu dữ liệu ra volume, xoá container không mất dữ liệu |
| `--restart unless-stopped` | Tự bật lại khi Docker Desktop khởi động |
| `--appendonly yes` | Ghi dữ liệu xuống đĩa. Tắt Redis rồi bật lại vẫn còn trạng thái khoá và mốc thu hồi token — giống production (ADR-018 › Rủi ro) |

### Kiểm tra

```powershell
docker exec -it hqscare-redis redis-cli ping
```

Kết quả phải là `PONG`.

### Dùng hằng ngày

| Việc | Lệnh |
| --- | --- |
| Bật (nếu đã tắt) | `docker start hqscare-redis` |
| Tắt | `docker stop hqscare-redis` |
| Xem trạng thái | `docker ps --filter name=hqscare-redis` |
| Mở `redis-cli` | `docker exec -it hqscare-redis redis-cli` |
| Xoá hẳn (cả dữ liệu) | `docker rm -f hqscare-redis; docker volume rm hqscare-redis-data` |

---

## Cách 2 — WSL (Ubuntu) nếu không dùng được Docker

```powershell
wsl --install -d Ubuntu      # bỏ qua nếu đã có Ubuntu trong WSL; cần khởi động lại máy lần đầu
```

Trong cửa sổ Ubuntu:

```bash
sudo apt update
sudo apt install -y redis-server
sudo sed -i 's/^appendonly no/appendonly yes/' /etc/redis/redis.conf
sudo service redis-server start
redis-cli ping               # phải ra PONG
```

- WSL2 tự chuyển `localhost:6379` từ Windows vào Ubuntu, nên API trên Windows kết nối được bình thường.
- Mặc định Redis trong Ubuntu chỉ nghe trên `127.0.0.1` — giữ nguyên, không sửa `bind`.
- **Mỗi lần khởi động lại máy** phải mở Ubuntu và chạy lại `sudo service redis-server start`.

---

## Kết nối API với Redis

API đọc chuỗi kết nối `ConnectionStrings:Redis`. Redis dev không mật khẩu, chuỗi là:

```text
localhost:6379
```

- Giá trị này đặt trong `src/Api/appsettings.Development.json` (không phải bí mật — chỉ dùng cho máy local).
- Máy bạn dùng cổng hoặc host khác → ghi đè bằng User Secrets, **không sửa file commit**:

  ```powershell
  dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6380" --project src/Api
  ```

- **Production:** đặt qua biến môi trường `ConnectionStrings__Redis`, Redis phải có mật khẩu và TLS, ví dụ
  `redis.example.com:6380,password=...,ssl=true`. Không bao giờ commit chuỗi này.

### Kiểm tra API

```powershell
dotnet run --project src/Api
```

- Chạy được, mở `/swagger` bình thường → xong.
- API dừng ngay khi khởi động với lỗi kết nối Redis → Redis chưa chạy. Xem mục **Sự cố thường gặp**.

---

## Xem và gỡ trạng thái khoá khi dev

Mọi key có tiền tố `hqscare:{Environment}` (dev là `hqscare:Development`). Email **không** nằm trong key
mà được thay bằng SHA-256 của email (viết thường, bỏ khoảng trắng hai đầu), dạng hex chữ HOA.

Tính mã hash của một email:

```powershell
$email = "user@example.com".Trim().ToLowerInvariant()
$bytes = [Text.Encoding]::UTF8.GetBytes($email)
$hash  = -join ([Security.Cryptography.SHA256]::Create().ComputeHash($bytes) | ForEach-Object { $_.ToString("X2") })
$hash
```

Trong `redis-cli`:

| Việc | Lệnh |
| --- | --- |
| Liệt kê key xác thực | `SCAN 0 MATCH hqscare:Development:auth:* COUNT 100` |
| Xem còn khoá bao lâu (giây) | `TTL hqscare:Development:auth:lockout:<hash>` |
| Gỡ khoá một email khi đang test tay | `DEL hqscare:Development:auth:lockout:<hash> hqscare:Development:auth:login-fail:<hash>` |

> Không dùng `FLUSHALL` nếu đang chạy integration test song song — nó xoá cả key của test đang chạy.

---

## Integration test

- Cần Redis chạy **trước** khi `dotnet test`. Test tự đặt tiền tố key riêng cho mỗi lần chạy nên không đụng
  dữ liệu dev; mọi key đều có TTL nên tự biến mất.
- Test đỏ hàng loạt với lỗi kết nối Redis → kiểm tra `docker ps` trước khi tìm lỗi trong code.

---

## Sự cố thường gặp

| Triệu chứng | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| `It was not possible to connect to the redis server(s)` | Redis chưa chạy | `docker start hqscare-redis`, rồi `redis-cli ping` |
| `docker: error during connect` | Docker Desktop chưa chạy | Mở Docker Desktop, đợi hết "starting" |
| `Bind for 127.0.0.1:6379 failed: port is already allocated` | Cổng 6379 đang bị chương trình khác dùng | `Get-NetTCPConnection -LocalPort 6379` xem tiến trình; hoặc đổi cổng `-p 127.0.0.1:6380:6379` và đặt User Secrets `localhost:6380` |
| `Conflict. The container name "/hqscare-redis" is already in use` | Đã tạo container trước đó | Dùng `docker start hqscare-redis` thay vì `docker run` |
| Đăng nhập đúng mật khẩu vẫn bị 403 `User.AccountLockedTemporarily` khi test tay | Email đang bị khoá do thử sai trước đó | Đợi hết TTL hoặc gỡ khoá theo mục trên |
| WSL: API không kết nối được sau khi khởi động lại máy | Redis trong Ubuntu chưa được bật lại | Mở Ubuntu, `sudo service redis-server start` |
