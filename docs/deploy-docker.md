# Deploy HQSCare lên một VPS bằng Docker Compose

> Dành cho: người deploy và vận hành hệ thống cho khách hàng.
> File cấu hình: [`deploy/`](../deploy/). Image API: [`Dockerfile`](../Dockerfile).

Một máy chạy tất cả: Caddy (HTTPS tự động, file tĩnh Angular) → API .NET, cùng SQL Server Express và Redis.
SQL Server và Redis nằm trong mạng Docker nội bộ, không mở port ra ngoài.

```
Internet ──443──▶ web (Caddy, 172.28.0.10) ──/api/*──▶ api:8080 ──▶ sqlserver:1433
                       │                                   └──────▶ redis:6379
                       └── còn lại: file tĩnh Angular (/srv)
```

Chỉ cần **một tên miền**: bản build production của FE gọi API cùng origin (`apiBaseUrl: ''`), và mọi route BE
bắt đầu bằng `/api/`.

## 0. Cần chuẩn bị

| Thứ cần có | Ghi chú |
| --- | --- |
| VPS Ubuntu 24.04, **CPU x86-64**, 2 vCPU, 4 GB RAM, 60 GB SSD | Image SQL Server không chạy trên ARM |
| Tên miền | Bản ghi `A` trỏ về IP VPS |
| Tài khoản SMTP (Brevo, Amazon SES…) | Thiếu `SMTP_HOST` thì API không khởi động |
| Nơi lưu backup ngoài VPS (Backblaze B2, Cloudflare R2, Google Drive) | Dùng qua rclone |
| License key AutoMapper (ADR-002) | Không có thì API vẫn chạy, log có cảnh báo |
| Dockerfile của frontend trong repo `code_fe` | Xem mục 9 |

## 1. Cài đặt VPS (chạy bằng root, một lần)

```bash
adduser deploy && usermod -aG sudo deploy
mkdir -p /home/deploy/.ssh && cp ~/.ssh/authorized_keys /home/deploy/.ssh/ && chown -R deploy:deploy /home/deploy/.ssh

# Chỉ đăng nhập SSH bằng key, không cho root đăng nhập
sed -i 's/^#\?PasswordAuthentication.*/PasswordAuthentication no/; s/^#\?PermitRootLogin.*/PermitRootLogin no/' /etc/ssh/sshd_config
systemctl restart ssh

ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443/tcp && ufw allow 443/udp && ufw enable

apt update && apt -y upgrade && apt -y install unattended-upgrades git rclone
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab

curl -fsSL https://get.docker.com | sh
usermod -aG docker deploy

# Giới hạn log container, nếu không ổ đĩa đầy dần
cat > /etc/docker/daemon.json <<'EOF'
{ "log-driver": "json-file", "log-opts": { "max-size": "20m", "max-file": "5" } }
EOF
systemctl restart docker
```

Mở terminal mới, thử `ssh deploy@<IP>` được rồi mới đóng phiên root.

> ⚠️ Port Docker publish **đi vòng qua UFW**. Không bao giờ thêm `ports:` cho `sqlserver` hay `redis`.

## 2. Lấy code

Mỗi repo một deploy key chỉ đọc (GitHub không cho một key dùng cho hai repo). Từ đây trở đi chạy bằng user `deploy`.

```bash
sudo mkdir -p /opt/hqscare && sudo chown deploy:deploy /opt/hqscare
ssh-keygen -t ed25519 -f ~/.ssh/hqscare_be -N ""
ssh-keygen -t ed25519 -f ~/.ssh/hqscare_fe -N ""
cat ~/.ssh/hqscare_be.pub   # GitHub → repo BE → Settings → Deploy keys
cat ~/.ssh/hqscare_fe.pub   # tương tự cho repo FE

cat >> ~/.ssh/config <<'EOF'
Host github-be
  HostName github.com
  IdentityFile ~/.ssh/hqscare_be
Host github-fe
  HostName github.com
  IdentityFile ~/.ssh/hqscare_fe
EOF

cd /opt/hqscare
git clone git@github-be:<owner>/<repo-be>.git code_be
git clone git@github-fe:<owner>/<repo-fe>.git code_fe
```

Hai repo **phải nằm cạnh nhau** (`/opt/hqscare/code_be`, `/opt/hqscare/code_fe`): compose build FE từ `../../code_fe`
và ghi backup vào `/opt/hqscare/backups`. Nên checkout theo tag phát hành để biết chính xác bản nào đang chạy.

## 3. Tạo `.env`

