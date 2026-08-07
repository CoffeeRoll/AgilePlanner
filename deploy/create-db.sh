#!/bin/sh
# Create a database on the shared Postgres server if it is not there yet.
#
# The companion services (Gitea, Wiki.js, Mattermost) each want their own database but none of
# them can create it. Postgres' own docker-entrypoint-initdb.d only runs on a FIRST start with
# an empty data directory, so it cannot help a companion added to an install that is already
# running — hence this one-shot, which is idempotent and safe to run on every `up`.
#
# Usage: create-db.sh <dbname>
set -eu

DB="$1"
export PGPASSWORD="$POSTGRES_PASSWORD"
PSQL="psql -h postgres -U $POSTGRES_USER -d postgres -v ON_ERROR_STOP=1"

if $PSQL -tAc "SELECT 1 FROM pg_database WHERE datname = '$DB'" | grep -q 1; then
	echo "database '$DB' already exists"
else
	# CREATE DATABASE cannot run inside a transaction, so it goes through -c on its own.
	$PSQL -c "CREATE DATABASE \"$DB\""
	echo "created database '$DB'"
fi
