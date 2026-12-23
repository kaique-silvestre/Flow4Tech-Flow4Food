# `age` (https://age-encryption.org) in a pinned image, so nothing is installed on the host or the runner (F4-0098).
# Base by digest; the package version is pinned too. Bump both together (docs/runbooks/backup-e-restauracao.md).
FROM alpine:3.22@sha256:49340b346798875b5592e5d420241f2f9cfba5f47e62ebb1446a1b34734e898f
RUN apk add --no-cache age=1.2.1-r10
# Non-root (trivy DS-0002, F4-0295): age only reads stdin and a read-only identity mount, so the identity file must be readable by others (0644) when mounted.
USER nobody
ENTRYPOINT ["/bin/sh"]
