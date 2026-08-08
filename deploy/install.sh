#!/usr/bin/env bash
#
# AgilePlanner — single-host installer (Specs/Deployments.md, option 1).
#
#   ./install.sh                                  interactive, https with Caddy's own CA
#   ./install.sh --host agp.example.com \
#                --tls you@example.com            Let's Encrypt for a public domain
#   ./install.sh --host agp.lan --tls off         plain HTTP behind an existing proxy
#   ./install.sh --public-url https://agp.example.com \
#                --companion-routing host \
#                --companion-domain example.com    behind a TLS-terminating tunnel or proxy
#   ./install.sh ... --tunnel                     ...and run Cloudflare Tunnel alongside it
#   ./install.sh --with all                       also deploy the companion services
#   ./install.sh --with gitea,jenkins             ...or just some of them
#   ./install.sh --without mattermost             drop one from an existing install
#   ./install.sh --http-port 8081 --https-port 8443
#   ./install.sh --upgrade                        rebuild and restart, keeping .env
#
# Companions are gitea, wikijs, jenkins and mattermost. By default each gets its own PORT on
# the same hostname; --companion-routing host gives each its own HOSTNAME instead, which is
# what anything routing by Host header (Cloudflare Tunnel, most ingress) needs. See
# compose.<name>.yaml and cloudflared.md.
#
# Safe to re-run: an existing .env is reused, never regenerated, so passwords survive an
# upgrade. Use --reset only if you mean to start over (it deletes the data volumes).
set -euo pipefail

cd "$(dirname "$0")"

ENV_FILE=".env"
COMPANIONS_ALL="gitea wikijs jenkins mattermost"
HOST=""
TLS_MODE=""
HTTP_PORT_ARG=""
HTTPS_PORT_ARG=""
PUBLIC_URL_ARG=""
ROUTING_ARG=""
COMPANION_DOMAIN_ARG=""
WITH_ARG=""
WITHOUT_ARG=""
TUNNEL_ARG=""
UPGRADE=0
RESET=0
ASSUME_YES=0

# Set to "sudo" when this account cannot reach the Docker socket directly but can via sudo.
# Deliberately unquoted at the call sites: empty must expand to no argument at all.
DOCKER_SUDO=""

# Compose is "docker compose" on modern installs and "docker-compose" on older ones.
compose() {
	# shellcheck disable=SC2086
	if ${DOCKER_SUDO} docker compose version >/dev/null 2>&1; then
		${DOCKER_SUDO} docker compose "$@"
	else
		${DOCKER_SUDO} docker-compose "$@"
	fi
}

log()  { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33m warn\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31merror\033[0m %s\n' "$*" >&2; exit 1; }

usage() {
	sed -n '3,24p' "$0" | sed 's/^# \{0,1\}//'
	exit 0
}

while [ $# -gt 0 ]; do
	case "$1" in
		--host) HOST="${2:?--host needs a value}"; shift 2 ;;
		--tls) TLS_MODE="${2:?--tls needs a value}"; shift 2 ;;
		--http-port) HTTP_PORT_ARG="${2:?--http-port needs a value}"; shift 2 ;;
		--https-port) HTTPS_PORT_ARG="${2:?--https-port needs a value}"; shift 2 ;;
		--public-url) PUBLIC_URL_ARG="${2:?--public-url needs a value}"; shift 2 ;;
		--companion-routing) ROUTING_ARG="${2:?--companion-routing needs a value}"; shift 2 ;;
		--companion-domain) COMPANION_DOMAIN_ARG="${2:?--companion-domain needs a value}"; shift 2 ;;
		--with) WITH_ARG="${2:?--with needs a value}"; shift 2 ;;
		--without) WITHOUT_ARG="${2:?--without needs a value}"; shift 2 ;;
		--tunnel) TUNNEL_ARG=1; shift ;;
		--no-tunnel) TUNNEL_ARG=0; shift ;;
		--upgrade) UPGRADE=1; shift ;;
		--reset) RESET=1; shift ;;
		-y|--yes) ASSUME_YES=1; shift ;;
		-h|--help) usage ;;
		*) die "unknown option: $1 (try --help)" ;;
	esac
