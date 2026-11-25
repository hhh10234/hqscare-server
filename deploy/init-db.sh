#!/usr/bin/env bash
# Creates the HQSCare database and the hqscare_app login the API connects with. Safe to run again:
# an existing login gets its password reset to APP_DB_PASSWORD from .env, and an existing database user is
# re-linked to the login (needed after a restore).
# db_owner is required because the API applies EF Core migrations on startup.
set -euo pipefail
# Stops Git Bash on Windows (local trial runs) from rewriting container paths such as /opt/...; no effect on Linux.
export MSYS_NO_PATHCONV=1
cd "$(dirname "$0")"
set -a; . ./.env; set +a

# SQLCMDPASSWORD keeps the sa password off the command line. The app password is passed as a sqlcmd
# variable, which is visible inside the container for the few seconds the command runs.
docker compose exec -T -e SQLCMDPASSWORD="$SA_PASSWORD" sqlserver \
  /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -v AppDbPassword="$APP_DB_PASSWORD" <<'SQL'
IF DB_ID(N'HQSCare') IS NULL
    CREATE DATABASE [HQSCare];
GO
IF SUSER_ID(N'hqscare_app') IS NULL
    CREATE LOGIN [hqscare_app] WITH PASSWORD = N'$(AppDbPassword)', CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [hqscare_app] WITH PASSWORD = N'$(AppDbPassword)';
GO
USE [HQSCare];
IF USER_ID(N'hqscare_app') IS NULL
    CREATE USER [hqscare_app] FOR LOGIN [hqscare_app];
ELSE
    -- Re-links the user after restoring a backup taken on another server (the login SID differs there).
    ALTER USER [hqscare_app] WITH LOGIN = [hqscare_app];
ALTER ROLE [db_owner] ADD MEMBER [hqscare_app];
GO
SQL

echo "Database HQSCare and login hqscare_app are ready."
