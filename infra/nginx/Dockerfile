# syntax=docker/dockerfile:1
#
# Security-patched nginx runtime image: the pinned upstream image plus an OS package upgrade only.
#
# Why: nginx:1.30.8-alpine-slim (alpine 3.24) ships libssl3/libcrypto3 and busybox with fixed-available HIGH
# findings, and upstream has not rebuilt the tag. This image changes nothing but `apk upgrade`; user,
# entrypoint, cmd and ports are inherited unchanged from the base. The nginx configuration is mounted by compose.
#
# Build and publication: .github/workflows/runtime-patched-images.yml builds this file, gates it with Trivy
# WITHOUT any ignore file and publishes it to GHCR on trusted main. The published digest is what
# delivery/images.lock.toml [images.nginx] pins (reviewed commit; nothing re-pins automatically).
#
# Rebuild obligation: every new upstream digest requires bumping NGINX_BASE and re-pinning the lock.
# Reassessment condition: DROP this derived image (pin the official digest again) as soon as an upstream digest
# passes the runtime-image gate unaided.
ARG NGINX_BASE=nginx@sha256:e9eaa7298465eab06d618c51556fdcf3fb5061f9ff40bd28ee898fbd7ee7f900
FROM ${NGINX_BASE}
RUN apk upgrade --no-cache