Secret được sinh ngay trên server. Giá trị trong `$(...)` được tính lúc chạy nên không bị lưu vào lịch sử lệnh.

```bash
cd /opt/hqscare/code_be/deploy
r() { openssl rand -base64 24 | tr -d '/+='; }
cat > .env <<EOF
DOMAIN=app.tenmien.vn
SA_PASSWORD=Aa1$(r)
APP_DB_PASSWORD=Aa1$(r)
REDIS_PASSWORD=$(openssl rand -hex 32)
JWT_KEY=$(openssl rand -base64 32)
SEED_ADMIN_EMAIL=admin@khachhang.vn
SEED_ADMIN_PASSWORD=Aa1@$(openssl rand -base64 18 | tr -d '/+=')
AUTOMAPPER_LICENSE_KEY=
SMTP_HOST=
SMTP_PORT=587
SMTP_ENABLE_SSL=true
SMTP_USER=
SMTP_PASSWORD=
SMTP_SENDER_EMAIL=no-reply@tenmien.vn
SMTP_SENDER_NAME=HQSCare
BACKUP_REMOTE=offsite:hqscare-backups
BACKUP_RETENTION_DAYS=14
EOF
chmod 600 .env
nano .env    # điền email admin, AutoMapper key, SMTP
```

Ý nghĩa từng khoá xem [`deploy/.env.example`](../deploy/.env.example).
- `.env` bị git bỏ qua. **Lưu một bản vào trình quản lý mật khẩu**: mất `JWT_KEY` thì mọi phiên đăng nhập mất hiệu lực, mất
  `SA_PASSWORD` thì không quản trị được DB.
- Không dùng lại khoá của môi trường dev.
- Mật khẩu admin seed phải đạt chính sách mật khẩu đăng ký; không đạt thì API dừng và báo lỗi.

## 4. Khởi động lần đầu

```bash
cd /opt/hqscare/code_be/deploy
docker compose up -d --wait sqlserver redis   # lần đầu kéo image SQL Server khoảng 1.5 GB
./init-db.sh                                  # tạo DB HQSCare + login hqscare_app (db_owner); chạy lại được
docker compose up -d --build                  # build api + web, rồi chạy tất cả
docker compose logs -f api
```

Log khởi động tốt có:
- `Default Admin account seeded successfully: adm***@...` (chỉ ở lần đầu)
- `Audit IP retention cycle completed. Startup True ...`

Các dòng sau là **bình thường**:
- Cảnh báo EF Core về global query filter và sentinel value: cảnh báo của model hiện tại, không phải lỗi deploy.
- Cảnh báo license AutoMapper khi `AUTOMAPPER_LICENSE_KEY` để trống.
- Không có dòng `Now listening on`, vì `appsettings.json` hạ log `Microsoft.*` xuống Warning.

Cảnh báo `Storing keys in a directory '/home/app/.aspnet/DataProtection-Keys'...` và `No XML encryptor configured`
cho biết cần kiểm tra độ bền hoặc mã hóa key ring. DevOps xác minh các điều kiện ở mục Data Protection trước khi
xác nhận triển khai.

Nếu API dừng, dòng lỗi nêu **tên khoá cấu hình** sai hoặc thiếu (ví dụ `Configuration 'Smtp:Host' is required.`).
Sửa `.env` rồi chạy lại `docker compose up -d`.

### Data Protection cho lời mời nhân công và bản xem trước phân bổ

Backend đăng ký ASP.NET Core Data Protection. Worker Portal bảo vệ nội dung lời mời bằng purpose riêng theo task và
generation. FE-02 dùng purpose khác để bảo vệ bản xem trước phân bổ. Khóa ký JWT phục vụ xác thực và có vòng đời riêng.

Trước khi mở phục vụ, DevOps xác minh key ring tồn tại ngoài filesystem tạm của container, dùng chung giữa các replica
của đúng một môi trường và được mã hóa khi lưu. Giữ định danh ứng dụng nhất quán giữa replica và tách môi trường.
Giới hạn đọc/ghi vào định danh dịch vụ thực sự cần; giữ các khóa cần thiết cho ciphertext còn hiệu lực trong cả quá
trình xoay vòng. DBA/DevOps xác nhận bản sao lưu và thử khôi phục cặp key ring và vật liệu giải mã bằng cơ chế đã duyệt.
Bằng chứng chỉ ghi định danh môi trường, thời điểm, instance và kết quả, không ghi khóa hoặc lời mời.

