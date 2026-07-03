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
RUN chmod +x /docker-entrypoint.d/40-render-config.sh
EXPOSE 80 443