done

# ---------------------------------------------------------------------------------------
# Companion catalogue. Ports match what the Aspire development stack publishes, so a URL
# learned in development still means the same service here.
# ---------------------------------------------------------------------------------------
companion_label() {
	case "$1" in
		gitea)      echo "Gitea — git hosting" ;;
		wikijs)     echo "Wiki.js — documentation" ;;
		jenkins)    echo "Jenkins — CI/CD" ;;
		mattermost) echo "Mattermost — team chat" ;;
		*)          die "unknown companion: $1 (choose from: $COMPANIONS_ALL, all, none)" ;;
	esac
}

companion_port() {
	case "$1" in
		gitea)      echo 3000 ;;
		wikijs)     echo 3001 ;;
		jenkins)    echo 8090 ;;
		mattermost) echo 8065 ;;
	esac
}

# Where the companion hostnames go when --companion-domain is not given: beside the app
# rather than beneath it. agp.example.com yields example.com, so the companions become
# git.example.com and friends, which a *.example.com wildcard certificate covers. A host that
# is already only two labels (example.com) or one (a bare LAN name) is used as-is — there is
# nothing to drop, and nothing deeper to worry about.
default_companion_domain() {
	case "$1" in
		*.*.*) printf '%s' "${1#*.}" ;;
		*)     printf '%s' "$1" ;;
	esac
}

# The label each service gets under --companion-routing host. Short and conventional rather
# than the service's own name, since it is what people will type.
companion_hostname() {
	case "$1" in
		gitea)      echo git ;;
		wikijs)     echo wiki ;;
		jenkins)    echo ci ;;
		mattermost) echo chat ;;
	esac
}

# gitea -> GITEA. Used to build GITEA_PORT / GITEA_PUBLIC_URL and friends.
companion_var() { printf '%s' "$1" | tr '[:lower:]' '[:upper:]'; }

# Normalises "all", "none" and comma- or space-separated lists into the canonical order, so
# COMPOSE_FILE is stable no matter how the flags were written.
parse_companions() {
	local raw="$1" want c out=""
	raw=$(printf '%s' "$raw" | tr ',' ' ')
	case " $raw " in
		*" all "*)  printf '%s' "$COMPANIONS_ALL"; return ;;
		*" none "*) return ;;
	esac
	for c in $COMPANIONS_ALL; do
		for want in $raw; do
			[ "$want" = "$c" ] && { out="$out $c"; break; }
		done
	done
	# Anything left unmatched is a typo; fail rather than silently install less. (This runs in
	# a command substitution, so the exit propagates through the failed assignment.)
	for want in $raw; do
		case " $COMPANIONS_ALL " in
			*" $want "*) ;;
			*) die "unknown companion: $want (choose from: $COMPANIONS_ALL, all, none)" ;;
		esac
	done
	printf '%s' "${out# }"
}

# COMPOSE_FILE for a companion set. Compose reads this from .env, so once it is written every
# plain `docker compose` command in this directory sees the same stack the installer built.
compose_file_for() {
	local files="compose.yaml" c
	for c in $1; do files="$files:compose.$c.yaml"; done
	# Last, so its cloudflared service can depend on everything already defined.
	[ "${2:-0}" = 1 ] && files="$files:compose.cloudflared.yaml"
	printf '%s' "$files"
}

# ---------------------------------------------------------------------------------------
# Prerequisites
# ---------------------------------------------------------------------------------------
install_docker() {
	log "Installing Docker Engine…"
	command -v curl >/dev/null 2>&1 || die "curl is required to install Docker; apt install curl"
	curl -fsSL https://get.docker.com | sh
}

