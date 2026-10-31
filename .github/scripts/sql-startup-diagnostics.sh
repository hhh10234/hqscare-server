#!/usr/bin/env bash
set -euo pipefail

# Emit startup failure metadata, never container environment or raw crash dumps.
docker inspect test-mssql --format 'SQL_STATE={{.State.Status}} EXIT_CODE={{.State.ExitCode}} OOM_KILLED={{.State.OOMKilled}} IMAGE_ID={{.Image}}'

logs=$(mktemp)
trap 'rm -f "$logs"' EXIT
if ! docker logs test-mssql > "$logs" 2>&1; then
  printf '%s\n' 'SQL_STARTUP_LOG_READ_FAILED'
  exit 1
fi

# Keep the early crash reason that the readiness step tail can lose to dump output.
# Exclude sensitive fields before selecting diagnostic lines, and cap every line.
awk '
  {
    lower = tolower($0)
    if (lower ~ /password|pwd[[:space:]]*=|secret|token|user[[:space:]]*id[[:space:]]*=|uid[[:space:]]*=|server[[:space:]]*=|data[[:space:]]*source[[:space:]]*=|initial[[:space:]]*catalog[[:space:]]*=|connection[[:space:]]*string|defaultconnection|private[[:space:]]*key/) next
    if (lower ~ /fatal error|^[[:space:]]*(reason|status|message|last errno|last errno text|error|description|instance id|crash id|process|thread|timestamp)[[:space:]]*:|error:[[:space:]]*[0-9]+|error code:[[:space:]]*0x[0-9a-f]+|unable to (load|open)|failed to (load|initialize)|permission denied|not enough memory|out of memory|assertion|sigabrt|sigsegv/) {
      print substr($0, 1, 400)
      count++
      if (count == 40) {
        print "SQL_STARTUP_DIAGNOSTICS_CAPPED=40"
        exit
      }
    }
  }
  END { if (count == 0) print "SQL_STARTUP_FAILURE_REASON_NOT_FOUND" }
' "$logs"
