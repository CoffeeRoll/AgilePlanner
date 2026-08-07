#!/usr/bin/env bash
#
# AgilePlanner — single-host installer (Specs/Deployments.md, option 1).
#
#   ./install.sh                                  interactive, https with Caddy's own CA
#   ./install.sh --host agp.example.com \
#                --tls you@example.com            Let's Encrypt for a public domain
#   ./install.sh --host agp.lan --tls off         plain HTTP behind an existing proxy
#   ./install.sh --http-port 8081 --https-port 8443
#   ./install.sh --upgrade                        rebuild and restart, keeping .env
#
# Safe to re-run: an existing .env is reused, never regenerated, so passwords survive an
# upgrade. Use --reset only if you mean to start over (it deletes the data volumes).
set -euo pipefail

cd "$(dirname "$0")"

ENV_FILE=".env"
HOST=""
TLS_MODE=""
HTTP_PORT_ARG=""
HTTPS_PORT_ARG=""
UPGRADE=0
RESET=0
ASSUME_YES=0

# Compose is "docker compose" on modern installs and "docker-compose" on older ones.
compose() {
	if docker compose version >/dev/null 2>&1; then
		docker compose "$@"
	else
		docker-compose "$@"
	fi
}

log()  { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m warn\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31merror\033[0m %s\n' "$*" >&2; exit 1; }

usage() {
	sed -n '3,12p' "$0" | sed 's/^# \{0,1\}//'
	exit 0
}

while [ $# -gt 0 ]; do
	case "$1" in
		--host) HOST="${2:?--host needs a value}"; shift 2 ;;
		--tls) TLS_MODE="${2:?--tls needs a value}"; shift 2 ;;
		--http-port) HTTP_PORT_ARG="${2:?--http-port needs a value}"; shift 2 ;;
		--https-port) HTTPS_PORT_ARG="${2:?--https-port needs a value}"; shift 2 ;;
		--upgrade) UPGRADE=1; shift ;;
		--reset) RESET=1; shift ;;
		-y|--yes) ASSUME_YES=1; shift ;;
		-h|--help) usage ;;
		*) die "unknown option: $1 (try --help)" ;;
	esac
done

# ---------------------------------------------------------------------------------------
# Prerequisites
# ---------------------------------------------------------------------------------------
install_docker() {
	log "Installing Docker Engine…"
	command -v curl >/dev/null 2>&1 || die "curl is required to install Docker; apt install curl"
	curl -fsSL https://get.docker.com | sh
	# Without this, every later command needs sudo — and the user has to log out and back in
	# for the group to take effect, so say so rather than letting the next command fail.
	if [ -n "${SUDO_USER:-}" ]; then
		usermod -aG docker "$SUDO_USER" || true
		warn "Added $SUDO_USER to the 'docker' group — log out and back in for it to apply."
	fi
}

if ! command -v docker >/dev/null 2>&1; then
	if [ "$ASSUME_YES" = 1 ]; then
		install_docker
	elif [ -t 0 ]; then
		read -r -p "Docker is not installed. Install it now? [Y/n] " reply
		case "${reply:-y}" in [Yy]*|"") install_docker ;; *) die "Docker is required." ;; esac
	else
		die "Docker is not installed (re-run with --yes to install it automatically)."
	fi
fi

docker info >/dev/null 2>&1 || die "Cannot talk to the Docker daemon. Is it running, and are you in the 'docker' group?"
compose version >/dev/null 2>&1 || die "Docker Compose v2 not found."

# ---------------------------------------------------------------------------------------
# Reset
# ---------------------------------------------------------------------------------------
if [ "$RESET" = 1 ]; then
	if [ "$ASSUME_YES" != 1 ]; then
		read -r -p "This deletes the database, Keycloak realm and certificates. Type 'reset' to confirm: " reply
		[ "$reply" = "reset" ] || die "Cancelled."
	fi
	log "Removing containers and volumes…"
	compose down -v || true
	rm -f "$ENV_FILE"
fi

# ---------------------------------------------------------------------------------------
# Configuration — generated once, then reused for the life of the install
# ---------------------------------------------------------------------------------------
secret() { openssl rand -base64 24 | tr -d '/+=' | cut -c1-24; }

if [ -f "$ENV_FILE" ]; then
	log "Reusing existing $ENV_FILE (passwords unchanged)."
	# shellcheck disable=SC1090
	set -a; . "./$ENV_FILE"; set +a
	if [ -n "$HOST" ] && [ "$HOST" != "$AGP_HOST" ]; then
		die "$ENV_FILE already has AGP_HOST=$AGP_HOST. Edit it directly, or --reset to start over."
	fi
elif [ "$UPGRADE" = 1 ]; then
	die "--upgrade needs an existing $ENV_FILE. Run without it to install."