Sai đường dẫn bền, thiếu mã hóa hoặc mất khóa giải mã là sự cố vận hành. Khi không thể giải mã lời mời đã lưu,
GET trả `503 WorkerPortal.SecurityStateUnavailable` và không phát sinh liên kết khác. Sau khi khôi phục key ring,
DevOps phối hợp chủ trì bảo mật kiểm đọc lời mời có kiểm soát từ các replica và kiểm bản xem trước phân bổ FE-02.
Các bước trên là điều kiện xác nhận vận hành. Mã đăng ký `AddDataProtection()` và tài liệu này chưa chứng nhận
key ring triển khai đáp ứng các điều kiện. Xem [runbook khôi phục Worker Portal](worker-portal-restore-fence.md).

## 5. Kiểm tra sau deploy

1. Mở `https://app.tenmien.vn`: có ổ khoá, hiện trang đăng nhập.
2. Đăng nhập bằng admin seed, **đổi mật khẩu ngay**.
3. Thử quên mật khẩu với một email thật để kiểm tra SMTP. Không nhận được mail thì xem `docker compose logs api | grep -i smtp`.
4. Vào một trang con rồi F5: không được 404.
5. Từ máy ngoài: `nc -zv <IP> 1433` và `nc -zv <IP> 6379` phải **thất bại**.
6. `docker compose restart api`, đăng nhập lại được, dữ liệu còn nguyên.

## 6. Backup

[`deploy/backup.sh`](../deploy/backup.sh) làm lần lượt:
1. `BACKUP ... WITH CHECKSUM` vào trong volume của SQL Server.
2. `RESTORE VERIFYONLY`.
3. Chép file ra `/opt/hqscare/backups` và gzip (SQL Express không hỗ trợ nén backup).
4. Đẩy lên `BACKUP_REMOTE` bằng rclone.
5. Xoá bản cục bộ cũ hơn `BACKUP_RETENTION_DAYS` ngày.

User nào trong nhóm `docker` cũng chạy được script này, không cần root.

```bash
rclone config                      # tạo remote tên "offsite" (B2, R2, Google Drive…)
/opt/hqscare/code_be/deploy/backup.sh
crontab -e                         # thêm dòng sau: 2 giờ sáng mỗi ngày
0 2 * * * /opt/hqscare/code_be/deploy/backup.sh >> /opt/hqscare/backup.log 2>&1
```

> Backup ghi vào trong volume rồi mới chép ra, không ghi thẳng vào thư mục host. Trên Docker Desktop, SQL Server
> không đổi được kích thước file trên bind mount (OS error 31). Ghi vào volume rồi chép ra thì chạy được ở mọi nơi.

## 7. Khôi phục

Thử khôi phục **ít nhất một lần** sau khi đặt lịch backup. Dưới đây là khôi phục đè lên DB đang chạy. Muốn chỉ thử
thì đổi tên DB đích, ví dụ `HQSCare_RestoreTest`, kèm `MOVE` như bên dưới, rồi `DROP DATABASE` sau khi kiểm tra.

```bash
cd /opt/hqscare/code_be/deploy
set -a; . ./.env; set +a
export SQLCMDPASSWORD="$SA_PASSWORD"
BAK=HQSCare_YYYYMMDDTHHMMSSZ.bak              # tên bản cần khôi phục

docker compose stop api web                   # chặn mọi truy cập trước khi mở dữ liệu khôi phục (ADR-022)
gunzip -k -c ../../backups/$BAK.gz > ../../backups/$BAK
docker compose cp ../../backups/$BAK sqlserver:/var/opt/mssql/backups/$BAK
docker compose exec -T -u 0 sqlserver chown mssql:mssql /var/opt/mssql/backups/$BAK
docker compose exec -T -e SQLCMDPASSWORD sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -Q \
  "ALTER DATABASE [HQSCare] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
   RESTORE DATABASE [HQSCare] FROM DISK = N'/var/opt/mssql/backups/$BAK' WITH REPLACE, CHECKSUM, RECOVERY;
   ALTER DATABASE [HQSCare] SET MULTI_USER;"
./init-db.sh                                  # gắn lại user hqscare_app với login trên server này
docker compose up -d api
docker compose logs api | grep "Audit IP retention"   # phải có "Startup True ... Backlog False"
docker compose up -d web
docker compose exec -T sqlserver rm -f /var/opt/mssql/backups/$BAK; rm -f ../../backups/$BAK
```

- **Purge-before-use (ADR-022):** khi khởi động, API dọn IP audit quá 30 ngày **trước khi** nhận request. Vì vậy chỉ mở
  lại `web` sau khi log có `Startup True ... Backlog False`.