# The human this install belongs to: the account behind sudo, or whoever invoked us.
invoking_user() {
	if [ -n "${SUDO_USER:-}" ]; then
		printf '%s' "$SUDO_USER"
	elif [ "$(id -u)" -ne 0 ]; then
		id -un
	else
		logname 2>/dev/null || true
	fi
}

# Membership in the 'docker' group is what makes `docker` usable without sudo. It is granted
# here rather than only after installing Docker, because the common case for a second run is
# "Docker was already there and I still am not in the group".
#
# The catch is that group membership is established at LOGIN: adding it now does nothing for
# the shell this script is running in, which is why the run continues through sudo below
# instead of stopping to tell the user to log out and back in.
grant_docker_group() {
	local user
	user="$(invoking_user)"
	[ -n "$user" ] && [ "$user" != root ] || return 0
	getent group docker >/dev/null 2>&1 || return 0
	if id -nG "$user" 2>/dev/null | tr ' ' '\n' | grep -qx docker; then
		return 0
	fi

	if [ "$(id -u)" -eq 0 ]; then
		usermod -aG docker "$user" || { warn "could not add $user to the 'docker' group"; return 0; }
	elif command -v sudo >/dev/null 2>&1; then
		sudo usermod -aG docker "$user" || { warn "could not add $user to the 'docker' group"; return 0; }
	else
		return 0
	fi
	DOCKER_GROUP_ADDED="$user"
}

DOCKER_GROUP_ADDED=""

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

grant_docker_group

if ! docker info >/dev/null 2>&1; then
	if command -v sudo >/dev/null 2>&1 && sudo docker info >/dev/null 2>&1; then
		DOCKER_SUDO="sudo"
	else
		die "Cannot talk to the Docker daemon. Is it running, and are you in the 'docker' group?"
	fi
fi
compose version >/dev/null 2>&1 || die "Docker Compose v2 not found."

# ---------------------------------------------------------------------------------------
# Reading and writing .env
#
# `cat > "$ENV_FILE"` rather than `mv`: it rewrites the existing inode and so keeps the 600
# mode, where a move would install the temp file's.
# ---------------------------------------------------------------------------------------
env_has() { [ -f "$ENV_FILE" ] && grep -q "^$1=" "$ENV_FILE"; }

# Replace a key's value, or append it if absent.
set_env() {
	local key="$1" val="$2" tmp
	tmp="$(mktemp)"
	if env_has "$key"; then
		KEY="$key" VAL="$val" awk '
			BEGIN { k = ENVIRON["KEY"]; v = ENVIRON["VAL"] }
			index($0, k "=") == 1 { print k "=" v; next }
			{ print }
		' "$ENV_FILE" > "$tmp"
	else
		cat "$ENV_FILE" > "$tmp" 2>/dev/null || true
		printf '%s=%s\n' "$key" "$val" >> "$tmp"
	fi
	cat "$tmp" > "$ENV_FILE"
	rm -f "$tmp"
}

# Append a key only if it is missing. This is the upgrade path: an .env written by an earlier
# version of the installer gains whatever new settings a release introduced, without ever
# disturbing a value already in it.
ensure_env() {
	env_has "$1" || printf '%s=%s\n' "$1" "$2" >> "$ENV_FILE"
}

