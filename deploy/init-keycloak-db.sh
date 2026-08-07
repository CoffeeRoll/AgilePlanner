#!/bin/bash
# Creates Keycloak's database alongside the app's, on the same Postgres server.
#
# Keycloak runs in PRODUCTION mode here, which means a real database rather than the embedded
# H2 file `start-dev` uses. One server, two databases: fewer moving parts than a second
# Postgres, and Keycloak's tables stay out of the app's schema.
#
# Postgres runs everything in /docker-entrypoint-initdb.d ONCE, on an empty data directory —
# so this never touches an existing install.
set -euo pipefail

DB="${KEYCLOAK_DB:-keycloak}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<-EOSQL
	SELECT 'CREATE DATABASE "$DB"'
	WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = '$DB')\gexec
EOSQL

echo "init: database '$DB' ready for Keycloak"
