# syntax=docker/dockerfile:1
#
# Security-patched redis runtime image: the pinned upstream image plus a named Debian package upgrade only.
#
# Why: redis:7-bookworm (redis 7.4.12, Debian 12) ships libpam, libzstd1 and zlib1g with fixed-available HIGH
# findings, and upstream has not rebuilt the tag. This image changes nothing but `apt-get install --only-upgrade`
# of those packages; user, entrypoint, cmd, volumes and ports are inherited unchanged from the base.
#
# Build and publication: .github/workflows/runtime-patched-images.yml builds this file, gates it with Trivy
# WITHOUT any ignore file and publishes it to GHCR on trusted main. The published digest is what
# delivery/images.lock.toml [images.redis] pins (reviewed commit; nothing re-pins automatically).
#
# Rebuild obligation: every new upstream digest requires bumping REDIS_BASE and re-pinning the lock.
# Reassessment condition: DROP this derived image (pin the official digest again) as soon as an upstream digest
# passes the runtime-image gate unaided.
ARG REDIS_BASE=redis@sha256:6b645a37f49b0546582468706b32e71a8b7fbb5ba4583d0f9e27a8004716b738
FROM ${REDIS_BASE}
RUN apt-get update \
 && apt-get install -y --no-install-recommends --only-upgrade libpam0g libpam-modules libpam-modules-bin libpam-runtime libzstd1 zlib1g \
 && rm -rf /var/lib/apt/lists/*