# ---------------------------------------------------------------------------------------
# Reset
# ---------------------------------------------------------------------------------------
if [ "$RESET" = 1 ]; then
	if [ "$ASSUME_YES" != 1 ]; then
		read -r -p "This deletes the database, Keycloak realm and certificates. Type 'reset' to confirm: " reply
		[ "$reply" = "reset" ] || die "Cancelled."
	fi
	log "Removing containers and volumes…"
	# Every compose file, not just the active set: companion volumes have to go too, and an
	# explicit -f overrides whatever COMPOSE_FILE says.
	# Every companion file, so their volumes go too. NOT compose.cloudflared.yaml: it demands
	# TUNNEL_TOKEN, and a reset that runs before one exists would fail interpolation and skip
	# the whole teardown. --remove-orphans below collects its container anyway.
	reset_files=(-f compose.yaml)
	for c in $COMPANIONS_ALL; do reset_files+=(-f "compose.$c.yaml"); done
	compose "${reset_files[@]}" down -v --remove-orphans || true
	rm -f "$ENV_FILE"

	# Reset then reinstall is the point of `--reset --host …`, and interactively the prompts
	# below cover it. With neither a hostname nor a terminal there is nothing left to do, and
	# falling through would end a SUCCESSFUL reset on "--host is required".
	if [ -z "$HOST" ] && [ ! -t 0 ]; then
		log "Reset complete. Run install.sh again to reinstall."
		exit 0
	fi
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
	HOST="$AGP_HOST"
	# The scheme of the ADVERTISED origin, which is not necessarily the one Caddy serves.
	SCHEME="${PUBLIC_URL%%://*}"
	# Flags win over what is recorded, so moving the companions is a re-run rather than an
	# edit of eight variables. Everything else on this path is read-only: only the two that
	# describe WHERE things are may be changed after the fact.
	ROUTING="${ROUTING_ARG:-${AGP_COMPANION_ROUTING:-port}}"
	COMPANION_DOMAIN="${COMPANION_DOMAIN_ARG:-${AGP_COMPANION_DOMAIN:-$(default_companion_domain "$HOST")}}"
	case "$ROUTING" in
		port|host) ;;
		*) die "--companion-routing must be 'port' or 'host'." ;;
	esac
elif [ "$UPGRADE" = 1 ]; then
	die "--upgrade needs an existing $ENV_FILE. Run without it to install."
