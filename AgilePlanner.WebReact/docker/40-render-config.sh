#!/bin/sh
set -e

# Browser runtime config.
#  - apiUrl="" is same-origin: nginx (below) reverse-proxies /api -> API (the browser can't
#    reach the internal API directly, and the proxy avoids its dev-cert + CORS issues).
#  - authUrl is the browser-facing Keycloak URL: the SPA's in-app login does a direct-grant POST
#    straight to Keycloak from the browser. The browser is on the host and Keycloak is published
#    there, so this avoids any container->Keycloak networking, and the token "iss" naturally
#    matches what the API validates (same external URL the Blazor app's tokens come from).
cat > /usr/share/nginx/html/config.js <<EOF
window.__APP_CONFIG__ = {
  apiUrl: "",
  authUrl: "${KEYCLOAK_URL:-https://localhost:8080}",
  keycloakRealm: "${KEYCLOAK_REALM:-agileplanner}",
  keycloakClientId: "${KEYCLOAK_CLIENT_ID:-agileplanner-spa}"
};
EOF

# Self-signed dev cert so the SPA is served over https like every other service in the
# solution (regenerated only if missing; browsers show a one-time trust prompt).
CERT_DIR=/etc/nginx/certs
mkdir -p "$CERT_DIR"
if [ ! -f "$CERT_DIR/tls.crt" ]; then
  openssl req -x509 -nodes -newkey rsa:2048 -days 825 -subj "/CN=localhost" \
    -keyout "$CERT_DIR/tls.key" -out "$CERT_DIR/tls.crt" >/dev/null 2>&1
fi

# The container runtime's DNS server, taken from resolv.conf rather than hard-coded: Docker
# uses 127.0.0.11, Podman and Kubernetes use something else.
#
# It is needed because the proxy_pass below goes through a VARIABLE. nginx resolves a literal
# upstream hostname exactly once, at startup, and then caches that address forever - so an API
# container that restarts with a new IP leaves this one serving 502s until nginx itself is
# restarted. A variable forces re-resolution on the interval below, which turns a permanent
# outage into a few seconds of one.
RESOLVER=$(awk '/^nameserver/ { print $2; exit }' /etc/resolv.conf 2>/dev/null || true)
RESOLVER_DIRECTIVE=""
if [ -n "$RESOLVER" ]; then
  # IPv6 nameservers must be bracketed in an nginx resolver directive.
  case "$RESOLVER" in *:*) RESOLVER="[$RESOLVER]" ;; esac
  RESOLVER_DIRECTIVE="resolver ${RESOLVER} valid=10s ipv6=off;"
fi

# nginx: serve the SPA (with client-side-routing fallback) and reverse-proxy /api to the API.
# Cookies are stripped (the API uses bearer tokens) so any large localhost cookie that leaks in
# by being same-host never reaches the upstream.
cat > /etc/nginx/conf.d/default.conf <<EOF
server {
  listen 80;
  listen 443 ssl;
  ssl_certificate     $CERT_DIR/tls.crt;
  ssl_certificate_key $CERT_DIR/tls.key;
  server_name _;
  root /usr/share/nginx/html;

  ${RESOLVER_DIRECTIVE}

  # A project's live stream (Specs/SSE.md), passed through as it is written. Buffered, it would
  # arrive all at once when it ends; over nginx's default HTTP/1.0 to the API, it could not be
  # sent in chunks. A regex location, so it wins over the /api/ prefix below for this path only.
  # The read timeout stays at the default 60 seconds: the stream's heartbeat every 20 keeps a
  # quiet stream inside it. Otherwise the same as /api/.
  location ~ ^/api/v1/projects/[0-9]+/events\$ {
    set \$api_upstream "${API_URL}";
    proxy_pass \$api_upstream\$request_uri;
    proxy_http_version 1.1;
    proxy_set_header Connection "";
    proxy_buffering off;
    proxy_cache off;
    proxy_ssl_verify off;
    proxy_ssl_server_name on;
    proxy_set_header Host \$host;
    proxy_set_header Cookie "";
    proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto \$scheme;
  }

  location /api/ {
    # Held in a variable so nginx re-resolves it; see RESOLVER above. Because a variable
    # upstream drops the request URI, it is appended explicitly.
    set \$api_upstream "${API_URL}";
    proxy_pass \$api_upstream\$request_uri;
    proxy_ssl_verify off;
    proxy_ssl_server_name on;
    proxy_set_header Host \$host;
    proxy_set_header Cookie "";
    proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto \$scheme;
  }

  # The service worker, its manifest, and the runtime config must always be revalidated:
  # a cached sw.js would keep serving an old precache after the container is rebuilt, and a
  # cached config.js would pin a stale Keycloak URL.
  location = /sw.js {
    add_header Cache-Control "no-cache, no-store, must-revalidate";
  }
  location = /manifest.webmanifest {
    # nginx's stock mime.types has no .webmanifest entry, so it would fall back to
    # application/octet-stream; the spec type is application/manifest+json.
    default_type application/manifest+json;
    add_header Cache-Control "no-cache";
  }
  location = /config.js {
    add_header Cache-Control "no-cache, no-store, must-revalidate";
  }

  location / {
    try_files \$uri \$uri/ /index.html;
  }
}
EOF
