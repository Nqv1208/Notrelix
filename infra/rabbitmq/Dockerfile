# syntax=docker/dockerfile:1
#
# Security-patched rabbitmq runtime image: the pinned upstream image plus a named Ubuntu package upgrade only.
#
# Why: rabbitmq:4.3-management (rabbitmq 4.3.9, Ubuntu 24.04) ships login and passwd with fixed-available HIGH
# findings, and upstream has not rebuilt the tag. This image changes nothing but `apt-get install --only-upgrade`
# of those packages; user, entrypoint, cmd, volumes and ports are inherited unchanged from the base.
#
# Build and publication: .github/workflows/runtime-patched-images.yml builds this file, gates it with Trivy
# WITHOUT any ignore file and publishes it to GHCR on trusted main. The published digest is what
# delivery/images.lock.toml [images.rabbitmq] pins (reviewed commit; nothing re-pins automatically).
#
# Rebuild obligation: every new upstream digest requires bumping RABBITMQ_BASE and re-pinning the lock.
# Reassessment condition: DROP this derived image (pin the official digest again) as soon as an upstream digest
# passes the runtime-image gate unaided.
ARG RABBITMQ_BASE=rabbitmq@sha256:4dd5091df47a8845d0f25425ffed8597a19921d60921d262709cead0405167f0
FROM ${RABBITMQ_BASE}
RUN apt-get update \
 && apt-get install -y --no-install-recommends --only-upgrade login passwd \
 && rm -rf /var/lib/apt/lists/*
