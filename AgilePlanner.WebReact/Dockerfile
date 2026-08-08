# The web client. Built from the REPOSITORY ROOT, not from this directory.
#
# Plugin frontends live beside their backend project (AgilePlanner.Plugins.*/web), so the
# sources this build needs are spread across the repo and npm ties them together as a
# workspace. The context therefore has to be the root — see the build.context in
# deploy/compose.yaml and the AppHost's AddDockerfile call, which both say so.

# ---- build ----
FROM node:20-alpine AS build
WORKDIR /repo

# Everything at once, rather than manifests-then-sources for a cached `npm ci` layer.
#
# The cacheable version needs one COPY per workspace package.json, which means a list of
# plugins maintained by hand — and this repo has already shipped an image missing a plugin
# because exactly such a list was not kept in step (see the PLUGINS arg in the API's
# Dockerfile). A slower rebuild is worth more than a build that silently omits a plugin.
# .dockerignore keeps node_modules, dist, bin and obj out of the context.
COPY . .

RUN npm ci && npm run build -w agileplanner-web-react

# ---- serve ----
FROM nginx:alpine AS serve
# openssl generates the self-signed https cert at container startup.
RUN apk add --no-cache openssl
# Static assets
COPY --from=build /repo/AgilePlanner.WebReact/dist /usr/share/nginx/html
# Startup script: renders /config.js and the nginx /api proxy from env vars before nginx starts.
# nginx:alpine runs executable scripts in /docker-entrypoint.d/ at container startup.
COPY AgilePlanner.WebReact/docker/40-render-config.sh /docker-entrypoint.d/40-render-config.sh
# Strip any CR before making it executable: a Windows checkout (CRLF) turns the shebang into
# "#!/bin/sh\r", so the kernel looks for "/bin/sh\r" and the container dies at startup with
# "40-render-config.sh: not found". `tr` makes the build immune regardless of the checkout.
RUN tr -d '\r' < /docker-entrypoint.d/40-render-config.sh > /tmp/entry.sh \
 && mv /tmp/entry.sh /docker-entrypoint.d/40-render-config.sh \
 && chmod +x /docker-entrypoint.d/40-render-config.sh
EXPOSE 80 443
