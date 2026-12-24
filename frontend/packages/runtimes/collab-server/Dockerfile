# Build context: the frontend workspace (docker build -f packages/runtimes/collab-server/Dockerfile frontend).
# The sidecar is bundled into one file that contains the editor schema, so the final image needs only Node.
FROM node:22-alpine@sha256:4e5e4d771c83a7427bf92fa7706b43a3bb0e0374ff2583319a4af2e46e05e694 AS build
WORKDIR /app
RUN corepack enable
COPY . .
RUN pnpm install --frozen-lockfile --ignore-scripts --filter @notrelix/collab-server...
RUN pnpm --filter @notrelix/collab-server build

FROM node:22-alpine@sha256:4e5e4d771c83a7427bf92fa7706b43a3bb0e0374ff2583319a4af2e46e05e694
# The pinned base lags alpine security fixes; upgrade installed packages to the
# repository's fixed revisions. Remove this layer once the base digest moves.
RUN apk upgrade --no-cache
# The base also ships the npm CLI, whose bundled dependencies carry HIGH/CRITICAL
# advisories. The sidecar is one bundled file and never runs npm, so remove it.
RUN rm -rf /usr/local/lib/node_modules/npm \
    && rm -f /usr/local/bin/npm /usr/local/bin/npx
ENV NODE_ENV=production
WORKDIR /srv
COPY --from=build --chown=node:node /app/packages/runtimes/collab-server/dist/server.mjs ./server.mjs
USER node
EXPOSE 1234
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=5 \
  CMD wget -qO- http://127.0.0.1:${COLLAB_METRICS_PORT:-9464}/healthz || exit 1
CMD ["node", "server.mjs"]