else
	command -v openssl >/dev/null 2>&1 || die "openssl is required to generate passwords."

	# --public-url is the origin USERS reach, which is not always the one Caddy serves: behind
	# a Cloudflare Tunnel (or any TLS-terminating proxy) the browser is on https while the hop
	# to Caddy is plain http on the private side. Everything that gets ADVERTISED — Keycloak's
	# issuer, the SPA's login URL, every OAuth redirect URI — must carry the public origin, and
	# only Caddy's own listener follows the local one. Conflating the two is what makes "--tls
	# off behind a proxy" produce http URLs a browser on https then refuses to use.
	if [ -n "$PUBLIC_URL_ARG" ]; then
		case "$PUBLIC_URL_ARG" in
			http://*|https://*) ;;
			*) die "--public-url must include a scheme, e.g. https://agp.example.com" ;;
		esac
		# Trailing slashes would double up everywhere this is concatenated.
		PUBLIC_URL_ARG="${PUBLIC_URL_ARG%/}"
		# Something in front terminates TLS, so Caddy serves plain HTTP unless told otherwise.
		TLS_MODE="${TLS_MODE:-off}"
		# The public host is also the name arriving in the Host header, which is what Caddy
		# matches its site address on — so it, not --host, is what the site address is built
		# from. --host stays the machine's own name, used for anything reached directly (the
		# Gitea SSH endpoint, which cannot traverse a tunnel).
		PUBLIC_HOST="${PUBLIC_URL_ARG#*://}"
		PUBLIC_HOST="${PUBLIC_HOST%%/*}"
		PUBLIC_HOST="${PUBLIC_HOST%%:*}"
		HOST="${HOST:-$PUBLIC_HOST}"
	fi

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
		off)       SERVED_SCHEME="http";  PORT="$HTTP_PORT";  DEFAULT_PORT=80;  CADDY_TLS="" ;;
		internal)  SERVED_SCHEME="https"; PORT="$HTTPS_PORT"; DEFAULT_PORT=443; CADDY_TLS="tls internal" ;;
		*@*)       SERVED_SCHEME="https"; PORT="$HTTPS_PORT"; DEFAULT_PORT=443; CADDY_TLS="tls $TLS_MODE" ;;
		*)         die "--tls must be 'internal', 'off', or an email address for Let's Encrypt." ;;
	esac

	# Builds "<scheme>://<host>" plus the port, which is omitted only when it is that scheme's
	# default. A non-standard port HAS to appear: Keycloak builds its issuer from the public
	# URL, and a token issued for host:8443 is rejected when validated against host.
	origin() {
		if [ "$2" = "$3" ]; then printf '%s://%s' "$1" "$4"; else printf '%s://%s:%s' "$1" "$4" "$2"; fi
	}

	SITE_ADDRESS="$(origin "$SERVED_SCHEME" "$PORT" "$DEFAULT_PORT" "${PUBLIC_HOST:-$HOST}")"
	if [ -n "$PUBLIC_URL_ARG" ]; then
		SITE="$PUBLIC_URL_ARG"
		SCHEME="${SITE%%://*}"
		# There IS a proxy in front, so its X-Forwarded-* headers are the only source of truth
		# for how the request actually arrived. Without this Caddy substitutes its own listener's
		# scheme and every upstream is told "http" — see the Caddyfile for what that breaks.
		# private_ranges rather than a specific address: the proxy may be a container on this
		# network, on the host, or on the LAN, and all three are private.
		CADDY_TRUSTED_PROXIES="trusted_proxies static private_ranges"
	else
		SITE="$SITE_ADDRESS"
		SCHEME="$SERVED_SCHEME"
		# Caddy is the edge. Nothing upstream of it is entitled to be believed, and trusting
		# private ranges here would let anything on the LAN forge its apparent scheme and IP.
		CADDY_TRUSTED_PROXIES=""
	fi

	# Where each companion lives. "port" keeps them on this hostname, one port each — no DNS
	# to arrange, which is why it is the default. "host" gives each its own name, which is what
	# anything routing by Host header requires, a tunnel included.
	ROUTING="${ROUTING_ARG:-port}"
	case "$ROUTING" in
		port|host) ;;
		*) die "--companion-routing must be 'port' or 'host'." ;;
	esac
	# The zone the companion hostnames sit in. Defaulting to the public host itself would give
	# wiki.agp.example.com — one level deeper than a wildcard certificate for *.example.com
	# covers, and Cloudflare's free Universal SSL is exactly that wildcard plus the apex. The
	# browser then fails the handshake before anything reaches the tunnel
	# (ERR_SSL_VERSION_OR_CIPHER_MISMATCH), which looks nothing like a certificate scope
	# problem. So drop the app's own label and put the companions beside it instead.
	COMPANION_DOMAIN="${COMPANION_DOMAIN_ARG:-$(default_companion_domain "${PUBLIC_HOST:-$HOST}")}"
	# Still too deep to be covered, either because it was passed explicitly or because the app
	# is itself several levels down. Worth saying out loud rather than leaving to debug.
	if [ "$ROUTING" = host ] && [ "$(printf '%s' "$COMPANION_DOMAIN" | tr -cd . | wc -c)" -gt 1 ]; then
		warn "companion hostnames will be <name>.$COMPANION_DOMAIN, more than one level below"
		warn "the registrable domain. Cloudflare's Universal SSL does not cover those — you"
		warn "will need Advanced Certificate Manager, or a shallower --companion-domain."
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
		# The origin USERS reach. Keycloak's issuer, the SPA's login URL and every OAuth
		# redirect URI are built from it, and they must agree, so change it only with --reset.
		PUBLIC_URL=$SITE
		# What Caddy itself LISTENS on and matches the Host header against. Identical to
		# PUBLIC_URL unless something in front terminates TLS, in which case this stays http
		# on the private hop while the line above stays https for the browser.
		AGP_SITE_ADDRESS=$SITE_ADDRESS
		# Quoted: the value contains a space ("tls internal"), and this file is both sourced by
		# the shell and read by Compose. Compose strips the quotes; bash needs them to avoid
		# running the second word as a command.
		CADDY_TLS="$CADDY_TLS"
		# Quoted for the same reason, and set only when something in front terminates TLS: it
		# tells Caddy to believe the X-Forwarded-* headers that thing sends. See the Caddyfile.
		CADDY_TRUSTED_PROXIES="$CADDY_TRUSTED_PROXIES"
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
# Is something in front of Caddy?
#
# This decides whether Caddy believes the X-Forwarded-* headers it is sent, which decides
# whether upstreams are told the request arrived over https. Mattermost's sign-in depends on
# getting that right; see the Caddyfile.
#
# Derived on EVERY run, not just a fresh install, and written with set_env rather than
# ensure_env: it is a statement about the current topology, not a generated credential, so it
# has to be able to change and it has to reach an .env written before it existed. A setting
# added only to the fresh-install template is a setting that silently never applies to anyone
# who upgrades — which is exactly how this one shipped broken.
# ---------------------------------------------------------------------------------------
SERVED_SCHEME="${SERVED_SCHEME:-${AGP_SITE_ADDRESS%%://*}}"
if [ -n "$PUBLIC_URL_ARG" ]; then
	BEHIND_PROXY=1
