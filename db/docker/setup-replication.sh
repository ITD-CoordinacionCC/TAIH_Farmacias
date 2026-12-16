#!/usr/bin/env bash
set -Eeuo pipefail

until pg_isready -h db-primary -U postgres -d hospital_farmacia; do
  echo "Esperando a PostgreSQL primario para configurar replicación..."
  sleep 2
done

hba_file="/primary-data/18/docker/pg_hba.conf"
if ! grep -qE '^host[[:space:]]+replication[[:space:]]+replicator[[:space:]]' "$hba_file"; then
  printf '\nhost replication replicator 0.0.0.0/0 scram-sha-256\n' >> "$hba_file"
fi

psql -v ON_ERROR_STOP=1 -h db-primary -U postgres -d hospital_farmacia \
  -v replication_password="$FAR_PG_REPLICATION_PASSWORD" <<'SQL'
SELECT format('CREATE ROLE replicator WITH REPLICATION LOGIN PASSWORD %L', :'replication_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'replicator')
\gexec
SELECT pg_reload_conf();
SQL
