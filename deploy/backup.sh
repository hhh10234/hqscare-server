#!/usr/bin/env bash
# Full database backup: BACKUP with checksum, verify, copy out of the container, gzip, copy off the server,
# prune old local copies. SQL Server Express has no SQL Agent and no backup compression, so cron runs this
# script and gzip compresses. Any user in the docker group can run it. Restore steps: docs/deploy-docker.md.
set -euo pipefail
# Stops Git Bash on Windows (local trial runs) from rewriting container paths such as /var/...; no effect on Linux.
export MSYS_NO_PATHCONV=1
cd "$(dirname "$0")"
while IFS='=' read -r key val || [ -n "$key" ]; do
  case "$key" in
    ''|'#'*) continue ;;
    SA_PASSWORD|BACKUP_REMOTE|BACKUP_RETENTION_DAYS|BACKUP_DIR)
      val="${val%$'\r'}"
      if [[ "$val" =~ ^\"(.*)\"$ ]] || [[ "$val" =~ ^\'(.*)\'$ ]]; then
        val="${BASH_REMATCH[1]}"
      fi
      printf -v "$key" '%s' "$val"
      ;;
  esac
done < ./.env

BACKUP_DIR=${BACKUP_DIR:-../../backups}
FILE="HQSCare_$(date -u +%Y%m%dT%H%M%SZ).bak"
CONTAINER_PATH="/var/opt/mssql/backups/$FILE"
mkdir -p "$BACKUP_DIR"

sql() {
  docker compose exec -T -e SQLCMDPASSWORD="$SA_PASSWORD" sqlserver \
    /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -Q "$1"
}

# As root so an existing folder with the wrong owner is fixed too; SQL Server writes as the mssql user.
docker compose exec -T -u 0 sqlserver sh -c 'mkdir -p /var/opt/mssql/backups && chown mssql:mssql /var/opt/mssql/backups'
# Separate calls: inside one batch a failed BACKUP would not stop the VERIFYONLY that follows.
sql "BACKUP DATABASE [HQSCare] TO DISK = N'$CONTAINER_PATH' WITH INIT, CHECKSUM;"
sql "RESTORE VERIFYONLY FROM DISK = N'$CONTAINER_PATH' WITH CHECKSUM;"

docker compose cp "sqlserver:$CONTAINER_PATH" "$BACKUP_DIR/$FILE"
docker compose exec -T sqlserver rm -f "$CONTAINER_PATH"
gzip "$BACKUP_DIR/$FILE"

if [ -n "${BACKUP_REMOTE:-}" ]; then
  remote_name="${BACKUP_REMOTE%%:*}:"
  if rclone listremotes 2>/dev/null | grep -Fxq "$remote_name"; then
    rclone copy "$BACKUP_DIR/$FILE.gz" "$BACKUP_REMOTE"
  else
    echo "rclone remote '$remote_name' is not configured: the backup stays on this server only ($BACKUP_DIR/$FILE.gz)." >&2
  fi
else
  echo "BACKUP_REMOTE is empty: the backup stays on this server only." >&2
fi

find "$BACKUP_DIR" -name 'HQSCare_*.bak.gz' -mtime +"${BACKUP_RETENTION_DAYS:-14}" -delete
echo "Backup written: $BACKUP_DIR/$FILE.gz"
