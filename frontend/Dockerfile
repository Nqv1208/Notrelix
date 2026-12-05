# Notrelix authenticated web container. Build/runtime bases are digest-pinned
# and updated centrally through delivery/images.lock.toml.
ARG NODE_BASE_IMAGE=node:22-alpine@sha256:4e5e4d771c83a7427bf92fa7706b43a3bb0e0374ff2583319a4af2e46e05e694
ARG NGINX_BASE_IMAGE=nginx:1.30.8-alpine@sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3

FROM ${NODE_BASE_IMAGE} AS base
RUN corepack enable && corepack prepare pnpm@10.0.0 --activate
WORKDIR /repo

FROM base AS pruner
COPY frontend ./frontend
WORKDIR /repo/frontend
# Exact CLI version keeps prune semantics stable. The generated pruned lockfile
# remains the authority for the subsequent install.
RUN pnpm dlx turbo@2.10.5 prune @notrelix/app-web --docker

FROM base AS builder
WORKDIR /app
COPY --from=pruner /repo/frontend/out/json/ ./
COPY --from=pruner /repo/frontend/out/pnpm-lock.yaml ./pnpm-lock.yaml
COPY frontend/.npmrc ./.npmrc
RUN pnpm install --frozen-lockfile
COPY --from=pruner /repo/frontend/out/full/ ./
RUN pnpm --filter @notrelix/app-web build

FROM ${NGINX_BASE_IMAGE} AS production
# The locked base digest lags alpine security fixes; upgrade installed packages
# to the repository's fixed revisions. Remove this layer once the lock moves.
RUN apk upgrade --no-cache
# Full nginx configuration authority: pid and all writable temp paths live in
# tmpfs-backed /tmp, so the image can run entirely as the unprivileged nginx
# user without relying on upstream internal directory ownership.
COPY frontend/apps/web/nginx.conf /etc/nginx/nginx.conf
COPY --from=builder --chown=nginx:nginx /app/apps/web/dist /usr/share/nginx/html
USER nginx
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
  CMD wget --no-verbose --tries=1 --spider http://127.0.0.1:8080/ || exit 1
CMD ["nginx", "-g", "daemon off;"]