elif [ -n "${AGP_BEHIND_PROXY:-}" ]; then
	BEHIND_PROXY="$AGP_BEHIND_PROXY"
elif [ "$SCHEME" != "$SERVED_SCHEME" ]; then
	# An .env from before this was recorded: advertising one scheme while serving another only
	# happens when something else terminates TLS.
	BEHIND_PROXY=1
else
	BEHIND_PROXY=0
fi
set_env AGP_BEHIND_PROXY "$BEHIND_PROXY"
if [ "$BEHIND_PROXY" = 1 ]; then
	set_env CADDY_TRUSTED_PROXIES '"trusted_proxies static private_ranges"'
else
	set_env CADDY_TRUSTED_PROXIES '""'
fi

# ---------------------------------------------------------------------------------------
# Companion settings.
#
# Written for ALL companions whether or not any are deployed, and only when missing, so that
# turning one on later is a --with away and never regenerates a credential something is
# already using. ensure_env is also what carries an .env from an older release forward.
# ---------------------------------------------------------------------------------------
env_has GITEA_PUBLIC_URL || printf '\n# ---- Companion services (compose.<name>.yaml) ----\n' >> "$ENV_FILE"

# Passing --companion-routing or --companion-domain is an instruction to MOVE the companions,
# so those two rewrite the derived URLs instead of leaving whatever is already there. Every
# other value stays write-once: a credential something has been configured with must not move
# under it, but a hostname the operator just asked for should.
if [ -n "$ROUTING_ARG" ] || [ -n "$COMPANION_DOMAIN_ARG" ]; then
	set_companion_url() { set_env "$1" "$2"; }
else
	set_companion_url() { ensure_env "$1" "$2"; }
fi

for c in $COMPANIONS_ALL; do
	V="$(companion_var "$c")"
	P="$(companion_port "$c")"
	if [ "$ROUTING" = host ]; then
		# One hostname each, all on the standard port, so a Host-header router can tell them
		# apart. Nothing needs the per-service ports in this mode; they stay in .env because
		# Compose still publishes them, and reaching a service directly on one is useful when
		# whatever is in front is the thing that is broken.
		NAME="$(companion_hostname "$c").$COMPANION_DOMAIN"
		set_companion_url "${V}_PUBLIC_URL" "$SCHEME://$NAME"
		set_companion_url "${V}_SITE_ADDRESS" "$SERVED_SCHEME://$NAME"
	else
		# One port each on the shared hostname. The port appears twice on purpose: Compose
		# needs a bare number to publish, and Caddy needs it inside the site address. They
		# must agree — change both or neither.
		set_companion_url "${V}_PUBLIC_URL" "$SCHEME://$HOST:$P"
		set_companion_url "${V}_SITE_ADDRESS" "$SERVED_SCHEME://$HOST:$P"
	fi
	ensure_env "${V}_PORT" "$P"
	ensure_env "${V}_OIDC_SECRET" "$(secret)"