else
	command -v openssl >/dev/null 2>&1 || die "openssl is required to generate passwords."

	if [ -z "$HOST" ]; then
		if [ -t 0 ]; then
			read -r -p "Hostname users will reach this on [$(hostname -f 2>/dev/null || hostname)]: " HOST
			HOST="${HOST:-$(hostname -f 2>/dev/null || hostname)}"
		else
			die "--host is required when not running interactively."
		fi
	fi

	if [ -z "$TLS_MODE" ]; then
		if [ -t 0 ]; then
			echo "TLS: 'internal' (self-signed, warns once), an email address (Let's Encrypt,"
			echo "     needs a public domain), or 'off' (plain HTTP behind another proxy)."
			read -r -p "TLS [internal]: " TLS_MODE
		fi
		TLS_MODE="${TLS_MODE:-internal}"
	fi

	HTTP_PORT="${HTTP_PORT_ARG:-80}"
	HTTPS_PORT="${HTTPS_PORT_ARG:-443}"

	# Caddy takes these as literal text; see the Caddyfile for the three shapes.
	case "$TLS_MODE" in
		off)       SCHEME="http";  PORT="$HTTP_PORT";  DEFAULT_PORT=80;  CADDY_TLS="" ;;
		internal)  SCHEME="https"; PORT="$HTTPS_PORT"; DEFAULT_PORT=443; CADDY_TLS="tls internal" ;;
		*@*)       SCHEME="https"; PORT="$HTTPS_PORT"; DEFAULT_PORT=443; CADDY_TLS="tls $TLS_MODE" ;;
		*)         die "--tls must be 'internal', 'off', or an email address for Let's Encrypt." ;;
	esac

	# A non-standard port has to appear in the public URL: Keycloak builds its issuer from it,
	# and a token issued for host:8443 is rejected when validated against host.
	if [ "$PORT" = "$DEFAULT_PORT" ]; then
		SITE="$SCHEME://$HOST"
	else
		SITE="$SCHEME://$HOST:$PORT"
	fi

	ADMIN_PASSWORD="$(secret)"

	log "Writing $ENV_FILE…"
	umask 077
	cat > "$ENV_FILE" <<-EOF
		# Generated by install.sh on $(date -u +%Y-%m-%dT%H:%M:%SZ). Keep this file.
		#
		# Re-running install.sh reuses it, so these passwords survive upgrades. Losing it means
		# losing access to the database and Keycloak — back it up with your data.

		AGP_HOST=$HOST
		# The public origin. Keycloak's issuer and the SPA's login URL are both built from it,
		# and they must agree, so change it only with --reset.
		PUBLIC_URL=$SITE
		AGP_SITE_ADDRESS=$SITE
		# Quoted: the value contains a space ("tls internal"), and this file is both sourced by
		# the shell and read by Compose. Compose strips the quotes; bash needs them to avoid
		# running the second word as a command.
		CADDY_TLS="$CADDY_TLS"
		TLS_MODE=$TLS_MODE

		HTTP_PORT=${HTTP_PORT}
		HTTPS_PORT=${HTTPS_PORT}

		# ---- Postgres ----
		POSTGRES_USER=agileplanner
		POSTGRES_PASSWORD=$(secret)
		POSTGRES_DB=agileplanner
		KEYCLOAK_DB=keycloak

		# ---- Keycloak ----
		KEYCLOAK_ADMIN_USER=admin
		KEYCLOAK_ADMIN_PASSWORD=$(secret)
		KEYCLOAK_REALM=agileplanner
		KEYCLOAK_CLIENT_ID=agileplanner-spa

		# ---- The AgilePlanner administrator ----
		AGP_ADMIN_USER=admin
		AGP_ADMIN_PASSWORD=$ADMIN_PASSWORD
		AGP_ADMIN_EMAIL=admin@$HOST
		AGP_ADMIN_FIRST_NAME=Default
		AGP_ADMIN_LAST_NAME=Admin

		AGP_TAG=local
	EOF
	chmod 600 "$ENV_FILE"

	# Built here rather than in compose so the password is quoted exactly once, and a
	# generated one containing ';' can never split the connection string.
	{
		echo ""
		echo "# Composed from the values above; the API, migrator and provisioner all read it."
		# Quoted for the same reason as CADDY_TLS, and more urgently: an Npgsql connection
		# string is semicolon-separated, so unquoted the shell would run "Port=5432" as a command.
		echo "APP_DB_CONNECTION=\"Host=postgres;Port=5432;Database=agileplanner;Username=agileplanner;Password=$(grep '^POSTGRES_PASSWORD=' "$ENV_FILE" | cut -d= -f2-)\""
	} >> "$ENV_FILE"

	set -a; . "./$ENV_FILE"; set +a
fi

# ---------------------------------------------------------------------------------------
# Build and start
# ---------------------------------------------------------------------------------------
log "Building images (first run takes a few minutes)…"
compose build

log "Starting…"
# Bring the run-once jobs up first so their logs are the ones on screen if they fail —
# `up -d` on the whole stack would bury a migration error under service startup noise.
compose up -d --wait postgres keycloak
compose run --rm migrations
compose run --rm identity
compose up -d

# ---------------------------------------------------------------------------------------
# Done
# ---------------------------------------------------------------------------------------
echo
log "AgilePlanner is running."
echo
echo "  URL:       $PUBLIC_URL"
echo "  Username:  $AGP_ADMIN_USER"
echo "  Password:  $AGP_ADMIN_PASSWORD"
echo
echo "  Keycloak:  $PUBLIC_URL/auth  (admin / see KEYCLOAK_ADMIN_PASSWORD in .env)"
echo
case "$TLS_MODE" in
	internal) echo "  TLS is self-signed — your browser will warn once. Use --tls with an email"
	          echo "  address for a Let's Encrypt certificate on a public domain." ;;
	off)      echo "  Serving plain HTTP. Put this behind a proxy that terminates TLS." ;;
esac
echo
echo "  Logs:      docker compose -f $(pwd)/compose.yaml logs -f"
echo "  Stop:      docker compose -f $(pwd)/compose.yaml down"
echo
