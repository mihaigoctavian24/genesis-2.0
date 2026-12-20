#!/usr/bin/env bash
# Adds a tag to a manifest that is already in an OCI registry, by digest, without changing it: the manifest is
# read and written back byte for byte, so the tag resolves to exactly the scanned and signed digest.
# Usage: tag-by-digest.sh <registry> <repository> <digest> <new-tag>
# Credentials (optional): REGISTRY_USER and REGISTRY_PASSWORD, exchanged for a bearer token.
set -euo pipefail

if [ "$#" -ne 4 ]; then
  echo "usage: $0 <registry> <repository> <digest> <new-tag>" >&2
  exit 2
fi

registry=$1
repository=$2
digest=$3
tag=$4
scheme=${REGISTRY_SCHEME:-https}

[[ $digest =~ ^sha256:[0-9a-f]{64}$ ]] || { echo "bad digest: $digest" >&2; exit 2; }
[[ $tag =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || { echo "bad tag: $tag" >&2; exit 2; }

auth=()
if [ -n "${REGISTRY_USER:-}" ]; then
  # The credentials go to curl on stdin (-K -), never on its command line.
  token=$(printf 'user = "%s:%s"\n' "$REGISTRY_USER" "${REGISTRY_PASSWORD:?REGISTRY_PASSWORD is required}" \
    | curl -fsS -K - "${scheme}://${registry}/token?service=${registry}&scope=repository:${repository}:pull,push" \
    | jq -r '.token')
  [ -n "$token" ] && [ "$token" != "null" ] || { echo "no registry token" >&2; exit 1; }
  auth=(-H "Authorization: Bearer ${token}")
fi

accept="application/vnd.oci.image.index.v1+json,application/vnd.oci.image.manifest.v1+json"
accept+=",application/vnd.docker.distribution.manifest.list.v2+json,application/vnd.docker.distribution.manifest.v2+json"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

curl -fsS ${auth[@]+"${auth[@]}"} -H "Accept: ${accept}" -D "$work/headers" -o "$work/manifest" \
  "${scheme}://${registry}/v2/${repository}/manifests/${digest}"
media_type=$(awk 'tolower($1) == "content-type:" { sub(/\r$/, "", $2); print $2 }' "$work/headers" | tail -1)
[ -n "$media_type" ] || { echo "the registry sent no manifest media type" >&2; exit 1; }

actual="sha256:$(sha256sum "$work/manifest" | cut -d' ' -f1)"
[ "$actual" = "$digest" ] || { echo "manifest digest mismatch: ${actual} != ${digest}" >&2; exit 1; }

curl -fsS ${auth[@]+"${auth[@]}"} -X PUT -H "Content-Type: ${media_type}" --data-binary "@$work/manifest" \
  -o /dev/null "${scheme}://${registry}/v2/${repository}/manifests/${tag}"
echo "${registry}/${repository}:${tag} -> ${digest}"