done

# Service-specific credentials.
ensure_env GITEA_SSH_PORT 2222
# Gitea's local admin — "admin" is a reserved name there, so the realm admin links to this
# account by email instead of owning it.
ensure_env GITEA_SITEADMIN_PASSWORD "$(secret)"
# Wiki.js's local admin, which is also how the API's wiki provider signs itself in.
ensure_env WIKIJS_ADMIN_PASSWORD "$(secret)"
# oauth2-proxy's cookie encryption key: must be exactly 16, 24 or 32 bytes.
ensure_env JENKINS_COOKIE_SECRET "$(openssl rand -base64 48 | tr -d '/+=' | cut -c1-32)"
# A Secure cookie is never sent over plain HTTP, so serving http would loop the login forever.
# Keyed to the PUBLIC scheme, not the served one: behind a TLS-terminating proxy the browser —
# which is what actually holds the cookie — is on https even though Caddy is not.
ensure_env JENKINS_COOKIE_SECURE "$([ "$SCHEME" = https ] && echo true || echo false)"
# Mattermost's contact-lookup service account, shared with the API's Mattermost plugin.
ensure_env MATTERMOST_SVC_PASSWORD "$(secret)"

# ---------------------------------------------------------------------------------------
# Which companions to deploy
# ---------------------------------------------------------------------------------------
COMPANIONS="$(parse_companions "${AGP_COMPANIONS:-}")"

if [ -n "$WITH_ARG" ]; then
	COMPANIONS="$(parse_companions "$WITH_ARG")"
elif [ -z "${AGP_COMPANIONS+x}" ] && [ "$UPGRADE" != 1 ] && [ "$ASSUME_YES" != 1 ] && [ -t 0 ]; then
	# First install, interactively: ask. Only here — a re-run keeps whatever was chosen, so
	# `--upgrade` never quietly changes the shape of a running deployment.
	echo
	echo "Optional companion services. Each shares this Keycloak realm and this Postgres"
	echo "server, and gets its own port on https://$HOST."
	for c in $COMPANIONS_ALL; do
		read -r -p "  Deploy $(companion_label "$c")? [y/N] " reply
		case "${reply:-n}" in [Yy]*) COMPANIONS="$COMPANIONS $c" ;; esac
	done
	COMPANIONS="$(parse_companions "$COMPANIONS")"
fi

if [ -n "$WITHOUT_ARG" ]; then
	drop="$(parse_companions "$WITHOUT_ARG")"
	kept=""
	for c in $COMPANIONS; do
		case " $drop " in *" $c "*) ;; *) kept="$kept $c" ;; esac
	done
	COMPANIONS="${kept# }"
fi

# Comma-separated, matching --with. Not space-separated: this file is sourced by the shell as
# well as read by Compose, and an unquoted value with spaces makes bash run the second word as
# a command (the same trap CADDY_TLS is quoted for).
set_env AGP_COMPANIONS "$(printf '%s' "$COMPANIONS" | tr ' ' ',')"
# Recorded so a re-run keeps the shape it was installed with. Changing these does NOT rewrite
# the *_PUBLIC_URL and *_SITE_ADDRESS values already in .env — those are only ever written when
# missing, so that a URL something has already been configured against cannot move under it.
# Edit them directly, or --reset.
set_env AGP_COMPANION_ROUTING "$ROUTING"
set_env AGP_COMPANION_DOMAIN "$COMPANION_DOMAIN"