- Trong lúc đó, không cho công cụ nào khác (BI, export, người truy vấn trực tiếp) đọc DB vừa khôi phục. Quy trình đầy đủ
  ở [audit-ip-retention-runbook.md](audit-ip-retention-runbook.md#restore-purge-before-use).
- Khôi phục từ máy khác: login `hqscare_app` trên server mới có SID khác, nên `init-db.sh` phải chạy lại sau khi khôi
  phục, như ở bước trên.

## 8. Cập nhật và quay lại bản cũ

```bash
cd /opt/hqscare/code_be/deploy
./backup.sh                                   # luôn backup trước: API tự migrate khi khởi động
git -C .. fetch --tags && git -C .. checkout <tag-moi>
git -C ../../code_fe fetch --tags && git -C ../../code_fe checkout <tag-moi>
docker compose build
docker compose up -d
docker compose logs -f api
docker image prune -f
```

**Quay lại bản cũ:** checkout tag cũ ở cả hai repo, rồi `docker compose build && docker compose up -d`. Nếu bản mới đã
chạy migration thì phải khôi phục DB từ bản backup vừa tạo (mục 7), vì migration không tự quay ngược.

## 9. Frontend (repo `code_fe`)

Service `web` build từ `../../code_fe/Dockerfile`. Image đó phải:
- dựa trên `caddy:2-alpine`;
- chứa bản build production của Angular tại `/srv`.

Caddyfile được mount từ `deploy/Caddyfile`. Ví dụ:

```dockerfile
FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

FROM caddy:2-alpine
COPY --from=build /app/dist/hqscare-web/browser /srv
```

Chưa có file này thì vẫn chạy được phần backend: `docker compose up -d sqlserver redis api`.

## 10. Vận hành hằng ngày

| Việc | Lệnh |
| --- | --- |
| Trạng thái container | `docker compose ps` |
| Log trực tiếp | `docker compose logs -f api` |
| Tìm lỗi theo `traceId` khách gửi | `docker compose exec api grep -h "<traceId>" /app/logs/*.log` |
| Tài nguyên | `docker stats`, `df -h` |
| Dung lượng DB (Express giới hạn 50 GB mỗi DB; trước đó chạy `set -a; . ./.env; set +a; export SQLCMDPASSWORD="$SA_PASSWORD"`) | `docker compose exec -T -e SQLCMDPASSWORD sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -d HQSCare -Q "EXEC sp_spaceused"` |

- File log của API nằm trong volume `apilogs`, xoay vòng theo ngày, giữ 30 ngày (ADR-011).
- Theo dõi uptime: UptimeRobot (miễn phí) kiểm tra `https://app.tenmien.vn` mỗi 5 phút.

## Chạy thử trên Windows (Docker Desktop)

Dùng đúng các file trên, với `DOMAIN=localhost` và `SMTP_HOST` bất kỳ. Chạy script bằng **Git Bash**:
`"C:\Program Files\Git\bin\bash.exe" deploy/init-db.sh`. Lệnh `bash` trên PATH có thể là WSL.

Script đã tự đặt `MSYS_NO_PATHCONV=1`, để Git Bash không đổi `/opt/...` thành đường dẫn Windows. Khi gọi
`docker compose cp` trên Windows, dùng đường dẫn tương đối, không dùng `/tmp/...`.

## Quyết định cấu hình

| Quyết định | Lý do |
| --- | --- |
| SQL Server 2025 Express | Miễn phí, hỗ trợ `geometry` (ADR-020), cùng bản với CI |
| `Encrypt=True;TrustServerCertificate=True` cho API → SQL | Kết nối chỉ đi trong mạng `backend` internal, không ra khỏi máy |
| Login `hqscare_app` có `db_owner`, không dùng `sa` | API tự chạy migration khi khởi động |
| Redis `appendonly yes` + `noeviction` | Khoá đăng nhập và mốc thu hồi token còn nguyên sau restart, không bị tự xoá khi đầy bộ nhớ (ADR-018) |
| Caddy có IP cố định `172.28.0.10`, khai trong `ForwardedHeaders__KnownProxies__0` | API tin `X-Forwarded-For/Proto` chỉ từ proxy đã khai: IP client đúng cho rate limit và log bảo mật, HSTS hoạt động |
| Một instance API | Các worker chạy nền chưa được xem xét cho chạy nhiều instance |
| Image SDK ghim `10.0.400`, runtime `aspnet:10.0` | Build không đổi theo analyzer mới; runtime nhận bản vá bảo mật mỗi lần build lại |
