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

  location /api/ {
    proxy_pass ${API_URL};
    proxy_ssl_verify off;
    proxy_ssl_server_name on;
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
