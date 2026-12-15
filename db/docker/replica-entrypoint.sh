#!/usr/bin/env bash
set -Eeuo pipefail

PGDATA="${PGDATA:-/var/lib/postgresql/18/docker}"
PRIMARY_HOST="db-primary"
PRIMARY_PORT="5432"

mkdir -p "$PGDATA"
chown -R postgres:postgres /var/lib/postgresql

until pg_isready -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" -U postgres -d hospital_farmacia; do
  echo "Esperando a PostgreSQL primario..."
  sleep 2
done

primary_system_id="$(PGPASSWORD="$POSTGRES_PASSWORD" psql -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" -U postgres -d hospital_farmacia -Atc 'SELECT system_identifier FROM pg_control_system()')"
replica_system_id=""
if [[ -s "$PGDATA/PG_VERSION" ]]; then
  replica_system_id="$(gosu postgres pg_controldata "$PGDATA" | awk -F: '/Database system identifier/ {gsub(/[[:space:]]/, "", $2); print $2}')"
fi

if [[ "$replica_system_id" != "$primary_system_id" ]]; then
  # PGDATA es el volumen derivado, nunca el volumen transaccional del primario.
  [[ "$PGDATA" == "/var/lib/postgresql/18/docker" ]] || { echo "PGDATA inesperado: $PGDATA" >&2; exit 1; }
  find "$PGDATA" -mindepth 1 -maxdepth 1 -exec rm -rf -- {} +

  # pgpass evita guardar la contraseña en postgresql.auto.conf.
  pgpass_password="${FAR_PG_REPLICATION_PASSWORD//\\/\\\\}"
  pgpass_password="${pgpass_password//:/\\:}"
  printf '%s:%s:replication:replicator:%s\n' "$PRIMARY_HOST" "$PRIMARY_PORT" "$pgpass_password" \
    > /var/lib/postgresql/.pgpass
  chown postgres:postgres /var/lib/postgresql/.pgpass
  chmod 600 /var/lib/postgresql/.pgpass

  gosu postgres env PGPASSFILE=/var/lib/postgresql/.pgpass pg_basebackup \
    -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" -U replicator -D "$PGDATA" -Fp -Xs -P -R
  echo "primary_conninfo = 'host=$PRIMARY_HOST port=$PRIMARY_PORT user=replicator passfile=/var/lib/postgresql/.pgpass application_name=farmacia-replica'" \
    >> "$PGDATA/postgresql.auto.conf"
fi

exec /usr/local/bin/docker-entrypoint.sh postgres -c hot_standby=on