# ---------------------------------------------------------------------------------------
# Cloudflare Tunnel
# ---------------------------------------------------------------------------------------
TUNNEL="${TUNNEL_ARG:-${AGP_TUNNEL:-0}}"
if [ "$TUNNEL" = 1 ]; then
	if ! env_has TUNNEL_TOKEN; then
		if [ -t 0 ] && [ "$ASSUME_YES" != 1 ]; then
			echo
			echo "Create a tunnel in the Cloudflare dashboard (Zero Trust > Networks > Tunnels)"
			echo "and paste its connector token here. See cloudflared.md."
			read -r -p "Tunnel token: " token
			[ -n "$token" ] || die "A tunnel token is required for --tunnel."
			ensure_env TUNNEL_TOKEN "$token"
		else
			die "--tunnel needs TUNNEL_TOKEN in $ENV_FILE (see cloudflared.md)."
		fi
	fi
	case "$PUBLIC_URL" in
		https://*) ;;
		# Not fatal — someone may be terminating TLS somewhere else again — but it is almost
		# always a sign that --public-url was left off, which produces http URLs the browser
		# will then refuse to use from an https page.
		*) warn "PUBLIC_URL is $PUBLIC_URL, but a tunnel serves https. Was --public-url omitted?" ;;
	esac
fi
set_env AGP_TUNNEL "$TUNNEL"
# Compose reads COMPOSE_FILE out of .env, so from here on `docker compose ...` in this
# directory acts on exactly the stack the installer built — no -f flags to remember.
set_env COMPOSE_FILE "$(compose_file_for "$COMPANIONS" "$TUNNEL")"
# Pinned rather than left to the platform default, which is ';' on Windows — where a Linux
# ':'-separated list is read as one impossible filename. Only matters when someone drives
# this stack from a Windows workstation, but the failure is baffling when it happens.
set_env COMPOSE_PATH_SEPARATOR ":"

# Re-read so the values just written (and any ensure_env defaults) are in the environment.
set -a; . "./$ENV_FILE"; set +a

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
# --remove-orphans is what retires a companion dropped with --without: its containers are no
# longer in the active compose files, so they are exactly the orphans.
compose up -d --remove-orphans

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
if [ -n "$COMPANIONS" ]; then
	echo
	echo "  Companions (sign in with the same account):"
	for c in $COMPANIONS; do
		url_var="$(companion_var "$c")_PUBLIC_URL"
		printf '    %-11s %s\n' "$c" "${!url_var}"
	done
	echo
	echo "  Their first-run setup — realm clients, admin accounts, the Wiki.js wizard — runs in"
	echo "  the background and takes a few minutes. Until it finishes, single sign-on may not"
	echo "  be offered yet. Watch it with: docker compose logs -f"
fi
if [ "$TUNNEL" = 1 ]; then
	echo
	echo "  Cloudflare Tunnel is running. Point every hostname above at http://caddy:80 in the"
	echo "  dashboard (Zero Trust > Networks > Tunnels > your tunnel > Public Hostname) — one"
	echo "  origin serves them all, because Caddy routes on the Host header. Full mapping and"
	echo "  the limits a tunnel imposes: deploy/cloudflared.md"
fi
echo
case "$TLS_MODE" in
	internal) echo "  TLS is self-signed — your browser will warn once per origin. Use --tls with an"
	          echo "  email address for a Let's Encrypt certificate on a public domain." ;;
	off)      if [ "$TUNNEL" != 1 ]; then
	              echo "  Serving plain HTTP. Put this behind a proxy that terminates TLS."
	          fi ;;
esac
if [ -n "$DOCKER_GROUP_ADDED" ]; then
	echo
	echo "  Added $DOCKER_GROUP_ADDED to the 'docker' group. This run used sudo because group"
	echo "  membership only takes effect at login; log out and back in to drop the sudo."
fi
echo
echo "  Logs:      docker compose logs -f          (from $(pwd))"
echo "  Stop:      docker compose down"
echo
