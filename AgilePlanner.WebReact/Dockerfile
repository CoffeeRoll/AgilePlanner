# ---- build ----
FROM node:20-alpine AS build
WORKDIR /app
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run build

# ---- serve ----
FROM nginx:alpine AS serve
# openssl generates the self-signed https cert at container startup.
RUN apk add --no-cache openssl
# Static assets
COPY --from=build /app/dist /usr/share/nginx/html
# Startup script: renders /config.js and the nginx /api proxy from env vars before nginx starts.
# nginx:alpine runs executable scripts in /docker-entrypoint.d/ at container startup.
COPY docker/40-render-config.sh /docker-entrypoint.d/40-render-config.sh
# Strip any CR before making it executable: a Windows checkout (CRLF) turns the shebang into
# "#!/bin/sh\r", so the kernel looks for "/bin/sh\r" and the container dies at startup with
# "40-render-config.sh: not found". `tr` makes the build immune regardless of the checkout.
RUN tr -d '\r' < /docker-entrypoint.d/40-render-config.sh > /tmp/entry.sh \
 && mv /tmp/entry.sh /docker-entrypoint.d/40-render-config.sh \
 && chmod +x /docker-entrypoint.d/40-render-config.sh
EXPOSE 80 443
